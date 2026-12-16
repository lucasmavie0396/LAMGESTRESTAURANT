using System.Globalization;
using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Application.Relatorios;

/// <summary>Documentos dos relatórios de análise: engenharia do menu, comparação de períodos e custo teórico × real.</summary>
public partial class ServicoDocumentosRelatorio
{
    public static string NomeClasse(ClasseMenu classe) => classe switch
    {
        ClasseMenu.Estrela => "Estrela",
        ClasseMenu.CavaloBatalha => "Cavalo de batalha",
        ClasseMenu.QuebraCabeca => "Quebra-cabeça",
        ClasseMenu.Cao => "Cão",
        _ => "Sem custo",
    };

    private static string AccaoClasse(ClasseMenu classe) => classe switch
    {
        ClasseMenu.Estrela => "manter e destacar",
        ClasseMenu.CavaloBatalha => "rever o preço ou o custo da ficha",
        ClasseMenu.QuebraCabeca => "promover ou mudar o lugar no menu",
        ClasseMenu.Cao => "reformular ou retirar",
        _ => "preencher a ficha técnica ou o custo",
    };

    private async Task<DocumentoImpressao> EngenhariaMenuAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var r = await analise.EngenhariaMenuAsync(desde, ate, ct);
        var l = await CabecalhoAsync("Engenharia do menu", Periodo(desde, ate));
        l.Add(LinhaImpressao.NovoCartao("Receita sem IVA", Valor(r.Receita)));
        l.Add(LinhaImpressao.NovoCartao("Margem", Valor(r.Margem), alerta: r.Margem < 0));
        l.Add(LinhaImpressao.NovoCartao("Pratos vendidos", Inteiro(r.Produtos.Count)));
        Grelha(l, "Por classe", null, ["Classe", "Pratos", "Receita", "Margem"],
            r.PorClasse.Select(c => Lin(c.Classe is ClasseMenu.Cao or ClasseMenu.SemCusto, $"{NomeClasse(c.Classe)} ({AccaoClasse(c.Classe)})",
                Inteiro(c.Produtos), Valor(c.Receita), Valor(c.Margem))),
            vazio: "Sem vendas no período.");
        foreach (var categoria in r.Produtos.GroupBy(p => p.Categoria))
        {
            var primeiro = categoria.FirstOrDefault(p => p.Classe != ClasseMenu.SemCusto);
            Grelha(l, categoria.Key,
                primeiro is null ? null : $"popular a partir de {Pct(primeiro.MixMinimo, 100)}% · margem média {Valor(primeiro.MargemMediaCategoria)}",
                ["Prato", "Classe", "Qtd.", "Mix %", "Margem/un."],
                categoria.Select(p => Lin(p.Classe is ClasseMenu.Cao or ClasseMenu.SemCusto, p.Produto, NomeClasse(p.Classe),
                    Inteiro(p.Quantidade), Pct(p.MixPercentagem, 100), Valor(p.MargemUnitaria))),
                texto: 2);
        }
        Legenda(l, "cães e pratos sem custo");
        l.Add(new(r.Metodologia));
        Rodape(l);
        return new DocumentoImpressao("Engenharia do menu " + Periodo(desde, ate), l, cabecalho);
    }

    private async Task<DocumentoImpressao> ComparacaoAsync(DateOnly desde, DateOnly ate, BaseComparacao base_, CancellationToken ct)
    {
        var r = await analise.ComparacaoAsync(desde, ate, base_, ct);
        var l = await CabecalhoAsync(base_ == BaseComparacao.AnoAnterior ? "Comparação com o ano anterior" : "Comparação com o período anterior",
            $"{Periodo(desde, ate)} × {Periodo(r.DesdeAnterior, r.AteAnterior)}");
        var vendas = r.Indicadores[0];
        l.Add(LinhaImpressao.NovoCartao("Vendas", Valor(vendas.Actual)));
        l.Add(LinhaImpressao.NovoCartao("Antes", Valor(vendas.Anterior)));
        l.Add(LinhaImpressao.NovoCartao("Variação", Variacao(vendas), alerta: vendas.Variacao < 0));
        string[] colunas = ["Actual", "Anterior", "Variação"];
        Grelha(l, "Indicadores", null, ["Indicador", .. colunas],
            r.Indicadores.Select(i => Lin(i.Variacao < 0 && i.Rotulo is not ("Descontos" or "Custo estimado" or "Anulações (estornos)"), i.Rotulo,
                FormatoIndicador(i.Rotulo, i.Actual), FormatoIndicador(i.Rotulo, i.Anterior), Variacao(i))));
        void Grupo(string titulo, string coluna, IReadOnlyList<LinhaComparacao> linhas) =>
            Grelha(l, titulo, null, [coluna, .. colunas], linhas.Select(i => Lin(i.Variacao < 0, i.Rotulo, Valor(i.Actual), Valor(i.Anterior), Variacao(i))),
                vazio: "Sem vendas nos dois períodos.");
        Grupo("Por categoria", "Categoria", r.PorCategoria);
        Grupo("Por tipo de venda", "Tipo", r.PorTipo);
        Grupo("Por método de pagamento", "Método", r.PorMetodo);
        Grupo("Produtos", "Produto", r.Produtos);
        Legenda(l, "desceu em relação ao período anterior");
        l.Add(new(r.Metodologia));
        Rodape(l);
        return new DocumentoImpressao("Comparação " + Periodo(desde, ate), l, cabecalho);
    }

    private string FormatoIndicador(string rotulo, decimal valor) => rotulo switch
    {
        "Contas pagas" => Inteiro(valor),
        "Margem (%)" => valor.ToString("0.0", CultureInfo.GetCultureInfo("pt-PT")) + "%",
        _ => Valor(valor),
    };

    /// <summary>«+12,5%» ou, sem percentagem (anterior zero ou margem em %), a diferença com sinal.</summary>
    private string Variacao(LinhaComparacao i) =>
        i.VariacaoPercentagem is decimal p ? (p > 0 ? "+" : "") + p.ToString("0.0", CultureInfo.GetCultureInfo("pt-PT")) + "%"
        : i.Rotulo == "Margem (%)" ? (i.Variacao > 0 ? "+" : "") + i.Variacao.ToString("0.0", CultureInfo.GetCultureInfo("pt-PT")) + " p.p."
        : i.Variacao == 0 ? "—" : (i.Variacao > 0 ? "+" : "") + (i.Rotulo == "Contas pagas" ? Inteiro(i.Variacao) : Valor(i.Variacao));

    private async Task<DocumentoImpressao> CustoRealAsync(DateOnly desde, DateOnly ate, int? armazemId, CancellationToken ct)
    {
        var r = await analise.CustoRealAsync(desde, ate, armazemId, ct);
        var l = await CabecalhoAsync("Custo teórico e custo real", Periodo(desde, ate) + (r.Armazem is { } a ? $" · {a}" : ""));
        l.Add(LinhaImpressao.NovoCartao("Custo teórico", Valor(r.CustoTeorico) + (r.CustoTeoricoPercentagem is decimal t ? $" ({Pct(t, 100)}%)" : "")));
        l.Add(LinhaImpressao.NovoCartao("Custo real", Valor(r.CustoReal) + (r.CustoRealPercentagem is decimal c ? $" ({Pct(c, 100)}%)" : "")));
        l.Add(LinhaImpressao.NovoCartao("Desvio", Valor(r.Desvio), alerta: r.Desvio > 0));
        l.Add(new($"Receita sem IVA: {Valor(r.Receita)} · inventários confirmados: {r.InventariosConfirmados} · artigos contados: {r.ArtigosContados}"));
        if (r.InventariosConfirmados == 0)
            l.Add(new("Sem inventário no período: o real só tem as perdas e os ajustes registados.", Negrito: true));
        Grelha(l, "Por artigo", Resumo(r.Artigos.Count, "artigo", null), ["Artigo", "Teórico", "Real", "Desvio", "Desvio %"],
            r.Artigos.Select(x => Lin(x.ValorDesvio > 0, $"{x.Artigo} ({x.Unidade}){(x.Contado ? "" : " *")}",
                Valor(x.ValorTeorico), Valor(x.ValorReal), Valor(x.ValorDesvio), x.DesvioPercentagem is decimal p ? Pct(p, 100) + "%" : "—")),
            subtotal: ["Total", Valor(r.CustoTeorico), Valor(r.CustoReal), Valor(r.Desvio), ""], vazio: "Sem movimentos no período.");
        Legenda(l, "saiu mais do que as fichas técnicas mandam");
        l.Add(new("* artigo não contado em inventário no período."));
        l.Add(new(r.Metodologia));
        Rodape(l);
        return new DocumentoImpressao("Custo teórico e real " + Periodo(desde, ate), l, cabecalho);
    }
}
