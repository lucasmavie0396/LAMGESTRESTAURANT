using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Application.Relatorios;

public partial class ServicoDocumentosRelatorio
{
    /// <summary>Vendas por posto ou por zona: comparação, vendas de cada dia e, por cada um, os pagamentos, o cruzamento e os 10 produtos mais vendidos.</summary>
    private async Task<DocumentoImpressao> VendasGrupoAsync(DateOnly desde, DateOnly ate, AgrupamentoVendas agrupamento, IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        var r = await vendasGrupo.ObterAsync(desde, ate, agrupamento, ids, ct);
        var (um, outro, titulo) = agrupamento == AgrupamentoVendas.Zona ? ("Zona", "Posto", "Vendas por zona") : ("Posto", "Zona", "Vendas por posto");
        var l = await CabecalhoAsync(titulo, Periodo(desde, ate));
        // Só alguns: a folha diz quais, para não se confundir com a de todos.
        var zona = agrupamento == AgrupamentoVendas.Zona;
        var totalDe = !r.Filtrado ? "Total" : zona ? "Total das escolhidas" : "Total dos escolhidos";
        if (r.Filtrado)
            l.Add(new($"{(zona ? "Zonas" : "Postos")}: {string.Join(", ", r.Opcoes.Where(o => o.Escolhido).Select(o => o.Nome))}", Negrito: true));
        l.Add(LinhaImpressao.NovoCartao("Total de vendas", Valor(r.Totais.Total)));
        l.Add(LinhaImpressao.NovoCartao("Vendas", Inteiro(r.Totais.Vendas)));
        l.Add(LinhaImpressao.NovoCartao("Média por venda", Valor(r.Totais.Media)));
        l.Add(LinhaImpressao.NovoCartao("IVA incluído", Valor(r.Totais.Iva)));
        var total = r.Totais.Total;
        var inicio = l.Count;
        Grelha(l, titulo, null, [um, "Vendas", "Desc.", "IVA", "Total", "%"],
            r.Grupos.Select(g => Lin(g.Nome, Inteiro(g.Totais.Vendas), Num(g.Totais.Descontos), Num(g.Totais.Iva), Num(g.Totais.Total), Pct(g.Totais.Total, total))),
            subtotal: [totalDe, Inteiro(r.Totais.Vendas), Num(r.Totais.Descontos), Num(r.Totais.Iva), Num(total), "100,0"], vazio: "Sem vendas no período.");
        for (var i = inicio; i < l.Count; i++) l[i] = l[i] with { SoA4 = true };
        // Talões: sem o IVA e os descontos, que não cabem em 58 mm (saem no detalhe de cada um).
        inicio = l.Count;
        Grelha(l, titulo, null, [um, "Vendas", "Total", "%"],
            r.Grupos.Select(g => Lin(g.Nome, Inteiro(g.Totais.Vendas), Num(g.Totais.Total), Pct(g.Totais.Total, total))),
            subtotal: [totalDe, Inteiro(r.Totais.Vendas), Num(total), "100,0"], vazio: "Sem vendas no período.");
        for (var i = inicio; i < l.Count; i++) l[i] = l[i] with { SoTalao = true };
        if (desde != ate && r.Totais.Vendas > 0)
            Grelha(l, "Por dia", null, ["Dia", um, "Vendas", "Total"],
                r.Grupos.SelectMany(g => g.Dias.Select(d => (d, g.Nome))).OrderBy(x => x.d.Dia)
                    .Select(x => Lin($"{x.d.Dia:dd/MM/yyyy}", x.Nome, Inteiro(x.d.Pedidos), Num(x.d.Total))),
                subtotal: [totalDe, "", Inteiro(r.Totais.Vendas), Num(total)], texto: 2);
        foreach (var g in r.Grupos.Where(g => g.Totais.Vendas > 0))
        {
            Grelha(l, g.Nome, $"{g.Totais.Vendas} {(g.Totais.Vendas == 1 ? "venda" : "vendas")} · {Valor(g.Totais.Total)}", ["Pagamento", "Pag.", "Valor"],
                g.Metodos.Select(m => Lin(m.Rotulo, Inteiro(m.Quantidade), Num(m.Valor))));
            l.Add(new("IVA incluído", Valor(g.Totais.Iva), SoTalao: true));
            if (g.Totais.Descontos > 0) l.Add(new("Descontos", Valor(g.Totais.Descontos), SoTalao: true));
            l.Add(LinhaImpressao.Tabela([outro, "Vendas", "Valor"], cabecalho: true));
            l.AddRange(g.Cruzado.Select(m => Lin(m.Rotulo, Inteiro(m.Quantidade), Num(m.Valor))));
            l.Add(LinhaImpressao.Tabela([g.Produtos.Count > 10 ? "Produto (os 10 primeiros)" : "Produto", "Quant.", "Valor"], cabecalho: true));
            l.AddRange(g.Produtos.Take(10).Select(p => Lin(p.Produto, ComposicaoImpressao.Quantidade(p.Quantidade) + (p.Unidade == "un" ? "" : " " + p.Unidade), Num(p.Total))));
        }
        l.Add(new(r.Filtrado ? totalDe.ToUpperInvariant() : "TOTAL DE VENDAS", Valor(total), Negrito: true, Grande: true));
        if (r.Filtrado)
            l.Add(new($"{Pct(total, r.TotalGeral)}% das vendas do restaurante no período ({Valor(r.TotalGeral)})."));
        l.Add(new((agrupamento == AgrupamentoVendas.Zona ? "Zona da mesa («Sem mesa»: balcão, take away e delivery)." : "Posto do caixa onde a conta foi paga.")
            + $" Produtos antes do desconto dado à conta. Valores em {moeda}."));
        Rodape(l);
        return new DocumentoImpressao($"{titulo} {Periodo(desde, ate)}", l, cabecalho);
    }
}
