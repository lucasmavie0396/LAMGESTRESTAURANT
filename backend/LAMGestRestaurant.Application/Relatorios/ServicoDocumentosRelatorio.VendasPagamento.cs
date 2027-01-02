using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Application.Relatorios;

public partial class ServicoDocumentosRelatorio
{
    /// <summary>Vendas por tipo de pagamento: comparação, por dia e por posto; no detalhado, também os pagamentos um a um.</summary>
    private async Task<DocumentoImpressao> VendasPagamentoAsync(DateOnly desde, DateOnly ate, bool detalhado, IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        // Sem a lista pede-se só uma linha: os totais são sempre de todos os pagamentos.
        var r = await vendasPagamento.ObterAsync(desde, ate, ids, tamanho: 1, todas: detalhado, ct: ct);
        const string titulo = "Vendas por tipo de pagamento";
        var l = await CabecalhoAsync(titulo, Periodo(desde, ate));
        var totalDe = r.Filtrado ? "Total dos escolhidos" : "Total";
        if (r.Filtrado)
            l.Add(new($"Tipos: {string.Join(", ", r.Opcoes.Where(o => o.Escolhido).Select(o => o.Nome))}", Negrito: true));
        l.Add(LinhaImpressao.NovoCartao("Total pago", Valor(r.Total)));
        l.Add(LinhaImpressao.NovoCartao("Pagamentos", Inteiro(r.Pagamentos)));
        l.Add(LinhaImpressao.NovoCartao("Média", Valor(r.Media)));
        if (r.SemEntrada > 0) l.Add(LinhaImpressao.NovoCartao("Sem entrada (*)", Valor(r.SemEntrada)));
        Grelha(l, titulo, null, ["Tipo", "Pag.", "Total", "%"],
            r.Tipos.Select(t => Lin(t.Nome + (t.SemEntrada ? " (*)" : ""), Inteiro(t.Pagamentos), Num(t.Total), Pct(t.Total, r.Total))),
            subtotal: [totalDe, Inteiro(r.Pagamentos), Num(r.Total), r.Total == 0 ? "—" : "100,0"], vazio: "Sem vendas no período.");
        if (desde != ate && r.Pagamentos > 0)
            Grelha(l, "Por dia", null, ["Dia", "Tipo", "Pag.", "Total"],
                r.Tipos.SelectMany(t => t.Dias.Select(d => (d, t.Nome))).OrderBy(x => x.d.Dia)
                    .Select(x => Lin($"{x.d.Dia:dd/MM/yyyy}", x.Nome, Inteiro(x.d.Pedidos), Num(x.d.Total))),
                subtotal: [totalDe, "", Inteiro(r.Pagamentos), Num(r.Total)], texto: 2);
        if (r.Pagamentos > 0)
            Grelha(l, "Por posto", null, ["Posto", "Tipo", "Pag.", "Total"],
                r.Tipos.SelectMany(t => t.Postos.Select(p => (p, t.Nome))).OrderBy(x => x.p.Rotulo)
                    .Select(x => Lin(x.p.Rotulo, x.Nome, Inteiro(x.p.Quantidade), Num(x.p.Valor))),
                subtotal: [totalDe, "", Inteiro(r.Pagamentos), Num(r.Total)], texto: 2);
        if (detalhado)
            foreach (var g in r.Lista.Itens.GroupBy(p => p.Tipo).OrderByDescending(g => g.Sum(p => p.Valor)).ThenBy(g => g.Key))
                Grelha(l, g.Key, Resumo(g.Count(), "pagamento", g.Sum(p => p.Valor)), ["Data", "Pedido", "Ref.", "Valor"],
                    g.OrderBy(p => p.DataUtc).ThenBy(p => p.Id).Select(p => Lin(Hora(p.DataUtc, true), p.Pedido, p.Referencia ?? "—", Num(p.Valor))),
                    subtotal: ["Total", "", "", Num(g.Sum(p => p.Valor))], texto: 3);
        l.Add(new(r.Filtrado ? totalDe.ToUpperInvariant() : "TOTAL PAGO", Valor(r.Total), Negrito: true, Grande: true));
        if (r.Filtrado)
            l.Add(new($"{Pct(r.Total, r.TotalGeral)}% de tudo o que foi pago no período ({Valor(r.TotalGeral)})."));
        if (r.SemEntrada > 0)
            l.Add(new("(*) Contas pagas sem entrar dinheiro novo: factura a crédito, sinal de reserva ou Cartão Evento."));
        l.Add(new($"Contas pagas, no dia em que fecharam. Gorjetas, anulados e estornos não contam. Valores em {moeda}."));
        Rodape(l);
        return new DocumentoImpressao($"{titulo} {Periodo(desde, ate)}", l, cabecalho);
    }
}
