using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Compras;
using LAMGestRestaurant.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Stock;

/// <summary>
/// Mudança da unidade de um artigo de stock, a qualquer momento, sem alterar o histórico:
/// <list type="bullet">
/// <item>sem movimentos: o artigo passa a ser gerido na unidade nova (custo e stock mínimo convertidos);</item>
/// <item>com movimentos: nasce um artigo novo na unidade nova, com o código e os dados do antigo. O antigo fica inactivo,
/// com os movimentos na unidade dele e o código arquivado (ex.: «A0003-UN»); o stock de cada armazém passa para o novo,
/// convertido (movimentos «Mudança de unidade», com o mesmo valor).</item>
/// </list>
/// Fichas técnicas activas e acompanhamentos que usam o artigo passam para o artigo/unidade nova (as fichas numa versão nova).
/// <para>Conversão: «1 unidade antiga = <c>factor</c> unidades novas». Entre unidades do mesmo tipo (kg ↔ g, l ↔ ml) é automática;
/// entre tipos diferentes (un → kg) indica-a o utilizador, e só é obrigatória quando há o que converter.</para>
/// Chamar dentro de uma transacção (grava a meio).
/// </summary>
public class ServicoMudancaUnidade(IAppDbContext db, MotorStock motor, IAuditoria auditoria, TimeProvider relogio)
{
    public const string Origem = "MudancaUnidade";

    /// <summary>Unidade padrão do sistema («Unidade»): a de contagem com factor 1, de preferência a «un».</summary>
    public static async Task<UnidadeMedida?> PadraoAsync(IAppDbContext db, CancellationToken ct = default) =>
        await db.UnidadesMedida.Where(u => u.Dimensao == DimensaoUnidade.Unidade && u.FactorParaBase == 1m)
            .OrderByDescending(u => u.Activo).ThenByDescending(u => u.Codigo == "un").ThenBy(u => u.Id).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Muda a unidade do artigo e devolve o artigo que fica em uso (o mesmo, ou o novo se o antigo já tinha movimentos).
    /// <paramref name="receitaPropria"/>: ficha 1:1 de um produto (revenda), que passa a «1 × unidade nova» em vez de converter.
    /// <paramref name="campo"/>: nome do campo do factor, para o erro aparecer junto dele no formulário.
    /// </summary>
    internal async Task<Artigo> MudarAsync(Artigo artigo, int unidadeId, decimal? factorIndicado, string campo, int? receitaPropria = null)
    {
        var antiga = await db.UnidadesMedida.FirstAsync(u => u.Id == artigo.UnidadeMedidaId);
        if (antiga.Id == unidadeId)
            return artigo;
        var nova = await db.UnidadesMedida.FirstOrDefaultAsync(u => u.Id == unidadeId && u.Activo)
                   ?? throw new RegraNegocioException("Unidade de medida inexistente ou inactiva.", campo);
        var mesmoTipo = nova.Dimensao == antiga.Dimensao;
        if (factorIndicado is <= 0)
            throw new RegraNegocioException($"Indique quanto vale 1 {antiga.Codigo} em {nova.Codigo} (um número positivo).", campo);
        decimal? factor = mesmoTipo ? antiga.FactorParaBase / nova.FactorParaBase : factorIndicado;

        var comMovimentos = await db.MovimentosStock.AnyAsync(m => m.ArtigoId == artigo.Id);
        var receitas = await db.Receitas.Include(r => r.Itens).ThenInclude(i => i.UnidadeMedida)
            .Where(r => r.Activa && r.Itens.Any(i => i.ArtigoId == artigo.Id)).ToListAsync();
        var opcoes = await db.OpcoesAcompanhamento.Include(o => o.Itens).ThenInclude(i => i.UnidadeMedida)
            .Where(o => o.Itens.Any(i => i.ArtigoId == artigo.Id)).ToListAsync();
        var linhasAConverter = !mesmoTipo && (receitas.Any(r => r.Id != receitaPropria) || opcoes.Count > 0);
        if (factor is null && (comMovimentos || linhasAConverter))
            throw new RegraNegocioException(
                $"{artigo.Nome} passa de {antiga.Codigo} para {nova.Codigo}: indique quanto vale 1 {antiga.Codigo} em {nova.Codigo} " +
                "para converter o stock e as fichas técnicas.", campo);

        // Compras por confirmar e inventários abertos ficariam com o artigo antigo ou com quantidades na unidade antiga.
        if (comMovimentos || !mesmoTipo)
        {
            var compra = await db.CompraItens.Where(i => i.ArtigoId == artigo.Id && i.Compra.Estado == EstadoCompra.Rascunho)
                .Select(i => i.Compra.NumeroDocumento).FirstOrDefaultAsync();
            if (compra is not null)
                throw new RegraNegocioException($"{artigo.Nome} está na compra {compra}, por confirmar. Confirme-a ou anule-a antes de mudar a unidade.", campo);
            if (await db.InventarioLinhas.AnyAsync(l => l.ArtigoId == artigo.Id && l.Inventario.Estado == EstadoInventario.Aberto))
                throw new RegraNegocioException($"{artigo.Nome} está num inventário aberto. Confirme-o ou cancele-o antes de mudar a unidade.", campo);
        }

        var agora = relogio.GetUtcNow().UtcDateTime;
        var emUso = artigo;
        var transferido = new List<object>();
        if (!comMovimentos)
        {
            artigo.UnidadeMedidaId = nova.Id;
            if (factor is decimal f)
            {
                artigo.CustoMedio = Custo(artigo.CustoMedio, f);
                artigo.UltimoCusto = Custo(artigo.UltimoCusto, f);
                artigo.StockMinimo = decimal.Round(artigo.StockMinimo * f, 3, MidpointRounding.AwayFromZero);
            }
        }
        else
        {
            var f = factor!.Value;
            var codigo = artigo.Codigo;
            artigo.Codigo = await CodigoArquivoAsync(codigo, antiga.Codigo);
            artigo.Activo = false;
            await db.SaveChangesAsync();
            emUso = new Artigo
            {
                Codigo = codigo,
                Nome = artigo.Nome,
                Tipo = artigo.Tipo,
                UnidadeMedidaId = nova.Id,
                StockMinimo = decimal.Round(artigo.StockMinimo * f, 3, MidpointRounding.AwayFromZero),
                CustoMedio = Custo(artigo.CustoMedio, f),
                UltimoCusto = Custo(artigo.UltimoCusto, f),
                PermiteStockNegativo = artigo.PermiteStockNegativo,
                CategoriaId = artigo.CategoriaId,
                Localizacao = artigo.Localizacao,
                ArmazemId = artigo.ArmazemId,
                ArtigoAnteriorId = artigo.Id,
                Activo = true,
            };
            db.Artigos.Add(emUso);
            await db.SaveChangesAsync();

            // O stock de cada armazém passa para o artigo novo, convertido e com o mesmo valor.
            var motivo = $"Mudança de unidade: 1 {antiga.Codigo} = {f:0.######} {nova.Codigo}";
            var saldos = await db.StockSaldos.AsNoTracking().Where(s => s.ArtigoId == artigo.Id && s.Quantidade != 0).ToListAsync();
            foreach (var s in saldos)
            {
                var convertida = decimal.Round(s.Quantidade * f, 3, MidpointRounding.AwayFromZero);
                await motor.MovimentarAsync(artigo, s.ArmazemId, TipoMovimentoStock.MudancaUnidade, -s.Quantidade, artigo.CustoMedio, Origem, emUso.Id, motivo, ignorarNegativo: true);
                if (convertida != 0)
                    await motor.MovimentarAsync(emUso, s.ArmazemId, TipoMovimentoStock.MudancaUnidade, convertida, emUso.CustoMedio, Origem, artigo.Id, motivo, ignorarNegativo: true);
                transferido.Add(new { Armazem = s.ArmazemId, De = s.Quantidade, Para = convertida });
            }
        }

        // Fichas técnicas activas: versão nova com o artigo em uso e as quantidades na unidade nova (quando o tipo muda).
        foreach (var receita in receitas)
        {
            var propria = receita.Id == receitaPropria;
            if (emUso == artigo && mesmoTipo && !propria)
                continue; // mesmo artigo e as linhas continuam válidas (ex.: 200 g de um artigo que passou de kg para g)
            var itens = new List<ReceitaItem>();
            foreach (var i in receita.Itens)
            {
                var item = new ReceitaItem { ArtigoId = i.ArtigoId, Quantidade = i.Quantidade, UnidadeMedidaId = i.UnidadeMedidaId, ArmazemId = i.ArmazemId };
                if (i.ArtigoId == artigo.Id)
                {
                    item.ArtigoId = emUso.Id;
                    (item.Quantidade, item.UnidadeMedidaId) = propria ? (1m, nova.Id) : Converter(i.Quantidade, i.UnidadeMedida, antiga, nova, factor, artigo.Nome, campo);
                }
                itens.Add(item);
            }
            await NovaVersaoAsync(receita, itens, agora);
        }
        foreach (var opcao in opcoes)
            foreach (var i in opcao.Itens.Where(i => i.ArtigoId == artigo.Id))
            {
                (i.Quantidade, i.UnidadeMedidaId) = Converter(i.Quantidade, i.UnidadeMedida, antiga, nova, factor, artigo.Nome, campo);
                i.ArtigoId = emUso.Id;
            }

        auditoria.Registar("artigo.mudar-unidade", "Artigo", emUso.Id, new
        {
            emUso.Codigo, De = antiga.Codigo, Para = nova.Codigo, Factor = factor,
            ArtigoAnterior = emUso == artigo ? null : (int?)artigo.Id, CodigoArquivado = emUso == artigo ? null : artigo.Codigo,
            Stock = transferido, Fichas = receitas.Count, Acompanhamentos = opcoes.Count,
        });
        return emUso;
    }

    /// <summary>Encerra a versão activa e cria a seguinte com os itens dados (a mesma observação).</summary>
    internal async Task NovaVersaoAsync(Receita receita, List<ReceitaItem> itens, DateTime agora)
    {
        receita.Activa = false;
        receita.ValidaAteUtc = agora;
        await db.SaveChangesAsync(); // índice único: uma ficha activa por produto
        db.Receitas.Add(new Receita
        {
            ProdutoId = receita.ProdutoId,
            Versao = await db.Receitas.Where(r => r.ProdutoId == receita.ProdutoId).MaxAsync(r => r.Versao) + 1,
            Activa = true,
            ValidaDesdeUtc = agora,
            Observacoes = receita.Observacoes,
            Itens = itens,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Quantidade de uma linha (ficha ou acompanhamento) na unidade nova. Se a unidade da linha continua compatível
    /// (ex.: 200 g e o artigo passou de kg para g), fica igual.
    /// </summary>
    private static (decimal Quantidade, int UnidadeId) Converter(decimal quantidade, UnidadeMedida daLinha, UnidadeMedida antiga, UnidadeMedida nova,
        decimal? factor, string artigo, string campo)
    {
        if (daLinha.Dimensao == nova.Dimensao)
            return (quantidade, daLinha.Id);
        var naAntiga = Unidades.Converter(quantidade, daLinha, antiga, artigo);
        var convertida = decimal.Round(naAntiga * factor!.Value, 3, MidpointRounding.AwayFromZero);
        if (convertida <= 0)
            throw new RegraNegocioException($"{quantidade:0.###} {daLinha.Codigo} de {artigo} dá menos de 0,001 {nova.Codigo}: escolha uma unidade mais pequena.", campo);
        return (convertida, nova.Id);
    }

    /// <summary>Custo por unidade nova: o valor de 1 unidade antiga repartido por <paramref name="factor"/> unidades novas.</summary>
    private static decimal Custo(decimal custo, decimal factor) => decimal.Round(custo / factor, 4, MidpointRounding.AwayFromZero);

    /// <summary>Código do artigo antigo depois da mudança: «código-UNIDADE», «código-UNIDADE2»… (no máximo 30 caracteres).</summary>
    private async Task<string> CodigoArquivoAsync(string codigo, string unidade)
    {
        for (var n = 1; ; n++)
        {
            var sufixo = $"-{unidade.ToUpperInvariant()}{(n == 1 ? "" : n.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
            var candidato = (codigo.Length + sufixo.Length > 30 ? codigo[..(30 - sufixo.Length)] : codigo) + sufixo;
            if (!await db.Artigos.AnyAsync(a => a.Codigo == candidato))
                return candidato;
        }
    }
}
