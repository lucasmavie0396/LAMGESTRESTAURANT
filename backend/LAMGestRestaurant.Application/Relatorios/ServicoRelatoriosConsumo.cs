using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

/// <summary>Agrupamento do consumo interno: pedidos, valor de venda e custo.</summary>
public record LinhaConsumo(string Rotulo, int Pedidos, decimal Valor, decimal Custo);

public record ProdutoConsumo(string Produto, decimal Quantidade, decimal Valor, decimal Custo);

public record ConsumoPedido(int PedidoId, string Numero, DateTime DataUtc, string Tipo, string? Quem, string? Motivo, string? Mesa,
    string? RegistadoPor, decimal Valor, decimal Custo, string Itens);

/// <summary>
/// Consumo interno do período (pela data do fecho): refeições do pessoal, ofertas, gerência… Não é venda.
/// Valor = preço de venda dos itens; Custo = ingredientes pela ficha técnica (custo médio no momento) ou custo de referência do produto.
/// Anulados: consumos internos anulados no período (pela data da anulação).
/// </summary>
public record RelatorioConsumoInterno(DateOnly Desde, DateOnly Ate, int Pedidos, decimal Valor, decimal Custo,
    IReadOnlyList<LinhaConsumo> PorTipo, IReadOnlyList<LinhaConsumo> PorPessoa, IReadOnlyList<ProdutoConsumo> PorProduto,
    IReadOnlyList<LinhaConsumo> PorDia, IReadOnlyList<ConsumoPedido> Lista, int Anulados, decimal ValorAnulado, decimal LimiteFuncionarioDia);

public class ServicoRelatoriosConsumo(IAppDbContext db, IConsultaUtilizadores utilizadores, ConfiguracoesSistema config)
{
    public const int MaximoPedidos = 20_000;

    public async Task<RelatorioConsumoInterno> ConsumoInternoAsync(DateOnly desde, DateOnly ate, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var pedidos = await db.Pedidos.AsNoTracking()
            .Where(p => p.Estado == EstadoPedido.ConsumoInterno && p.FechadoEmUtc >= inicio && p.FechadoEmUtc < fim)
            .OrderBy(p => p.FechadoEmUtc).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id, p.Numero, Data = p.FechadoEmUtc!.Value, Tipo = p.TipoConsumo!.Value,
                Funcionario = p.ConsumoFuncionario != null ? p.ConsumoFuncionario.Nome : null, p.ConsumoBeneficiario, p.MotivoConsumo,
                Mesa = p.Mesa != null ? p.Mesa.Nome : null, p.ConsumoRegistadoPorId, p.Total, Custo = p.CustoConsumo ?? 0m,
            })
            .Take(MaximoPedidos + 1).ToListAsync(ct);
        if (pedidos.Count > MaximoPedidos)
            throw new RegraNegocioException($"O período tem mais de {MaximoPedidos:N0} consumos internos: escolha um período mais curto.");

        var ids = pedidos.Select(p => p.Id).ToList();
        var itens = await db.PedidoItens.AsNoTracking()
            .Where(i => ids.Contains(i.PedidoId) && !i.Cancelado)
            .Select(i => new { i.Id, i.PedidoId, i.ProdutoId, i.NomeProduto, i.Quantidade, i.Total, CustoReferencia = i.Produto.Custo })
            .ToListAsync(ct);
        var itemIds = itens.Select(i => (int?)i.Id).ToList();
        // Custo de cada item: os artigos que saíram pela ficha técnica; sem ficha, o custo de referência do produto.
        var custosStock = await db.MovimentosStock.AsNoTracking()
            .Where(m => m.Tipo == TipoMovimentoStock.ConsumoInterno && m.OrigemTipo == ServicoBaixaStock.OrigemPedidoItem && itemIds.Contains(m.OrigemId))
            .GroupBy(m => m.OrigemId!.Value)
            .Select(g => new { Item = g.Key, Custo = g.Sum(m => -m.Quantidade * m.CustoUnitario) })
            .ToDictionaryAsync(x => x.Item, x => x.Custo, ct);
        decimal CustoItem(int id, decimal quantidade, decimal referencia) =>
            custosStock.TryGetValue(id, out var c) ? c : quantidade * referencia;

        var nomes = await utilizadores.NomesAsync(pedidos.Where(p => p.ConsumoRegistadoPorId is not null).Select(p => p.ConsumoRegistadoPorId!.Value).Distinct(), ct);
        var diaComercial = await config.DiaComercialAsync();
        var itensPorPedido = itens.ToLookup(i => i.PedidoId);
        var lista = pedidos.Select(p => new ConsumoPedido(p.Id, p.Numero, p.Data, ServicoConsumoInterno.Descrever(p.Tipo),
            p.Funcionario ?? p.ConsumoBeneficiario, p.MotivoConsumo, p.Mesa,
            p.ConsumoRegistadoPorId is int r ? nomes.GetValueOrDefault(r) : null, p.Total, p.Custo,
            string.Join(", ", itensPorPedido[p.Id].Select(i => $"{i.Quantidade:0.###} x {i.NomeProduto}")))).ToList();

        static IReadOnlyList<LinhaConsumo> Agrupar(IEnumerable<(string Rotulo, decimal Valor, decimal Custo)> linhas) =>
            [.. linhas.GroupBy(l => l.Rotulo).Select(g => new LinhaConsumo(g.Key, g.Count(), g.Sum(l => l.Valor), g.Sum(l => l.Custo)))
                .OrderByDescending(l => l.Valor).ThenBy(l => l.Rotulo)];

        var porDia = pedidos.GroupBy(p => diaComercial(p.Data)).ToDictionary(g => g.Key, g => (N: g.Count(), Valor: g.Sum(p => p.Total), Custo: g.Sum(p => p.Custo)));
        var anulados = await db.Pedidos.AsNoTracking()
            .Where(p => p.Estado == EstadoPedido.Cancelado && p.TipoConsumo != null && p.CanceladoEmUtc >= inicio && p.CanceladoEmUtc < fim)
            .Select(p => p.Total).ToListAsync(ct);

        return new RelatorioConsumoInterno(desde, ate, lista.Count, lista.Sum(l => l.Valor), lista.Sum(l => l.Custo),
            Agrupar(lista.Select(l => (l.Tipo, l.Valor, l.Custo))),
            Agrupar(lista.Select(l => (l.Quem ?? "(sem nome)", l.Valor, l.Custo))),
            [.. itens.GroupBy(i => i.NomeProduto)
                .Select(g => new ProdutoConsumo(g.Key, g.Sum(i => i.Quantidade), g.Sum(i => i.Total),
                    CalculoPedido.Arredondar(g.Sum(i => CustoItem(i.Id, i.Quantidade, i.CustoReferencia)))))
                .OrderByDescending(p => p.Valor).ThenBy(p => p.Produto)],
            [.. Enumerable.Range(0, ate.DayNumber - desde.DayNumber + 1).Select(desde.AddDays)
                .Where(porDia.ContainsKey)
                .Select(d => new LinhaConsumo(d.ToString("yyyy-MM-dd"), porDia[d].N, porDia[d].Valor, porDia[d].Custo))],
            lista, anulados.Count, anulados.Sum(),
            await config.DecimalAsync(Domain.Sistema.ChavesConfiguracao.ConsumoLimiteFuncionarioDia));
    }
}
