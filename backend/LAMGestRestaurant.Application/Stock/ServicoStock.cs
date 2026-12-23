using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Stock;

/// <summary>
/// Artigos de stock, movimentos, ajustes, perdas, transferências e inventários físicos.
/// Os movimentos são imutáveis; correcções fazem-se com novos movimentos e ficam auditadas.
/// </summary>
public class ServicoStock(
    IAppDbContext db,
    IUtilizadorActual actual,
    IAuditoria auditoria,
    IConsultaUtilizadores utilizadores,
    MotorStock motor,
    ServicoMudancaUnidade mudanca)
{
    // ---------- Referências ----------

    public async Task<IReadOnlyList<UnidadeDto>> UnidadesAsync(bool incluirInactivas, CancellationToken ct)
    {
        var padrao = (await ServicoMudancaUnidade.PadraoAsync(db, ct))?.Id;
        return await db.UnidadesMedida.AsNoTracking().Where(u => incluirInactivas || u.Activo).OrderBy(u => u.Dimensao).ThenByDescending(u => u.FactorParaBase)
            .Select(u => new UnidadeDto(u.Id, u.Codigo, u.Nome, u.Dimensao, u.FactorParaBase, u.Activo, u.Id == padrao)).ToListAsync(ct);
    }

    public async Task<UnidadeDto> GuardarUnidadeAsync(int? id, GuardarUnidade dados)
    {
        var codigo = dados.Codigo.Trim();
        if (await db.UnidadesMedida.AnyAsync(u => u.Id != id && u.Codigo == codigo))
            throw new ConflitoException("Já existe uma unidade com este código.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var unidade = id is int existente
            ? await db.UnidadesMedida.FindAsync(existente) ?? throw new NaoEncontradoException("Unidade não encontrada.")
            : db.UnidadesMedida.Add(new UnidadeMedida()).Entity;
        // Mudar a conversão de uma unidade em uso alteraria o significado das quantidades já registadas.
        if (id is int padrao && padrao == (await ServicoMudancaUnidade.PadraoAsync(db))?.Id && (dados.Dimensao != DimensaoUnidade.Unidade || dados.FactorParaBase != 1m))
            throw new RegraNegocioException("«" + unidade.Nome + "» é a unidade padrão do sistema: pode mudar o código e o nome, mas continua a ser de contagem, com factor 1.");
        if (id is int usada && (unidade.Dimensao != dados.Dimensao || unidade.FactorParaBase != dados.FactorParaBase) && await UnidadeEmUsoAsync(usada))
            throw new RegraNegocioException("Esta unidade já está em uso: pode mudar o código e o nome, mas não o tipo nem o factor de conversão.");
        unidade.Codigo = codigo;
        unidade.Nome = dados.Nome.Trim();
        unidade.Dimensao = dados.Dimensao;
        unidade.FactorParaBase = dados.FactorParaBase;
        await db.SaveChangesAsync();
        auditoria.Registar(id is null ? "unidade.criar" : "unidade.editar", "UnidadeMedida", unidade.Id, new { unidade.Codigo, unidade.Nome, unidade.Dimensao, unidade.FactorParaBase });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return new UnidadeDto(unidade.Id, unidade.Codigo, unidade.Nome, unidade.Dimensao, unidade.FactorParaBase, unidade.Activo);
    }

    public async Task DefinirUnidadeActivaAsync(int id, bool activa)
    {
        var unidade = await db.UnidadesMedida.FindAsync(id) ?? throw new NaoEncontradoException("Unidade não encontrada.");
        if (!activa && id == (await ServicoMudancaUnidade.PadraoAsync(db))?.Id)
            throw new RegraNegocioException("«" + unidade.Nome + "» é a unidade padrão do sistema e não pode ser desactivada.");
        if (!activa && (await db.Produtos.AnyAsync(p => p.UnidadeMedidaId == id && p.Activo) || await db.Artigos.AnyAsync(a => a.UnidadeMedidaId == id && a.Activo)))
            throw new RegraNegocioException("Esta unidade está a ser usada por produtos ou artigos activos.");
        unidade.Activo = activa;
        auditoria.Registar(activa ? "unidade.activar" : "unidade.desactivar", "UnidadeMedida", id, new { unidade.Codigo });
        await db.SaveChangesAsync();
    }

    private async Task<bool> UnidadeEmUsoAsync(int id) =>
        await db.Produtos.AnyAsync(p => p.UnidadeMedidaId == id) || await db.Artigos.AnyAsync(a => a.UnidadeMedidaId == id)
        || await db.ReceitaItens.AnyAsync(i => i.UnidadeMedidaId == id);

    public async Task<IReadOnlyList<ArmazemDto>> ArmazensAsync(CancellationToken ct) =>
        await db.Armazens.AsNoTracking().OrderByDescending(a => a.Principal).ThenBy(a => a.Nome)
            .Select(a => new ArmazemDto(a.Id, a.Nome, a.Principal, a.Activo)).ToListAsync(ct);

    public async Task<ArmazemDto> CriarArmazemAsync(GuardarArmazem dados)
    {
        var nome = dados.Nome.Trim();
        if (await db.Armazens.AnyAsync(a => a.Nome == nome))
            throw new ConflitoException("Já existe um armazém com este nome.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var armazem = new Armazem { Nome = nome };
        db.Armazens.Add(armazem);
        await db.SaveChangesAsync();
        auditoria.Registar("armazem.criar", "Armazem", armazem.Id, new { nome });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return new ArmazemDto(armazem.Id, armazem.Nome, false, true);
    }

    public async Task<ArmazemDto> EditarArmazemAsync(int id, GuardarArmazem dados)
    {
        var armazem = await db.Armazens.FindAsync(id) ?? throw new NaoEncontradoException("Armazém não encontrado.");
        var nome = dados.Nome.Trim();
        if (await db.Armazens.AnyAsync(a => a.Id != id && a.Nome == nome))
            throw new ConflitoException("Já existe um armazém com este nome.");
        auditoria.Registar("armazem.editar", "Armazem", id, new { Anterior = armazem.Nome, Novo = nome });
        armazem.Nome = nome;
        await db.SaveChangesAsync();
        return new ArmazemDto(armazem.Id, armazem.Nome, armazem.Principal, armazem.Activo);
    }

    /// <summary>Um armazém só se desactiva vazio e sem centros de produção ou produtos a apontar para ele; o principal nunca.</summary>
    public async Task DefinirArmazemActivoAsync(int id, bool activo)
    {
        var armazem = await db.Armazens.FindAsync(id) ?? throw new NaoEncontradoException("Armazém não encontrado.");
        if (!activo)
        {
            if (armazem.Principal)
                throw new RegraNegocioException("O armazém principal não pode ser desactivado. Defina outro como principal primeiro.");
            if (await db.StockSaldos.AnyAsync(s => s.ArmazemId == id && s.Quantidade != 0))
                throw new RegraNegocioException("Este armazém ainda tem stock. Transfira-o para outro armazém primeiro.");
            if (await db.EstacoesPreparacao.AnyAsync(e => e.ArmazemId == id && e.Activo) || await db.Produtos.AnyAsync(p => p.ArmazemId == id && p.Activo))
                throw new RegraNegocioException("Este armazém está associado a centros de produção ou produtos activos. Mude-os primeiro.");
        }
        armazem.Activo = activo;
        auditoria.Registar(activo ? "armazem.activar" : "armazem.desactivar", "Armazem", id, new { armazem.Nome });
        await db.SaveChangesAsync();
    }

    public async Task DefinirArmazemPrincipalAsync(int id)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var novo = await ArmazemActivoAsync(id);
        if (novo.Principal)
            return;
        // Índice único: primeiro retira a marca do actual.
        if (await db.Armazens.FirstOrDefaultAsync(a => a.Principal) is { } actual1)
        {
            actual1.Principal = false;
            await db.SaveChangesAsync();
        }
        novo.Principal = true;
        auditoria.Registar("armazem.principal", "Armazem", id, new { novo.Nome });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
    }

    // ---------- Artigos ----------

    public async Task<Pagina<ArtigoDto>> ListarArtigosAsync(FiltroArtigos f, CancellationToken ct)
    {
        var (pagina, tamanho) = Pagina<ArtigoDto>.Normalizar(f.Pagina, f.Tamanho);
        var q = db.Artigos.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(f.Pesquisa))
        {
            var p = f.Pesquisa.Trim();
            q = q.Where(a => a.Nome.Contains(p) || a.Codigo.Contains(p));
        }
        if (f.Tipo is { } tipo) q = q.Where(a => a.Tipo == tipo);
        if (f.Activo is bool activo) q = q.Where(a => a.Activo == activo);
        if (f.CategoriaId is 0) q = q.Where(a => a.CategoriaId == null);
        else if (f.CategoriaId is int cat) q = q.Where(a => a.CategoriaId == cat || (a.Categoria != null && a.Categoria.CategoriaPaiId == cat));
        if (f.AbaixoMinimo) q = q.Where(a => a.StockMinimo > 0 && (db.StockSaldos.Where(s => s.ArtigoId == a.Id).Sum(s => (decimal?)s.Quantidade) ?? 0) <= a.StockMinimo);

        var total = await q.CountAsync(ct);
        var ids = await q.OrderBy(a => a.Nome).ThenBy(a => a.Id).Skip((pagina - 1) * tamanho).Take(tamanho).Select(a => a.Id).ToListAsync(ct);
        return new Pagina<ArtigoDto>(await ProjectarAsync(ids, ct), total, pagina, tamanho);
    }

    public async Task<ArtigoDto> ObterArtigoAsync(int id) =>
        (await ProjectarAsync([id], default)).SingleOrDefault() ?? throw new NaoEncontradoException("Artigo não encontrado.");

    /// <summary>Origem do movimento de stock inicial lançado na criação do artigo.</summary>
    public const string OrigemStockInicialArtigo = "Artigo";

    public async Task<ArtigoDto> CriarArtigoAsync(GuardarArtigo dados)
    {
        if (dados.PermiteStockNegativo && !actual.TemPermissao(Permissoes.StockAjustar))
            throw new AcessoNegadoException("Autorizar stock negativo exige a permissão de ajustes de stock.");
        var inicial = dados.StockInicial is { Quantidade: > 0 } s ? s : null;
        if (inicial is not null && !actual.TemPermissao(Permissoes.StockAjustar))
            throw new AcessoNegadoException("Lançar o stock inicial exige a permissão de ajustes de stock.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var artigo = new Artigo { Activo = true };
        await AplicarArtigo(artigo, dados);
        int? armazemInicial = null;
        if (inicial is not null)
        {
            armazemInicial = inicial.ArmazemId ?? artigo.ArmazemId
                ?? await db.Armazens.Where(a => a.Principal && a.Activo).Select(a => (int?)a.Id).FirstOrDefaultAsync();
            if (armazemInicial is not int a1 || !await db.Armazens.AnyAsync(a => a.Id == a1 && a.Activo))
                throw new RegraNegocioException("Escolha um dos armazéns activos para o stock inicial.", "StockInicial.ArmazemId");
            // O custo do stock inicial passa a ser o custo médio.
            artigo.CustoMedio = artigo.UltimoCusto = decimal.Round(inicial.CustoUnitario, 4, MidpointRounding.AwayFromZero);
        }
        db.Artigos.Add(artigo);
        await db.SaveChangesAsync();
        if (inicial is not null)
            await motor.MovimentarAsync(artigo, armazemInicial!.Value, TipoMovimentoStock.StockInicial, inicial.Quantidade, artigo.CustoMedio,
                OrigemStockInicialArtigo, artigo.Id, "Stock inicial");
        auditoria.Registar("artigo.criar", "Artigo", artigo.Id, new { artigo.Codigo, artigo.Nome,
            StockInicial = inicial is null ? null : new { inicial.Quantidade, inicial.CustoUnitario, Armazem = armazemInicial } });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterArtigoAsync(artigo.Id);
    }

    public async Task<ArtigoDto> EditarArtigoAsync(int id, GuardarArtigo dados)
    {
        var artigo = await db.Artigos.FindAsync(id) ?? throw new NaoEncontradoException("Artigo não encontrado.");
        if (dados.StockInicial is { Quantidade: > 0 })
            throw new RegraNegocioException("O stock inicial só se lança ao criar o artigo. Para corrigir o stock use Ajuste, Compra ou Inventário.", "StockInicial.Quantidade");
        if (dados.PermiteStockNegativo != artigo.PermiteStockNegativo && !actual.TemPermissao(Permissoes.StockAjustar))
            throw new AcessoNegadoException("Alterar a autorização de stock negativo exige a permissão de ajustes de stock.");
        var negativoAntes = artigo.PermiteStockNegativo;
        var unidadeAnterior = artigo.UnidadeMedidaId;
        // A mudança de unidade pode criar um artigo novo e mover o stock (grava a meio): tudo ou nada.
        await using var transacao = await db.Database.BeginTransactionAsync();
        await AplicarArtigo(artigo, dados);
        auditoria.Registar("artigo.editar", "Artigo", id, new { artigo.Codigo, artigo.Nome, artigo.StockMinimo,
            StockNegativo = negativoAntes == artigo.PermiteStockNegativo ? null : (bool?)artigo.PermiteStockNegativo });
        var emUso = artigo;
        if (dados.UnidadeMedidaId != unidadeAnterior)
        {
            artigo.UnidadeMedidaId = unidadeAnterior; // muda-a o serviço, que guarda o histórico na unidade antiga
            emUso = await mudanca.MudarAsync(artigo, dados.UnidadeMedidaId, dados.FactorUnidade, nameof(GuardarArtigo.FactorUnidade));
        }
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterArtigoAsync(emUso.Id);
    }

    public async Task DefinirArtigoActivoAsync(int id, bool activo)
    {
        var artigo = await db.Artigos.FindAsync(id) ?? throw new NaoEncontradoException("Artigo não encontrado.");
        if (!activo && await db.ReceitaItens.AnyAsync(ri => ri.ArtigoId == id && ri.Receita.Activa))
            throw new RegraNegocioException("O artigo é usado em fichas técnicas activas. Retire-o das fichas primeiro.");
        artigo.Activo = activo;
        auditoria.Registar(activo ? "artigo.activar" : "artigo.desactivar", "Artigo", id, new { artigo.Codigo });
        await db.SaveChangesAsync();
    }

    /// <summary>Próximo código automático dos artigos: A0001, A0002… (o maior «A» + número, mais um).</summary>
    public async Task<string> SugerirCodigoArtigoAsync()
    {
        var codigos = await db.Artigos.AsNoTracking().Where(a => a.Codigo.StartsWith("A")).Select(a => a.Codigo).ToListAsync();
        var maior = codigos.Select(c => int.TryParse(c[1..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        return $"A{maior + 1:0000}";
    }

    private async Task AplicarArtigo(Artigo artigo, GuardarArtigo dados)
    {
        // Sem código: ao criar, o próximo automático; ao editar, mantém-se.
        var codigo = string.IsNullOrWhiteSpace(dados.Codigo)
            ? artigo.Id == 0 ? await SugerirCodigoArtigoAsync() : artigo.Codigo
            : dados.Codigo.Trim().ToUpperInvariant();
        if (await db.Artigos.AnyAsync(a => a.Id != artigo.Id && a.Codigo == codigo))
            throw new ConflitoException($"Já existe um artigo com o código {codigo}.", nameof(GuardarArtigo.Codigo));
        if (!await db.UnidadesMedida.AnyAsync(u => u.Id == dados.UnidadeMedidaId && u.Activo))
            throw new RegraNegocioException("Unidade de medida inválida.", nameof(GuardarArtigo.UnidadeMedidaId));
        if (dados.ArmazemId is int armazem && armazem != artigo.ArmazemId && !await db.Armazens.AnyAsync(a => a.Id == armazem && a.Activo))
            throw new RegraNegocioException("Escolha um dos armazéns activos do sistema.", nameof(GuardarArtigo.ArmazemId));
        artigo.ArmazemId = dados.ArmazemId;
        artigo.Codigo = codigo;
        artigo.Nome = dados.Nome.Trim();
        artigo.Tipo = dados.Tipo;
        artigo.UnidadeMedidaId = dados.UnidadeMedidaId;
        artigo.StockMinimo = decimal.Round(dados.StockMinimo, 3);
        artigo.PermiteStockNegativo = dados.PermiteStockNegativo;
        if (dados.CategoriaId is int categoria && !await db.Categorias.AnyAsync(c => c.Id == categoria))
            throw new RegraNegocioException("Categoria inexistente.", nameof(GuardarArtigo.CategoriaId));
        artigo.CategoriaId = dados.CategoriaId;
        artigo.Localizacao = string.IsNullOrWhiteSpace(dados.Localizacao) ? null : dados.Localizacao.Trim();
    }

    /// <summary>«Categoria › Subcategoria» (ou só a categoria).</summary>
    private static string? NomeCategoria(Domain.Catalogo.Categoria? c) =>
        c is null ? null : c.CategoriaPai is { } pai ? $"{pai.Nome} › {c.Nome}" : c.Nome;

    private async Task<List<ArtigoDto>> ProjectarAsync(List<int> ids, CancellationToken ct)
    {
        var artigos = await db.Artigos.AsNoTracking().Include(a => a.UnidadeMedida).Include(a => a.Categoria).ThenInclude(c => c!.CategoriaPai)
            .Include(a => a.Armazem)
            .Where(a => ids.Contains(a.Id)).ToListAsync(ct);
        var principal = await db.Armazens.AsNoTracking().Where(a => a.Principal).Select(a => new { a.Id, a.Nome }).FirstOrDefaultAsync(ct);
        var saldos = await db.StockSaldos.AsNoTracking().Where(s => ids.Contains(s.ArtigoId))
            .Select(s => new { s.ArtigoId, s.ArmazemId, Armazem = s.Armazem.Nome, s.Quantidade }).ToListAsync(ct);
        // Mudanças de unidade: o artigo que cada um substituiu e o que o substituiu.
        var anteriores = artigos.Where(a => a.ArtigoAnteriorId is not null).Select(a => a.ArtigoAnteriorId!.Value).ToList();
        var ligados = await db.Artigos.AsNoTracking().Where(a => anteriores.Contains(a.Id) || (a.ArtigoAnteriorId != null && ids.Contains(a.ArtigoAnteriorId.Value)))
            .Select(a => new { a.Id, a.Codigo, a.Nome, Unidade = a.UnidadeMedida.Codigo, a.ArtigoAnteriorId }).ToListAsync(ct);
        return [.. ids.Select(id => artigos.First(a => a.Id == id)).Select(a =>
        {
            var doArtigo = saldos.Where(s => s.ArtigoId == a.Id).ToList();
            var saldo = doArtigo.Sum(s => s.Quantidade);
            return new ArtigoDto(a.Id, a.Codigo, a.Nome, a.Tipo, a.UnidadeMedidaId, a.UnidadeMedida.Codigo, a.UnidadeMedida.Dimensao,
                a.StockMinimo, a.CustoMedio, a.UltimoCusto, a.PermiteStockNegativo, a.Activo, saldo,
                a.StockMinimo > 0 && saldo <= a.StockMinimo, decimal.Round(Math.Max(0, saldo) * a.CustoMedio, 2, MidpointRounding.AwayFromZero),
                [.. doArtigo.OrderBy(s => s.Armazem).Select(s => new SaldoArmazem(s.ArmazemId, s.Armazem, s.Quantidade))],
                a.CategoriaId, NomeCategoria(a.Categoria), a.Localizacao,
                a.ArmazemId ?? principal?.Id, a.Armazem?.Nome ?? principal?.Nome,
                ligados.Where(l => l.Id == a.ArtigoAnteriorId).Select(l => new ArtigoLigado(l.Id, l.Codigo, l.Nome, l.Unidade)).FirstOrDefault(),
                ligados.Where(l => l.ArtigoAnteriorId == a.Id).Select(l => new ArtigoLigado(l.Id, l.Codigo, l.Nome, l.Unidade)).FirstOrDefault());
        })];
    }

    // ---------- Movimentos ----------

    public async Task<Pagina<MovimentoStockDto>> ListarMovimentosAsync(FiltroMovimentos f, CancellationToken ct)
    {
        var (pagina, tamanho) = Pagina<MovimentoStockDto>.Normalizar(f.Pagina, f.Tamanho);
        var q = db.MovimentosStock.AsNoTracking();
        if (f.ArtigoId is int artigo) q = q.Where(m => m.ArtigoId == artigo);
        if (f.ArmazemId is int armazem) q = q.Where(m => m.ArmazemId == armazem);
        if (f.Tipo is { } tipo) q = q.Where(m => m.Tipo == tipo);
        if (f.DesdeUtc is DateTime desde) q = q.Where(m => m.DataUtc >= desde);
        if (f.AteUtc is DateTime ate) q = q.Where(m => m.DataUtc < ate);
        var total = await q.CountAsync(ct);
        var linhas = await q.OrderByDescending(m => m.DataUtc).ThenByDescending(m => m.Id).Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(m => new { m.Id, m.DataUtc, m.ArtigoId, Artigo = m.Artigo.Nome, Unidade = m.Artigo.UnidadeMedida.Codigo, Armazem = m.Armazem.Nome,
                m.Tipo, m.Quantidade, m.CustoUnitario, m.OrigemTipo, m.OrigemId, m.Motivo, m.UtilizadorId })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(linhas.Where(l => l.UtilizadorId is not null).Select(l => l.UtilizadorId!.Value), ct);
        return new Pagina<MovimentoStockDto>(
            [.. linhas.Select(l => new MovimentoStockDto(l.Id, l.DataUtc, l.ArtigoId, l.Artigo, l.Unidade, l.Armazem, l.Tipo, l.Quantidade, l.CustoUnitario,
                l.OrigemTipo, l.OrigemId, l.Motivo, l.UtilizadorId is int u ? nomes.GetValueOrDefault(u) : null))],
            total, pagina, tamanho);
    }

    /// <summary>Ajuste manual (com sinal) ou perda (sai do stock). Exige stock.ajustar e motivo.</summary>
    public async Task<ArtigoDto> AjustarAsync(AjustarStock dados)
    {
        if (dados.Tipo is not (TipoMovimentoStock.Ajuste or TipoMovimentoStock.Perda))
            throw new RegraNegocioException("Tipo de movimento inválido: use Ajuste ou Perda.");
        if (dados.Quantidade == 0 || (dados.Tipo == TipoMovimentoStock.Perda && dados.Quantidade < 0))
            throw new RegraNegocioException(dados.Tipo == TipoMovimentoStock.Perda ? "Indique a quantidade perdida (positiva)." : "A quantidade do ajuste não pode ser zero.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var artigo = await ArtigoActivoAsync(dados.ArtigoId);
        await ArmazemActivoAsync(dados.ArmazemId);
        var quantidade = dados.Tipo == TipoMovimentoStock.Perda ? -dados.Quantidade : dados.Quantidade;
        var movimento = await motor.MovimentarAsync(artigo, dados.ArmazemId, dados.Tipo, quantidade, artigo.CustoMedio, null, null, dados.Motivo.Trim());
        await db.SaveChangesAsync();
        auditoria.Registar(dados.Tipo == TipoMovimentoStock.Perda ? "stock.perda" : "stock.ajuste", "Artigo", artigo.Id,
            new { artigo.Codigo, Quantidade = quantidade, Armazem = dados.ArmazemId, Motivo = dados.Motivo.Trim(), Movimento = movimento.Id });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterArtigoAsync(artigo.Id);
    }

    public async Task<ArtigoDto> TransferirAsync(TransferirStock dados)
    {
        if (dados.ArmazemOrigemId == dados.ArmazemDestinoId)
            throw new RegraNegocioException("Os armazéns de origem e destino têm de ser diferentes.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var artigo = await ArtigoActivoAsync(dados.ArtigoId);
        var origem = await ArmazemActivoAsync(dados.ArmazemOrigemId);
        var destino = await ArmazemActivoAsync(dados.ArmazemDestinoId);
        await TransferirLinhaAsync(artigo, origem, destino, dados.Quantidade, MotivoTransferencia(origem, destino, dados.Motivo));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterArtigoAsync(artigo.Id);
    }

    /// <summary>Vários artigos de um armazém para outro, numa só operação: se um não tiver stock suficiente, nenhum é transferido.</summary>
    public async Task TransferirVariosAsync(TransferirVarios dados)
    {
        if (dados.ArmazemOrigemId == dados.ArmazemDestinoId)
            throw new RegraNegocioException("Os armazéns de origem e destino têm de ser diferentes.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var origem = await ArmazemActivoAsync(dados.ArmazemOrigemId);
        var destino = await ArmazemActivoAsync(dados.ArmazemDestinoId);
        var motivo = MotivoTransferencia(origem, destino, dados.Motivo);
        foreach (var linha in dados.Linhas)
            await TransferirLinhaAsync(await ArtigoActivoAsync(linha.ArtigoId), origem, destino, linha.Quantidade, motivo);
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
    }

    private static string MotivoTransferencia(Armazem origem, Armazem destino, string? motivo) =>
        $"{origem.Nome} → {destino.Nome}" + (string.IsNullOrWhiteSpace(motivo) ? "" : $": {motivo.Trim()}");

    private async Task TransferirLinhaAsync(Artigo artigo, Armazem origem, Armazem destino, decimal quantidade, string motivo)
    {
        // A saída nunca pode deixar a origem negativa (não se transfere o que não existe).
        await motor.MovimentarAsync(artigo, origem.Id, TipoMovimentoStock.TransferenciaSaida, -quantidade, artigo.CustoMedio, null, null, motivo);
        var saldoOrigem = await motor.SaldoAsync(artigo.Id, origem.Id);
        if (saldoOrigem.Quantidade < 0)
            throw new RegraNegocioException($"Só existem {saldoOrigem.Quantidade + quantidade:0.###} de {artigo.Nome} em {origem.Nome}.");
        await motor.MovimentarAsync(artigo, destino.Id, TipoMovimentoStock.TransferenciaEntrada, quantidade, artigo.CustoMedio, null, null, motivo);
        auditoria.Registar("stock.transferencia", "Artigo", artigo.Id, new { artigo.Codigo, Quantidade = quantidade, De = origem.Nome, Para = destino.Nome });
    }

    // ---------- Inventários ----------

    public async Task<IReadOnlyList<InventarioResumo>> ListarInventariosAsync(CancellationToken ct) =>
        await db.Inventarios.AsNoTracking().OrderByDescending(i => i.CriadoEmUtc).Take(100)
            .Select(i => new InventarioResumo(i.Id, i.Armazem.Nome, i.Estado, i.CriadoEmUtc, i.ConfirmadoEmUtc, i.Linhas.Count,
                i.Linhas.Count(l => l.QuantidadeContada != l.QuantidadeSistema), i.Titulo,
                i.Estado == EstadoInventario.Confirmado && i.Linhas.Any(l => l.CustoUnitario != null)
                    ? i.Linhas.Sum(l => Math.Round(l.QuantidadeContada * (l.CustoUnitario ?? 0), 2)) : null))
            .ToListAsync(ct);

    public async Task<InventarioDto> ObterInventarioAsync(int id)
    {
        var inv = await db.Inventarios.AsNoTracking().Include(i => i.Armazem)
            .Include(i => i.Linhas).ThenInclude(l => l.Artigo).ThenInclude(a => a.UnidadeMedida)
            .Include(i => i.Linhas).ThenInclude(l => l.Artigo).ThenInclude(a => a.Categoria).ThenInclude(c => c!.CategoriaPai)
            .FirstOrDefaultAsync(i => i.Id == id) ?? throw new NaoEncontradoException("Inventário não encontrado.");
        var nomes = await utilizadores.NomesAsync(new[] { inv.CriadoPorId, inv.ConfirmadoPorId }.Where(x => x is not null).Select(x => x!.Value));
        return new InventarioDto(inv.Id, inv.ArmazemId, inv.Armazem.Nome, inv.Estado, inv.CriadoEmUtc,
            inv.CriadoPorId is int c ? nomes.GetValueOrDefault(c) : null, inv.ConfirmadoEmUtc,
            inv.ConfirmadoPorId is int cf ? nomes.GetValueOrDefault(cf) : null, inv.Observacoes,
            [.. inv.Linhas.OrderBy(l => l.Artigo.Nome).Select(l => new InventarioLinhaDto(l.Id, l.ArtigoId, l.Artigo.Codigo, l.Artigo.Nome,
                l.Artigo.UnidadeMedida.Codigo, l.QuantidadeSistema, l.QuantidadeContada, l.QuantidadeContada - l.QuantidadeSistema, l.Artigo.Tipo,
                l.Artigo.CategoriaId, l.Artigo.Categoria?.CategoriaPai?.Nome ?? l.Artigo.Categoria?.Nome, l.Artigo.Categoria?.CategoriaPai is null ? null : l.Artigo.Categoria.Nome,
                l.Artigo.Localizacao)
            {
                CustoUnitario = inv.Estado switch
                {
                    EstadoInventario.Aberto => CustoDe(l, l.Artigo),
                    EstadoInventario.Confirmado => l.CustoUnitario,
                    _ => null,
                },
                CustoEditavel = inv.Estado == EstadoInventario.Aberto && l.Artigo.CustoMedio == 0,
            })],
            inv.RowVersion, inv.Titulo);
    }

    /// <summary>Valor unitário de uma linha: o custo médio do artigo; sem ele, o custo escrito na contagem.</summary>
    private static decimal CustoDe(InventarioLinha linha, Artigo artigo) => artigo.CustoMedio > 0 ? artigo.CustoMedio : linha.CustoUnitario ?? 0;

    private static string TituloInventario(string? titulo) =>
        string.IsNullOrWhiteSpace(titulo) ? throw new RegraNegocioException("Escreva o título do inventário.") : titulo.Trim();

    /// <summary>
    /// Abre um inventário com todos os artigos activos e o saldo actual do armazém (contagem inicial = saldo).
    /// Inventário a zero (<see cref="NovoInventario.Zerar"/>): todas as contagens começam em 0 e entram também os artigos
    /// inactivos que ainda têm saldo; ao confirmar, o stock do armazém fica todo a zero (com movimentos de inventário e
    /// auditoria, como qualquer inventário: nada é apagado).
    /// Inventário em branco (<see cref="NovoInventario.Vazio"/>): abre sem linhas e os artigos são acrescentados um a um
    /// durante a contagem; ao confirmar, só os artigos da lista são acertados.
    /// </summary>
    public async Task<InventarioDto> CriarInventarioAsync(NovoInventario dados)
    {
        var titulo = TituloInventario(dados.Titulo);
        await using var transacao = await db.Database.BeginTransactionAsync();
        await ArmazemActivoAsync(dados.ArmazemId);
        if (await db.Inventarios.AnyAsync(i => i.ArmazemId == dados.ArmazemId && i.Estado == EstadoInventario.Aberto))
            throw new ConflitoException("Já existe um inventário aberto neste armazém.");
        var saldos = await db.StockSaldos.AsNoTracking().Where(s => s.ArmazemId == dados.ArmazemId).ToDictionaryAsync(s => s.ArtigoId, s => s.Quantidade);
        var vazio = dados.Vazio && !dados.Zerar;
        var artigos = vazio ? [] : await db.Artigos.AsNoTracking().Where(a => a.Activo).Select(a => a.Id).ToListAsync();
        if (dados.Zerar)
            artigos = [.. artigos.Union(saldos.Where(s => s.Value != 0).Select(s => s.Key))];
        if (artigos.Count == 0 && !vazio)
            throw new RegraNegocioException("Não há artigos activos para inventariar.");
        var observacoes = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim();
        var inventario = new Inventario
        {
            ArmazemId = dados.ArmazemId,
            Titulo = titulo,
            Observacoes = dados.Zerar ? observacoes ?? "Inventário a zero: todo o stock deste armazém passa a 0." : observacoes,
            Linhas = [.. artigos.Select(id => new InventarioLinha
            {
                ArtigoId = id,
                QuantidadeSistema = saldos.GetValueOrDefault(id),
                QuantidadeContada = dados.Zerar ? 0 : Math.Max(0, saldos.GetValueOrDefault(id)),
            })],
        };
        db.Inventarios.Add(inventario);
        await db.SaveChangesAsync();
        auditoria.Registar("inventario.criar", "Inventario", inventario.Id, new { Titulo = titulo, dados.ArmazemId, Artigos = artigos.Count, dados.Zerar, Vazio = vazio });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterInventarioAsync(inventario.Id);
    }

    public async Task<InventarioDto> GuardarContagemAsync(int id, GuardarContagem dados)
    {
        var inventario = await CarregarInventarioAbertoAsync(id, dados.RowVersion);
        foreach (var c in dados.Linhas)
        {
            var linha = inventario.Linhas.FirstOrDefault(l => l.Id == c.LinhaId) ?? throw new RegraNegocioException("Linha de inventário inválida.");
            linha.QuantidadeContada = decimal.Round(c.QuantidadeContada, 3, MidpointRounding.AwayFromZero);
            // Se entretanto o artigo ganhou custo (ex.: uma compra), manda o custo médio: ver CustoDe.
            if (c.CustoUnitario is decimal custo)
                linha.CustoUnitario = decimal.Round(custo, 4, MidpointRounding.AwayFromZero);
        }
        if (dados.Titulo is not null)
            inventario.Titulo = TituloInventario(dados.Titulo);
        inventario.Observacoes = string.IsNullOrWhiteSpace(dados.Observacoes) ? inventario.Observacoes : dados.Observacoes.Trim();
        await db.SaveChangesAsync();
        return await ObterInventarioAsync(id);
    }

    /// <summary>Acrescenta um artigo activo ao inventário aberto, com o saldo actual do armazém e a quantidade contada.</summary>
    public async Task<InventarioDto> AcrescentarLinhaInventarioAsync(int id, AcrescentarLinhaInventario dados)
    {
        var inventario = await CarregarInventarioAbertoAsync(id, dados.RowVersion);
        var artigo = await db.Artigos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dados.ArtigoId)
            ?? throw new NaoEncontradoException("Artigo não encontrado.");
        if (!artigo.Activo)
            throw new RegraNegocioException($"O artigo «{artigo.Nome}» está inactivo.");
        if (inventario.Linhas.Any(l => l.ArtigoId == artigo.Id))
            throw new RegraNegocioException($"O artigo «{artigo.Nome}» já está neste inventário.");
        var saldo = await db.StockSaldos.AsNoTracking().Where(x => x.ArmazemId == inventario.ArmazemId && x.ArtigoId == artigo.Id)
            .Select(x => (decimal?)x.Quantidade).FirstOrDefaultAsync() ?? 0;
        var linha = new InventarioLinha
        {
            ArtigoId = artigo.Id,
            QuantidadeSistema = saldo,
            QuantidadeContada = decimal.Round(dados.QuantidadeContada, 3, MidpointRounding.AwayFromZero),
        };
        inventario.Linhas.Add(linha);
        auditoria.Registar("inventario.acrescentar", "Inventario", id, new { artigo.Id, artigo.Nome, linha.QuantidadeContada });
        await db.SaveChangesAsync();
        return await ObterInventarioAsync(id);
    }

    /// <summary>Retira um artigo da lista de um inventário aberto (por exemplo, acrescentado por engano).</summary>
    public async Task<InventarioDto> RetirarLinhaInventarioAsync(int id, int linhaId, byte[]? versao)
    {
        var inventario = await CarregarInventarioAbertoAsync(id, versao);
        var linha = inventario.Linhas.FirstOrDefault(l => l.Id == linhaId) ?? throw new NaoEncontradoException("Linha de inventário não encontrada.");
        inventario.Linhas.Remove(linha);
        db.InventarioLinhas.Remove(linha);
        auditoria.Registar("inventario.retirar", "Inventario", id, new { linha.ArtigoId, linha.QuantidadeContada });
        await db.SaveChangesAsync();
        return await ObterInventarioAsync(id);
    }

    /// <summary>
    /// Confirma: o stock de cada artigo passa a ser a quantidade contada. A diferença é calculada contra o saldo
    /// no momento da confirmação (vendas feitas depois de abrir o inventário são tidas em conta). Cada linha guarda o custo com que
    /// é valorizada; nos artigos ainda sem custo, o escrito na contagem passa a ser o custo médio.
    /// </summary>
    public async Task<InventarioDto> ConfirmarInventarioAsync(int id, byte[]? versao)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var inventario = await CarregarInventarioAbertoAsync(id, versao);
        if (inventario.Linhas.Count == 0)
            throw new RegraNegocioException("Acrescente pelo menos um artigo antes de confirmar o inventário.");
        TituloInventario(inventario.Titulo);
        var artigos = await db.Artigos.Where(a => inventario.Linhas.Select(l => l.ArtigoId).Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var ajustados = 0;
        var custosDefinidos = new List<object>();
        foreach (var linha in inventario.Linhas)
        {
            var saldo = await motor.SaldoAsync(linha.ArtigoId, inventario.ArmazemId);
            linha.QuantidadeSistema = saldo.Quantidade;
            var artigo = artigos[linha.ArtigoId];
            linha.CustoUnitario = CustoDe(linha, artigo);
            if (artigo.CustoMedio == 0 && linha.CustoUnitario > 0)
            {
                artigo.CustoMedio = artigo.UltimoCusto = linha.CustoUnitario.Value;
                custosDefinidos.Add(new { artigo.Codigo, artigo.Nome, artigo.CustoMedio });
            }
            var diferenca = linha.QuantidadeContada - saldo.Quantidade;
            if (diferenca == 0) continue;
            await motor.MovimentarAsync(artigo, inventario.ArmazemId, TipoMovimentoStock.Inventario, diferenca, artigo.CustoMedio,
                "InventarioLinha", linha.Id, $"Inventário n.º {inventario.Id}", ignorarNegativo: true);
            ajustados++;
        }
        inventario.Estado = EstadoInventario.Confirmado;
        inventario.ConfirmadoEmUtc = DateTime.UtcNow;
        inventario.ConfirmadoPorId = actual.Id;
        auditoria.Registar("inventario.confirmar", "Inventario", id, new
        {
            inventario.Titulo, inventario.ArmazemId, ArtigosAjustados = ajustados,
            ValorContado = inventario.Linhas.Sum(l => decimal.Round(l.QuantidadeContada * (l.CustoUnitario ?? 0), 2, MidpointRounding.AwayFromZero)),
            CustosDefinidos = custosDefinidos,
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterInventarioAsync(id);
    }

    public async Task CancelarInventarioAsync(int id, byte[]? versao)
    {
        var inventario = await CarregarInventarioAbertoAsync(id, versao);
        inventario.Estado = EstadoInventario.Cancelado;
        auditoria.Registar("inventario.cancelar", "Inventario", id, null);
        await db.SaveChangesAsync();
    }

    // ---------- Auxiliares ----------

    private async Task<Inventario> CarregarInventarioAbertoAsync(int id, byte[]? versao)
    {
        var inventario = await db.Inventarios.Include(i => i.Linhas).FirstOrDefaultAsync(i => i.Id == id)
                         ?? throw new NaoEncontradoException("Inventário não encontrado.");
        db.VerificarVersao(inventario, versao);
        if (inventario.Estado != EstadoInventario.Aberto)
            throw new RegraNegocioException("O inventário já não está aberto.");
        inventario.AlteradoEmUtc = DateTime.UtcNow;
        return inventario;
    }

    private async Task<Artigo> ArtigoActivoAsync(int id) =>
        await db.Artigos.FirstOrDefaultAsync(a => a.Id == id && a.Activo) ?? throw new RegraNegocioException("Artigo inexistente ou inactivo.");

    private async Task<Armazem> ArmazemActivoAsync(int id) =>
        await db.Armazens.FirstOrDefaultAsync(a => a.Id == id && a.Activo) ?? throw new RegraNegocioException("Armazém inexistente ou inactivo.");
}
