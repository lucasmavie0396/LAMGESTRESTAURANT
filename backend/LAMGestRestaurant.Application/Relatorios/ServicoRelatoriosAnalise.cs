using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

// ---------- Engenharia do menu ----------

/// <summary>
/// Classe de um prato na engenharia do menu (popularidade × margem, dentro da sua categoria).
/// <see cref="SemCusto"/>: sem custo conhecido (nem ficha técnica nem custo de referência): fica fora da classificação.
/// </summary>
public enum ClasseMenu { Estrela, CavaloBatalha, QuebraCabeca, Cao, SemCusto }

/// <summary>
/// Produto vendido no período. Receita = vendido sem IVA; Margem = receita − custo; Mix = parte das unidades vendidas da categoria.
/// <see cref="MixMinimo"/> e <see cref="MargemMediaCategoria"/>: os limites da categoria que decidem a classe.
/// </summary>
public record ProdutoEngenharia(int ProdutoId, string Codigo, string Produto, string Categoria, decimal Quantidade, decimal Receita, decimal Custo,
    decimal Margem, decimal MargemUnitaria, decimal MixPercentagem, decimal MixMinimo, decimal MargemMediaCategoria, ClasseMenu Classe);

public record ResumoClasseMenu(ClasseMenu Classe, int Produtos, decimal Quantidade, decimal Receita, decimal Margem);

public record RelatorioEngenhariaMenu(DateOnly Desde, DateOnly Ate, IReadOnlyList<ProdutoEngenharia> Produtos, IReadOnlyList<ResumoClasseMenu> PorClasse,
    decimal Receita, decimal Margem, string Metodologia);

// ---------- Comparação com outro período ----------

/// <summary>Com que período se compara: o anterior com o mesmo número de dias, ou as mesmas datas do ano anterior.</summary>
public enum BaseComparacao { PeriodoAnterior, AnoAnterior }

/// <summary>Um indicador nos dois períodos. <see cref="VariacaoPercentagem"/> null quando o anterior é zero.</summary>
public record LinhaComparacao(string Rotulo, decimal Actual, decimal Anterior, decimal Variacao, decimal? VariacaoPercentagem,
    decimal QuantidadeActual = 0, decimal QuantidadeAnterior = 0);

public record RelatorioComparacao(DateOnly Desde, DateOnly Ate, DateOnly DesdeAnterior, DateOnly AteAnterior, BaseComparacao Base,
    IReadOnlyList<LinhaComparacao> Indicadores, IReadOnlyList<LinhaComparacao> PorCategoria, IReadOnlyList<LinhaComparacao> PorTipo,
    IReadOnlyList<LinhaComparacao> PorMetodo, IReadOnlyList<LinhaComparacao> Produtos, string Metodologia);

// ---------- Custo teórico e custo real ----------

/// <summary>
/// Artigo no período, em quantidade e valor (positivo = saiu do stock). Teórico = o que as fichas técnicas mandaram sair pelas vendas e pelo
/// consumo interno; Perdas, Inventário (acertos das contagens) e Ajustes (manuais) são o resto que saiu; Real = a soma; Desvio = Real − Teórico.
/// <see cref="Contado"/>: o artigo foi contado num inventário confirmado no período (sem contagem, o real só tem as perdas registadas).
/// </summary>
public record ArtigoCustoReal(int ArtigoId, string Codigo, string Artigo, string Unidade,
    decimal Teorico, decimal Perdas, decimal Inventario, decimal Ajustes, decimal Real, decimal Desvio, decimal? DesvioPercentagem,
    decimal ValorTeorico, decimal ValorPerdas, decimal ValorInventario, decimal ValorAjustes, decimal ValorReal, decimal ValorDesvio, bool Contado);

/// <summary>Custos em percentagem da receita (vendas sem IVA e sem taxas de entrega): null sem vendas.</summary>
public record RelatorioCustoReal(DateOnly Desde, DateOnly Ate, string? Armazem, decimal Receita,
    decimal CustoTeorico, decimal CustoReal, decimal Desvio, decimal? CustoTeoricoPercentagem, decimal? CustoRealPercentagem,
    int InventariosConfirmados, int ArtigosContados, IReadOnlyList<ArtigoCustoReal> Artigos, string Metodologia);

/// <summary>Relatórios de análise para a gerência: engenharia do menu, comparação de períodos e custo teórico × real.</summary>
public class ServicoRelatoriosAnalise(IAppDbContext db, ConfiguracoesSistema config, ServicoRelatorios relatorios)
{
    /// <summary>Popular = mix de pelo menos 70% da parte igual (1 ÷ número de pratos da categoria): a regra habitual da engenharia do menu.</summary>
    public const decimal FactorPopularidade = 0.7m;

    public const string MetodologiaEngenharia =
        "Pratos pagos no período, comparados só com os da mesma categoria. Receita = vendido sem IVA (antes dos descontos ao nível da conta); " +
        "custo = ficha técnica (baixa de stock) ou custo de referência do produto; margem = receita − custo. " +
        "Popular: vendeu pelo menos 70% da parte igual da categoria (1 ÷ número de pratos). Margem alta: margem por unidade igual ou acima da média da categoria. " +
        "Estrela = popular e margem alta (manter e destacar). Cavalo de batalha = popular e margem baixa (rever o preço ou o custo da ficha). " +
        "Quebra-cabeça = pouco vendido e margem alta (promover, mudar o lugar no menu). Cão = pouco vendido e margem baixa (reformular ou retirar). " +
        "Sem custo: sem ficha técnica nem custo de referência, fora da classificação.";

    public const string MetodologiaComparacao =
        "Vendas = pedidos pagos, pela data em que fecharam, como no relatório de vendas. Período anterior: os mesmos dias imediatamente antes; " +
        "ano anterior: as mesmas datas um ano antes (os dias da semana podem não coincidir). Variação = actual − anterior; " +
        "a percentagem não aparece quando o anterior é zero. Produtos: os 30 que mais venderam em cada período.";

    public const string MetodologiaCustoReal =
        "Teórico = artigos que as fichas técnicas mandaram sair pelas vendas e pelo consumo interno (menos os estornos). " +
        "Real = teórico + perdas registadas + acertos dos inventários confirmados + ajustes manuais (negativo = entrou). Desvio = real − teórico: " +
        "o que saiu sem venda (desperdício, porções maiores, fichas desactualizadas, faltas). Valores ao custo registado em cada movimento (sem IVA). " +
        "Sem inventário no período, o real só tem as perdas e os ajustes registados: conte os artigos para ver o desvio verdadeiro. " +
        "Percentagens sobre a receita: vendas sem IVA e sem taxas de entrega.";

    // ---------- Engenharia do menu ----------

    public async Task<RelatorioEngenhariaMenu> EngenhariaMenuAsync(DateOnly desde, DateOnly ate, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var vendidos = await relatorios.ProdutosVendidosAsync(inicio, fim, ct);

        // Um produto vendido em várias unidades conta como um só prato.
        var produtos = vendidos.GroupBy(v => v.ProdutoId)
            .Select(g => new
            {
                g.Key, g.First().Codigo, g.First().Produto, g.First().CategoriaId, g.First().Categoria,
                Quantidade = g.Sum(v => v.Quantidade), Receita = g.Sum(v => v.Total - v.Imposto), Custo = Arredondar(g.Sum(v => v.Custo)),
            })
            .Where(p => p.Quantidade > 0)
            .ToList();

        var linhas = new List<ProdutoEngenharia>();
        foreach (var categoria in produtos.GroupBy(p => p.CategoriaId))
        {
            var comCusto = categoria.Where(p => p.Custo > 0).ToList();
            var quantidade = comCusto.Sum(p => p.Quantidade);
            var mixMinimo = comCusto.Count == 0 ? 0m : Arredondar(100m / comCusto.Count * FactorPopularidade);
            var margemMedia = quantidade == 0 ? 0m : Arredondar(comCusto.Sum(p => p.Receita - p.Custo) / quantidade);
            var mixTodos = categoria.Sum(p => p.Quantidade);
            foreach (var p in categoria)
            {
                var margem = p.Receita - p.Custo;
                var unitaria = Arredondar(margem / p.Quantidade);
                var semCusto = p.Custo <= 0;
                var mix = Arredondar(p.Quantidade * 100m / (semCusto ? mixTodos : quantidade));
                var classe = semCusto ? ClasseMenu.SemCusto
                    : (mix >= mixMinimo, unitaria >= margemMedia) switch
                    {
                        (true, true) => ClasseMenu.Estrela,
                        (true, false) => ClasseMenu.CavaloBatalha,
                        (false, true) => ClasseMenu.QuebraCabeca,
                        _ => ClasseMenu.Cao,
                    };
                linhas.Add(new ProdutoEngenharia(p.Key, p.Codigo, p.Produto, p.Categoria, p.Quantidade, p.Receita, p.Custo, margem, unitaria,
                    mix, semCusto ? 0m : mixMinimo, semCusto ? 0m : margemMedia, classe));
            }
        }

        var ordenadas = linhas.OrderBy(l => l.Categoria).ThenBy(l => l.Classe).ThenByDescending(l => l.Margem).ThenBy(l => l.Produto).ToList();
        return new RelatorioEngenhariaMenu(desde, ate, ordenadas,
            [.. Enum.GetValues<ClasseMenu>().Select(c => linhas.Where(l => l.Classe == c).ToList())
                .Where(g => g.Count > 0)
                .Select(g => new ResumoClasseMenu(g[0].Classe, g.Count, g.Sum(l => l.Quantidade), g.Sum(l => l.Receita), g.Sum(l => l.Margem)))],
            linhas.Sum(l => l.Receita), linhas.Sum(l => l.Margem), MetodologiaEngenharia);
    }

    // ---------- Comparação com outro período ----------

    /// <summary>Período com que se compara: o mesmo número de dias logo antes, ou as mesmas datas um ano antes (29/02 passa a 28/02).</summary>
    public static (DateOnly Desde, DateOnly Ate) PeriodoComparado(DateOnly desde, DateOnly ate, BaseComparacao base_) => base_ switch
    {
        BaseComparacao.AnoAnterior => (desde.AddYears(-1), ate.AddYears(-1)),
        _ => (desde.AddDays(-(ate.DayNumber - desde.DayNumber + 1)), desde.AddDays(-1)),
    };

    public async Task<RelatorioComparacao> ComparacaoAsync(DateOnly desde, DateOnly ate, BaseComparacao base_, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (desdeAnterior, ateAnterior) = PeriodoComparado(desde, ate, base_);
        var actual = await relatorios.VendasAsync(desde, ate, ct);
        var anterior = await relatorios.VendasAsync(desdeAnterior, ateAnterior, ct);

        static decimal PorDia(RelatorioVendas r) => Arredondar(r.TotalVendas / r.PorDia.Count);
        var indicadores = new List<LinhaComparacao>
        {
            Linha("Vendas", actual.TotalVendas, anterior.TotalVendas),
            Linha("Contas pagas", actual.NumeroPedidos, anterior.NumeroPedidos),
            Linha("Valor médio por conta", actual.TicketMedio, anterior.TicketMedio),
            Linha("Média por dia", PorDia(actual), PorDia(anterior)),
            Linha("Descontos", actual.Descontos, anterior.Descontos),
            Linha("Receita sem IVA", actual.ReceitaLiquida, anterior.ReceitaLiquida),
            Linha("Custo estimado", actual.CustoEstimado, anterior.CustoEstimado),
            Linha("Margem estimada", actual.MargemEstimada, anterior.MargemEstimada),
            // Diferença em pontos percentuais (uma percentagem de uma percentagem confunde).
            Linha("Margem (%)", actual.MargemPercentagem ?? 0m, anterior.MargemPercentagem ?? 0m) with { VariacaoPercentagem = null },
            Linha("Gorjetas", actual.Gorjetas, anterior.Gorjetas),
            Linha("Anulações (estornos)", actual.Cancelamentos.ValorEstornado, anterior.Cancelamentos.ValorEstornado),
        };

        static IReadOnlyList<LinhaComparacao> Grupos(IEnumerable<(string Rotulo, decimal Valor, decimal Quantidade)> actual,
            IEnumerable<(string Rotulo, decimal Valor, decimal Quantidade)> anterior)
        {
            var a = actual.GroupBy(x => x.Rotulo).ToDictionary(g => g.Key, g => (Valor: g.Sum(x => x.Valor), Quantidade: g.Sum(x => x.Quantidade)));
            var b = anterior.GroupBy(x => x.Rotulo).ToDictionary(g => g.Key, g => (Valor: g.Sum(x => x.Valor), Quantidade: g.Sum(x => x.Quantidade)));
            return [.. a.Keys.Union(b.Keys)
                .Select(k => Linha(k, a.GetValueOrDefault(k).Valor, b.GetValueOrDefault(k).Valor, a.GetValueOrDefault(k).Quantidade, b.GetValueOrDefault(k).Quantidade))
                .OrderByDescending(l => Math.Max(l.Actual, l.Anterior)).ThenBy(l => l.Rotulo)];
        }

        // Produtos: os 30 mais vendidos de cada período (pelo nome, como aparecem nos talões).
        var topActual = actual.Produtos.GroupBy(p => p.Produto).OrderByDescending(g => g.Sum(p => p.Total)).Take(30).Select(g => g.Key);
        var topAnterior = anterior.Produtos.GroupBy(p => p.Produto).OrderByDescending(g => g.Sum(p => p.Total)).Take(30).Select(g => g.Key);
        var top = topActual.Union(topAnterior).ToHashSet();

        return new RelatorioComparacao(desde, ate, desdeAnterior, ateAnterior, base_, indicadores,
            Grupos(actual.PorCategoria.Select(c => (c.Categoria, c.Total, c.Quantidade)), anterior.PorCategoria.Select(c => (c.Categoria, c.Total, c.Quantidade))),
            Grupos(actual.PorTipo.Select(t => (t.Rotulo, t.Valor, (decimal)t.Quantidade)), anterior.PorTipo.Select(t => (t.Rotulo, t.Valor, (decimal)t.Quantidade))),
            Grupos(actual.PorMetodo.Select(m => (m.Rotulo, m.Valor, (decimal)m.Quantidade)), anterior.PorMetodo.Select(m => (m.Rotulo, m.Valor, (decimal)m.Quantidade))),
            Grupos(actual.Produtos.Where(p => top.Contains(p.Produto)).Select(p => (p.Produto, p.Total, p.Quantidade)),
                anterior.Produtos.Where(p => top.Contains(p.Produto)).Select(p => (p.Produto, p.Total, p.Quantidade))),
            MetodologiaComparacao);
    }

    private static LinhaComparacao Linha(string rotulo, decimal actual, decimal anterior, decimal quantidadeActual = 0, decimal quantidadeAnterior = 0) =>
        new(rotulo, actual, anterior, actual - anterior,
            anterior == 0 ? null : decimal.Round((actual - anterior) * 100m / Math.Abs(anterior), 1, MidpointRounding.AwayFromZero),
            quantidadeActual, quantidadeAnterior);

    // ---------- Custo teórico e custo real ----------

    private static readonly TipoMovimentoStock[] TiposTeorico =
        [TipoMovimentoStock.SaidaVenda, TipoMovimentoStock.EstornoVenda, TipoMovimentoStock.ConsumoInterno, TipoMovimentoStock.EstornoConsumo];

    private static readonly TipoMovimentoStock[] TiposCustoReal =
        [.. TiposTeorico, TipoMovimentoStock.Perda, TipoMovimentoStock.Inventario, TipoMovimentoStock.Ajuste];

    public async Task<RelatorioCustoReal> CustoRealAsync(DateOnly desde, DateOnly ate, int? armazemId, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var nomeArmazem = armazemId is int a0
            ? await db.Armazens.AsNoTracking().Where(a => a.Id == a0).Select(a => a.Nome).FirstOrDefaultAsync(ct) ?? throw new NaoEncontradoException("Armazém não encontrado.")
            : null;

        var movimentos = await db.MovimentosStock.AsNoTracking()
            .Where(m => m.DataUtc >= inicio && m.DataUtc < fim && TiposCustoReal.Contains(m.Tipo) && (armazemId == null || m.ArmazemId == armazemId))
            .GroupBy(m => new { m.ArtigoId, m.Tipo })
            .Select(g => new { g.Key.ArtigoId, g.Key.Tipo, Quantidade = g.Sum(m => m.Quantidade), Valor = g.Sum(m => m.Quantidade * m.CustoUnitario) })
            .ToListAsync(ct);
        var ids = movimentos.Select(m => m.ArtigoId).Distinct().ToList();
        var artigos = await db.Artigos.AsNoTracking().Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Codigo, a.Nome, Unidade = a.UnidadeMedida.Codigo })
            .ToDictionaryAsync(a => a.Id, ct);

        var inventarios = db.Inventarios.AsNoTracking()
            .Where(i => i.Estado == EstadoInventario.Confirmado && i.ConfirmadoEmUtc >= inicio && i.ConfirmadoEmUtc < fim && (armazemId == null || i.ArmazemId == armazemId));
        var numeroInventarios = await inventarios.CountAsync(ct);
        var contados = (await inventarios.SelectMany(i => i.Linhas.Select(l => l.ArtigoId)).Distinct().ToListAsync(ct)).ToHashSet();

        var linhas = new List<ArtigoCustoReal>();
        foreach (var g in movimentos.GroupBy(m => m.ArtigoId))
        {
            // Tudo como saída: positivo = saiu do stock.
            (decimal Q, decimal V) Soma(params TipoMovimentoStock[] tipos) =>
                (-g.Where(m => tipos.Contains(m.Tipo)).Sum(m => m.Quantidade), Arredondar(-g.Where(m => tipos.Contains(m.Tipo)).Sum(m => m.Valor)));
            var teorico = Soma(TiposTeorico);
            var perdas = Soma(TipoMovimentoStock.Perda);
            var inventario = Soma(TipoMovimentoStock.Inventario);
            var ajustes = Soma(TipoMovimentoStock.Ajuste);
            var desvio = (Q: perdas.Q + inventario.Q + ajustes.Q, V: perdas.V + inventario.V + ajustes.V);
            if (teorico.Q == 0 && desvio.Q == 0 && teorico.V == 0 && desvio.V == 0) continue;
            var a = artigos[g.Key];
            linhas.Add(new ArtigoCustoReal(a.Id, a.Codigo, a.Nome, a.Unidade,
                teorico.Q, perdas.Q, inventario.Q, ajustes.Q, teorico.Q + desvio.Q, desvio.Q,
                teorico.Q == 0 ? null : decimal.Round(desvio.Q * 100m / Math.Abs(teorico.Q), 1, MidpointRounding.AwayFromZero),
                teorico.V, perdas.V, inventario.V, ajustes.V, teorico.V + desvio.V, desvio.V, contados.Contains(a.Id)));
        }

        // Receita do período: vendas pagas sem IVA e sem taxas de entrega (como a receita líquida do relatório de vendas).
        var receita = await db.Pedidos.AsNoTracking()
            .Where(p => p.Estado == EstadoPedido.Pago && p.FechadoEmUtc >= inicio && p.FechadoEmUtc < fim)
            .SumAsync(p => (decimal?)(p.Total - p.Impostos - p.TaxaEntrega), ct) ?? 0m;
        var custoTeorico = linhas.Sum(l => l.ValorTeorico);
        var custoReal = linhas.Sum(l => l.ValorReal);
        decimal? Pct(decimal v) => receita == 0 ? null : decimal.Round(v * 100m / receita, 1, MidpointRounding.AwayFromZero);

        return new RelatorioCustoReal(desde, ate, nomeArmazem, receita, custoTeorico, custoReal, custoReal - custoTeorico, Pct(custoTeorico), Pct(custoReal),
            numeroInventarios, linhas.Count(l => l.Contado),
            [.. linhas.OrderByDescending(l => l.ValorDesvio).ThenByDescending(l => l.ValorReal).ThenBy(l => l.Artigo)],
            MetodologiaCustoReal);
    }

    private static decimal Arredondar(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
}
