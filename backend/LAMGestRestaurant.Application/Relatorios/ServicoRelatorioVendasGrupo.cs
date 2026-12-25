using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

public enum AgrupamentoVendas { Posto, Zona }

public record ProdutoGrupo(string Codigo, string Produto, string Unidade, decimal Quantidade, decimal Total);
/// <summary><see cref="SemIva"/> + <see cref="Iva"/> = <see cref="Total"/>. <see cref="Media"/>: valor médio por venda.</summary>
public record TotaisGrupo(int Vendas, decimal Total, decimal SemIva, decimal Iva, decimal Descontos, decimal Media);
/// <summary><see cref="Cruzado"/>: as zonas vendidas neste posto ou, no relatório por zona, os postos onde se pagou. Dias: só os que têm vendas.</summary>
public record GrupoVendas(int Id, string Nome, TotaisGrupo Totais, IReadOnlyList<LinhaValor> Metodos, IReadOnlyList<LinhaValor> Cruzado,
    IReadOnlyList<VendaDia> Dias, IReadOnlyList<ProdutoGrupo> Produtos);
/// <summary>Posto ou zona que se pode escolher. <see cref="Id"/> 0: «Sem mesa» (ou «Sem caixa»).</summary>
public record OpcaoGrupo(int Id, string Nome, bool Escolhido);
/// <summary><see cref="Filtrado"/>: só os postos ou zonas escolhidos; <see cref="TotalGeral"/> são as vendas de todos, para os comparar.</summary>
public record RelatorioVendasGrupo(DateOnly Desde, DateOnly Ate, AgrupamentoVendas Agrupamento, TotaisGrupo Totais, IReadOnlyList<GrupoVendas> Grupos,
    IReadOnlyList<OpcaoGrupo> Opcoes, bool Filtrado, decimal TotalGeral);

/// <summary>
/// Vendas por posto (o do caixa onde a conta foi paga) ou por zona da mesa. As mesmas vendas do resumo: pedidos pagos, pela data
/// comercial em que fecharam; os totais batem com os dele. Balcão, take away e delivery ficam em «Sem mesa».
/// </summary>
public class ServicoRelatorioVendasGrupo(IAppDbContext db, ConfiguracoesSistema config)
{
    /// <summary>Ids separados por vírgulas («3,5,0»); o que não for um número é ignorado. Vazio = todos.</summary>
    public static IReadOnlyCollection<int> LerIds(string? texto) =>
        [.. (texto ?? "").Split(',').Select(t => int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : -1)
            .Where(id => id >= 0).Distinct()];

    private sealed class LinhaItem
    {
        public int? Grupo { get; init; }
        public int ProdutoId { get; init; }
        public string Unidade { get; init; } = "";
        public decimal Quantidade { get; init; }
        public decimal Total { get; init; }
    }

    public async Task<RelatorioVendasGrupo> ObterAsync(DateOnly desde, DateOnly ate, AgrupamentoVendas agrupamento, IReadOnlyCollection<int>? ids = null, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var diaComercial = await config.DiaComercialAsync();
        var porZona = agrupamento == AgrupamentoVendas.Zona;

        var todas = (await db.Pedidos.AsNoTracking()
                .Where(p => p.Estado == EstadoPedido.Pago && p.FechadoEmUtc >= inicio && p.FechadoEmUtc < fim)
                .Select(p => new
                {
                    p.Id, Fechado = p.FechadoEmUtc!.Value, p.Total, p.Impostos, p.Desconto, p.ZonaId,
                    TerminalId = p.SessaoCaixa != null ? (int?)p.SessaoCaixa.TerminalId : null, Posto = p.SessaoCaixa != null ? p.SessaoCaixa.Terminal.Nome : null,
                    Zona = p.ZonaId != null ? db.Zonas.Where(z => z.Id == p.ZonaId).Select(z => z.Nome).FirstOrDefault() : null,
                }).ToListAsync(ct))
            .Select(p => (p.Id, Grupo: porZona ? p.ZonaId : p.TerminalId, p.Fechado, p.Total, p.Impostos, p.Desconto,
                Posto: p.Posto ?? ServicoRelatorios.SemPosto, Zona: p.Zona ?? ServicoRelatorios.SemZona)).ToList();
        // Escolha: activos, com vendas no período ou já escolhidos; «Sem mesa» no fim. Ids desconhecidos não contam; sem nenhum válido, são todos.
        var comVendas = todas.Where(v => v.Grupo is not null).Select(v => v.Grupo!.Value).Concat(ids ?? []).Distinct().ToList();
        var conhecidos = porZona
            ? await db.Zonas.AsNoTracking().Where(z => z.Activo || comVendas.Contains(z.Id)).OrderBy(z => z.Ordem).ThenBy(z => z.Nome).Select(z => new { z.Id, z.Nome }).ToListAsync(ct)
            : await db.Terminais.AsNoTracking().Where(t => t.Activo || comVendas.Contains(t.Id)).OrderBy(t => t.Nome).Select(t => new { t.Id, t.Nome }).ToListAsync(ct);
        var opcoes = conhecidos.Select(o => new OpcaoGrupo(o.Id, o.Nome, ids?.Contains(o.Id) == true)).ToList();
        if (porZona || ids?.Contains(0) == true || todas.Any(v => v.Grupo is null))
            opcoes.Add(new OpcaoGrupo(0, porZona ? ServicoRelatorios.SemZona : ServicoRelatorios.SemPosto, ids?.Contains(0) == true));
        var escolhidos = opcoes.Where(o => o.Escolhido).ToDictionary(o => o.Id, o => o.Nome);
        var vendas = escolhidos.Count == 0 ? todas : [.. todas.Where(v => escolhidos.ContainsKey(v.Grupo ?? 0))];
        var grupoDaVenda = vendas.ToDictionary(v => v.Id, v => v.Grupo);

        var metodos = (await db.Pagamentos.AsNoTracking()
                .Where(p => p.Estado == EstadoPagamento.Valido && p.Pedido.Estado == EstadoPedido.Pago && p.Pedido.FechadoEmUtc >= inicio && p.Pedido.FechadoEmUtc < fim)
                .Select(p => new { p.PedidoId, Metodo = p.MetodoPagamento.Nome, p.Valor }).ToListAsync(ct))
            .Where(p => grupoDaVenda.ContainsKey(p.PedidoId)).ToLookup(p => grupoDaVenda[p.PedidoId], p => (p.Metodo, p.Valor));

        // Produtos somados no próprio SQL: um ano tem centenas de milhares de linhas.
        var itens = db.PedidoItens.AsNoTracking()
            .Where(i => !i.Cancelado && i.Pedido.Estado == EstadoPedido.Pago && i.Pedido.FechadoEmUtc >= inicio && i.Pedido.FechadoEmUtc < fim);
        var linhas = porZona
            ? itens.Select(i => new LinhaItem { Grupo = i.Pedido.ZonaId, ProdutoId = i.ProdutoId, Unidade = i.Unidade, Quantidade = i.Quantidade, Total = i.Total })
            : itens.Select(i => new LinhaItem { Grupo = i.Pedido.SessaoCaixa != null ? (int?)i.Pedido.SessaoCaixa.TerminalId : null, ProdutoId = i.ProdutoId, Unidade = i.Unidade, Quantidade = i.Quantidade, Total = i.Total });
        var somas = await linhas.GroupBy(i => new { i.Grupo, i.ProdutoId, i.Unidade })
            .Select(g => new { g.Key.Grupo, g.Key.ProdutoId, g.Key.Unidade, Quantidade = g.Sum(x => x.Quantidade), Total = g.Sum(x => x.Total) }).ToListAsync(ct);
        var produtosVendidos = somas.Select(s => s.ProdutoId).Distinct().ToList();
        var fichas = await db.Produtos.AsNoTracking().Where(p => produtosVendidos.Contains(p.Id)).Select(p => new { p.Id, p.Codigo, p.Nome }).ToDictionaryAsync(p => p.Id, ct);
        var produtos = somas.ToLookup(s => s.Grupo, s => new ProdutoGrupo(fichas[s.ProdutoId].Codigo, fichas[s.ProdutoId].Nome, s.Unidade, s.Quantidade, s.Total));

        TotaisGrupo Totais(IEnumerable<(decimal Total, decimal Impostos, decimal Desconto)> lista)
        {
            var l = lista.ToList();
            var (total, iva) = (l.Sum(v => v.Total), l.Sum(v => v.Impostos));
            return new TotaisGrupo(l.Count, total, total - iva, iva, l.Sum(v => v.Desconto),
                l.Count == 0 ? 0m : decimal.Round(total / l.Count, 2, MidpointRounding.AwayFromZero));
        }
        var grupos = vendas.GroupBy(v => v.Grupo)
            .Select(g => new GrupoVendas(g.Key ?? 0, porZona ? g.First().Zona : g.First().Posto, Totais(g.Select(v => (v.Total, v.Impostos, v.Desconto))),
                ServicoRelatorios.PorGrupo(metodos[g.Key]),
                ServicoRelatorios.PorGrupo(g.Select(v => (porZona ? v.Posto : v.Zona, v.Total))),
                [.. g.GroupBy(v => diaComercial(v.Fechado)).OrderBy(d => d.Key).Select(d => new VendaDia(d.Key, d.Sum(v => v.Total), d.Count()))],
                [.. produtos[g.Key].OrderByDescending(p => p.Total).ThenBy(p => p.Produto)]))
            .ToList();
        // Escolhido sem vendas: aparece a zeros, para se ver que não ficou esquecido.
        grupos.AddRange(escolhidos.Where(e => grupos.All(g => g.Id != e.Key)).Select(e => new GrupoVendas(e.Key, e.Value, Totais([]), [], [], [], [])).ToList());
        grupos = [.. grupos.OrderByDescending(g => g.Totais.Total).ThenBy(g => g.Nome)];
        return new RelatorioVendasGrupo(desde, ate, agrupamento, Totais(vendas.Select(v => (v.Total, v.Impostos, v.Desconto))), grupos, opcoes, escolhidos.Count > 0, todas.Sum(v => v.Total));
    }
}
