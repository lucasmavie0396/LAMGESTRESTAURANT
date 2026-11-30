using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Catalogo;

public record ItemNome(int Id, string Nome);

/// <summary><see cref="EmVigor"/>: vale neste momento (datas, horas e dia da semana). <see cref="Vendidos"/>: linhas vendidas com ela.</summary>
public record PromocaoDto(int Id, string Nome, TipoPromocao Tipo, decimal Valor, int? Leve, int? Pague, DateOnly DataInicio, DateOnly DataFim,
    string HoraInicio, string HoraFim, int DiasSemana, int Modos, bool Activo, IReadOnlyList<ItemNome> Produtos, IReadOnlyList<ItemNome> Categorias,
    IReadOnlyList<ItemNome> Zonas, bool EmVigor, int Vendidos);

/// <summary>Horas no formato «HH:mm». Dias e modos em bits (0 = todos). Produtos e/ou categorias: pelo menos um.</summary>
public record GuardarPromocao(
    [Required(ErrorMessage = "Indique o nome da promoção.")][StringLength(100, ErrorMessage = "O nome não pode exceder 100 caracteres.")] string Nome,
    TipoPromocao Tipo,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Valor inválido.")] decimal Valor,
    [Range(2, 100, ErrorMessage = "«Leve» vai de 2 a 100.")] int? Leve,
    [Range(0, 99, ErrorMessage = "«Pague» vai de 0 a 99.")] int? Pague,
    DateOnly DataInicio,
    DateOnly DataFim,
    [Required, RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Hora inválida (HH:mm).")] string HoraInicio,
    [Required, RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Hora inválida (HH:mm).")] string HoraFim,
    [Range(0, 127)] int DiasSemana,
    [Range(0, 15)] int Modos,
    IReadOnlyList<int>? Produtos,
    IReadOnlyList<int>? Categorias,
    IReadOnlyList<int>? Zonas);

/// <summary>Promoção em vigor para um produto, para o POS mostrar o preço (o servidor volta a decidir ao lançar).</summary>
public record PromocaoProdutoAgora(int ProdutoId, int PromocaoId, string Nome, TipoPromocao Tipo, decimal Valor, int? Leve, int? Pague);

/// <summary>Regras de uma promoção em vigor, para escolher a melhor para cada produto.</summary>
internal sealed record RegraPromocao(int Id, string Nome, TipoPromocao Tipo, decimal Valor, int? Leve, int? Pague, IReadOnlySet<int> Produtos, IReadOnlySet<int> Categorias);

/// <summary>
/// Promoções por datas e horário (pode passar a meia-noite), dias da semana, tipos de venda e zonas. Aplicam-se sozinhas ao
/// lançar o produto: com várias válidas, a que dá o menor preço (não se acumulam). Nada se apaga: desactiva-se.
/// </summary>
public class ServicoPromocoes(IAppDbContext db, IAuditoria auditoria, ConfiguracoesSistema config, TimeProvider relogio)
{
    public static readonly string[] NomesModos = ["Mesa", "Balcão", "Take Away", "Delivery"];

    public static int BitModo(TipoPedido tipo) => tipo switch
    {
        TipoPedido.Mesa => 1,
        TipoPedido.Balcao => 2,
        TipoPedido.TakeAway => 4,
        _ => 8,
    };

    /// <summary>
    /// Vale no instante local? Datas e dia da semana do dia em que o horário começou: das 22:00 às 02:00 de sexta, a 01:00 de
    /// sábado ainda é a promoção de sexta. Horas iguais = o dia todo.
    /// </summary>
    public static bool EmVigor(Promocao p, DateTime local)
    {
        var hora = TimeOnly.FromDateTime(local);
        var dia = DateOnly.FromDateTime(local);
        bool dentro;
        if (p.HoraInicio == p.HoraFim) dentro = true;
        else if (p.HoraInicio < p.HoraFim) dentro = hora >= p.HoraInicio && hora < p.HoraFim;
        else if (hora >= p.HoraInicio) dentro = true;
        else if (hora < p.HoraFim) { dentro = true; dia = dia.AddDays(-1); }
        else dentro = false;
        if (!dentro || dia < p.DataInicio || dia > p.DataFim) return false;
        var bit = 1 << (((int)dia.DayOfWeek + 6) % 7);
        return p.DiasSemana == 0 || (p.DiasSemana & bit) != 0;
    }

    /// <summary>Preço efectivo de uma unidade com a promoção (para escolher a melhor).</summary>
    internal static decimal PrecoComPromocao(decimal preco, TipoPromocao tipo, decimal valor, int? leve, int? pague) => tipo switch
    {
        TipoPromocao.PrecoEspecial => Math.Min(preco, valor),
        TipoPromocao.DescontoPercentagem => preco * (1 - Math.Clamp(valor, 0m, 100m) / 100m),
        TipoPromocao.DescontoValor => Math.Max(0m, preco - valor),
        _ => leve is > 0 ? preco * Math.Min(pague ?? leve.Value, leve.Value) / leve.Value : preco,
    };

    /// <summary>Promoções em vigor agora para um tipo de venda (e zona da mesa), com os produtos e categorias de cada uma.</summary>
    internal async Task<IReadOnlyList<RegraPromocao>> RegrasAgoraAsync(TipoPedido tipo, int? zonaId)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(relogio.GetUtcNow().UtcDateTime, await config.FusoAsync());
        var hoje = DateOnly.FromDateTime(local);
        var bit = BitModo(tipo);
        var candidatas = await db.Promocoes.AsNoTracking().Include(p => p.Alvos).Include(p => p.Zonas)
            .Where(p => p.Activo && p.DataInicio <= hoje && p.DataFim >= hoje.AddDays(-1) && (p.Modos == 0 || (p.Modos & bit) != 0))
            .ToListAsync();
        return [.. candidatas
            .Where(p => EmVigor(p, local) && (p.Zonas.Count == 0 || tipo != TipoPedido.Mesa || (zonaId is int z && p.Zonas.Any(x => x.ZonaId == z))))
            .Select(p => new RegraPromocao(p.Id, p.Nome, p.Tipo, p.Valor, p.Leve, p.Pague,
                p.Alvos.Where(a => a.ProdutoId != null).Select(a => a.ProdutoId!.Value).ToHashSet(),
                p.Alvos.Where(a => a.CategoriaId != null).Select(a => a.CategoriaId!.Value).ToHashSet()))];
    }

    /// <summary>A melhor promoção (menor preço) para o produto, entre as regras em vigor; null sem nenhuma.</summary>
    internal static RegraPromocao? Melhor(IReadOnlyList<RegraPromocao> regras, int produtoId, int categoriaId, int? categoriaPaiId, decimal preco) =>
        regras.Where(r => r.Produtos.Contains(produtoId) || r.Categorias.Contains(categoriaId) || (categoriaPaiId is int pai && r.Categorias.Contains(pai)))
            .Select(r => (r, Preco: PrecoComPromocao(preco, r.Tipo, r.Valor, r.Leve, r.Pague)))
            .Where(x => x.Preco < preco)
            .OrderBy(x => x.Preco).ThenBy(x => x.r.Id).Select(x => x.r).FirstOrDefault();

    /// <summary>Para o POS: as promoções em vigor de cada produto activo (já com as categorias desdobradas em produtos).</summary>
    public async Task<IReadOnlyList<PromocaoProdutoAgora>> AgoraAsync(TipoPedido tipo, int? zonaId, CancellationToken ct)
    {
        var regras = await RegrasAgoraAsync(tipo, zonaId);
        if (regras.Count == 0) return [];
        var produtos = await db.Produtos.AsNoTracking().Where(p => p.Activo)
            .Select(p => new { p.Id, p.CategoriaId, Pai = p.Categoria.CategoriaPaiId, p.PrecoVenda }).ToListAsync(ct);
        return [.. produtos.Select(p => (p.Id, Regra: Melhor(regras, p.Id, p.CategoriaId, p.Pai, p.PrecoVenda)))
            .Where(x => x.Regra is not null)
            .Select(x => new PromocaoProdutoAgora(x.Id, x.Regra!.Id, x.Regra.Nome, x.Regra.Tipo, x.Regra.Valor, x.Regra.Leve, x.Regra.Pague))];
    }

    public async Task<IReadOnlyList<PromocaoDto>> ListarAsync(bool incluirInactivas, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(relogio.GetUtcNow().UtcDateTime, await config.FusoAsync());
        var lista = await db.Promocoes.AsNoTracking().Where(p => incluirInactivas || p.Activo)
            .Include(p => p.Alvos).ThenInclude(a => a.Produto).Include(p => p.Alvos).ThenInclude(a => a.Categoria).Include(p => p.Zonas)
            .OrderByDescending(p => p.Activo).ThenByDescending(p => p.DataInicio).ThenBy(p => p.Nome).AsSplitQuery().ToListAsync(ct);
        var zonas = await db.Zonas.AsNoTracking().ToDictionaryAsync(z => z.Id, z => z.Nome, ct);
        var ids = lista.Select(p => p.Id).ToList();
        var vendidos = await db.PedidoItens.AsNoTracking().Where(i => i.PromocaoId != null && ids.Contains(i.PromocaoId.Value) && !i.Cancelado)
            .GroupBy(i => i.PromocaoId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return [.. lista.Select(p => new PromocaoDto(p.Id, p.Nome, p.Tipo, p.Valor, p.Leve, p.Pague, p.DataInicio, p.DataFim,
            p.HoraInicio.ToString("HH:mm"), p.HoraFim.ToString("HH:mm"), p.DiasSemana, p.Modos, p.Activo,
            [.. p.Alvos.Where(a => a.Produto != null).Select(a => new ItemNome(a.Produto!.Id, a.Produto.Nome)).OrderBy(x => x.Nome)],
            [.. p.Alvos.Where(a => a.Categoria != null).Select(a => new ItemNome(a.Categoria!.Id, a.Categoria.Nome)).OrderBy(x => x.Nome)],
            [.. p.Zonas.Select(z => new ItemNome(z.ZonaId, zonas.GetValueOrDefault(z.ZonaId, "?")))],
            p.Activo && EmVigor(p, local), vendidos.GetValueOrDefault(p.Id)))];
    }

    public async Task<PromocaoDto> CriarAsync(GuardarPromocao dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var p = new Promocao();
        await AplicarAsync(p, dados);
        db.Promocoes.Add(p);
        await db.SaveChangesAsync();
        auditoria.Registar("promocao.criar", "Promocao", p.Id, Resumo(p));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await ListarAsync(true, default)).Single(x => x.Id == p.Id);
    }

    /// <summary>As mudanças valem para os produtos lançados daqui em diante (os já lançados guardam as regras de quando entraram).</summary>
    public async Task<PromocaoDto> EditarAsync(int id, GuardarPromocao dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var p = await db.Promocoes.Include(x => x.Alvos).Include(x => x.Zonas).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NaoEncontradoException("Promoção não encontrada.");
        await AplicarAsync(p, dados);
        auditoria.Registar("promocao.editar", "Promocao", id, Resumo(p));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await ListarAsync(true, default)).Single(x => x.Id == id);
    }

    public async Task<PromocaoDto> DefinirActivaAsync(int id, bool activa)
    {
        var p = await db.Promocoes.FindAsync(id) ?? throw new NaoEncontradoException("Promoção não encontrada.");
        p.Activo = activa;
        auditoria.Registar(activa ? "promocao.activar" : "promocao.desactivar", "Promocao", id, new { p.Nome });
        await db.SaveChangesAsync();
        return (await ListarAsync(true, default)).Single(x => x.Id == id);
    }

    private async Task AplicarAsync(Promocao p, GuardarPromocao d)
    {
        if (d.DataFim < d.DataInicio)
            throw new RegraNegocioException("A data final é anterior à inicial.");
        switch (d.Tipo)
        {
            case TipoPromocao.DescontoPercentagem when d.Valor is <= 0 or > 100:
                throw new RegraNegocioException("A percentagem vai de 0,01 a 100.");
            case TipoPromocao.DescontoValor when d.Valor <= 0:
                throw new RegraNegocioException("Indique o valor do desconto.");
            case TipoPromocao.LeveXPagueY when d.Leve is not >= 2 || d.Pague is not int pague || pague >= d.Leve:
                throw new RegraNegocioException("Indique quantas unidades leva (2 ou mais) e quantas paga (menos do que leva).");
        }
        var produtos = (d.Produtos ?? []).Distinct().ToList();
        var categorias = (d.Categorias ?? []).Distinct().ToList();
        var zonas = (d.Zonas ?? []).Distinct().ToList();
        if (produtos.Count + categorias.Count == 0)
            throw new RegraNegocioException("Escolha pelo menos um produto ou uma categoria.");
        if (await db.Produtos.CountAsync(x => produtos.Contains(x.Id)) != produtos.Count
            || await db.Categorias.CountAsync(x => categorias.Contains(x.Id)) != categorias.Count
            || await db.Zonas.CountAsync(x => zonas.Contains(x.Id)) != zonas.Count)
            throw new RegraNegocioException("Produto, categoria ou zona inexistente.");

        p.Nome = d.Nome.Trim();
        p.Tipo = d.Tipo;
        p.Valor = d.Tipo == TipoPromocao.LeveXPagueY ? 0 : decimal.Round(d.Valor, 2, MidpointRounding.AwayFromZero);
        p.Leve = d.Tipo == TipoPromocao.LeveXPagueY ? d.Leve : null;
        p.Pague = d.Tipo == TipoPromocao.LeveXPagueY ? d.Pague : null;
        p.DataInicio = d.DataInicio;
        p.DataFim = d.DataFim;
        p.HoraInicio = TimeOnly.ParseExact(d.HoraInicio, "HH:mm");
        p.HoraFim = TimeOnly.ParseExact(d.HoraFim, "HH:mm");
        p.DiasSemana = d.DiasSemana;
        p.Modos = d.Modos;
        p.Alvos.Clear();
        p.Alvos.AddRange(produtos.Select(x => new PromocaoAlvo { ProdutoId = x }));
        p.Alvos.AddRange(categorias.Select(x => new PromocaoAlvo { CategoriaId = x }));
        p.Zonas.Clear();
        p.Zonas.AddRange(zonas.Select(x => new PromocaoZona { ZonaId = x }));
    }

    private static object Resumo(Promocao p) => new
    {
        p.Nome, p.Tipo, p.Valor, p.Leve, p.Pague, p.DataInicio, p.DataFim, Horas = $"{p.HoraInicio:HH:mm}-{p.HoraFim:HH:mm}", p.DiasSemana, p.Modos,
        Produtos = p.Alvos.Count(a => a.ProdutoId != null), Categorias = p.Alvos.Count(a => a.CategoriaId != null), Zonas = p.Zonas.Count,
    };
}
