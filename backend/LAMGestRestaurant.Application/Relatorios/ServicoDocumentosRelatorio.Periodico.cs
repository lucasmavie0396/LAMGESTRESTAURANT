using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Application.Relatorios;

public partial class ServicoDocumentosRelatorio
{
    private static readonly string[] DiasSemana = ["Domingo", "Segunda-feira", "Terça-feira", "Quarta-feira", "Quinta-feira", "Sexta-feira", "Sábado"];

    private static string NomeSerie(string serie) => serie switch
    {
        "VD" => "Vendas a dinheiro", "FT" => "Facturas", "NC" => "Notas de crédito", "RC" => "Recibos", "CT" => "Cotações", _ => "Recibos de reserva",
    };

    /// <summary>«VD-2026-000001 a 000038»; com séries ou anos diferentes, os dois números completos.</summary>
    private static string Numeracao(string primeiro, string ultimo)
    {
        if (primeiro == ultimo) return primeiro;
        var corte = primeiro.LastIndexOf('-') + 1;
        return $"{primeiro} a {(ultimo.StartsWith(primeiro[..corte], StringComparison.Ordinal) ? ultimo[corte..] : ultimo)}";
    }

    /// <summary>Relatório Periódico: um quadro por dia (por tipo de documento ou, no detalhado, documento a documento) e a soma dos dias.</summary>
    private async Task<DocumentoImpressao> RelatorioPeriodicoAsync(DateOnly desde, DateOnly ate, bool detalhado, CancellationToken ct)
    {
        var r = await periodico.ObterAsync(desde, ate, detalhado, ct);
        var titulo = detalhado ? "Relatório Periódico — Detalhado" : "Relatório Periódico";
        var l = await CabecalhoAsync(titulo, Periodo(desde, ate));
        // Nota de crédito: a vermelho em A4; nos talões sem a marca de alerta, porque o sinal menos já a distingue.
        static IEnumerable<LinhaImpressao> Linha(bool credito, params string[] celulas) =>
            credito ? [Lin(true, celulas) with { SoA4 = true }, Lin(celulas) with { SoTalao = true }] : [Lin(celulas)];
        static string[] Valores(TotalPeriodico t) => [Num(t.SemIva), Num(t.Iva), Num(t.Total)];
        foreach (var d in r.Dias)
        {
            var nome = $"{DiasSemana[(int)d.Dia.DayOfWeek]}, {d.Dia:dd/MM/yyyy}";
            if (detalhado)
                Grelha(l, nome, $"Facturado {Valor(d.Total.Total)}", ["Hora", "Número", "Cliente", "Sem IVA", "IVA", "Total"],
                    d.Documentos.SelectMany(x => Linha(x.Serie == "NC", Hora(x.DataUtc, false), x.Numero + (x.Soma ? "" : " *"), DescricaoPeriodica(x),
                        x.Soma ? Num(x.SemIva) : "—", x.Soma ? Num(x.Iva) : "—", x.Anulado ? "—" : Num(x.Total))),
                    subtotal: ["Total facturado do dia", "", "", .. Valores(d.Total)], texto: 3, vazio: "Documentos deste dia não listados: escolha um período mais curto.");
            else
                Grelha(l, nome, $"Facturado {Valor(d.Total.Total)}", ["Documento", "Qtd.", "Numeração", "Sem IVA", "IVA", "Total"],
                    d.Linhas.SelectMany(x => Linha(x.Serie == "NC", NomeSerie(x.Serie) + (x.Soma ? "" : " *") + (x.Anulados == 0 ? "" : $" ({x.Anulados} anul.)"),
                        Inteiro(x.Quantidade), Numeracao(x.Primeiro, x.Ultimo), x.Soma ? Num(x.SemIva) : "—", x.Soma ? Num(x.Iva) : "—", Num(x.Total))),
                    subtotal: ["Total facturado do dia", "", "", .. Valores(d.Total)], texto: 3);
        }
        Grelha(l, "Soma de todos os dias", r.Dias.Count == 1 ? "1 dia" : $"{r.Dias.Count} dias", ["Dia", "Doc.", "Sem IVA", "IVA", "Total"],
            r.Dias.Select(d => Lin([$"{d.Dia:dd/MM/yyyy}", Inteiro(d.Total.Documentos), .. Valores(d.Total)])),
            subtotal: [$"Total do período ({r.Total.Documentos} doc.)", "", .. Valores(r.Total)], texto: 2, vazio: "Sem documentos emitidos neste período.");
        l.Add(new("", SoA4: true));
        l.Add(LinhaImpressao.NovoCartao("Total sem IVA", Valor(r.Total.SemIva)));
        l.Add(LinhaImpressao.NovoCartao("Total do IVA", Valor(r.Total.Iva)));
        l.Add(new("TOTAL FACTURADO", Valor(r.Total.Total), Negrito: true, Grande: true));
        if (r.Cortado) l.Add(new($"Só os primeiros {ServicoRelatorioPeriodico.MaximoDocumentos} documentos: escolha um período mais curto. Os totais contam todos.", Alerta: true));
        l.Add(new("* Não somam: o recibo paga uma factura já contada, a cotação é uma proposta e o recibo de reserva é um sinal."));
        l.Add(new($"As notas de crédito descontam no dia em que são emitidas. Valores em {moeda}."));
        Rodape(l);
        return new DocumentoImpressao($"{titulo} {Periodo(desde, ate)}", l, cabecalho);
    }

    private static string DescricaoPeriodica(DocumentoPeriodico d)
    {
        var nota = string.IsNullOrEmpty(d.Referencia) ? null : d.Serie switch
        {
            "NC" => $"corrige {d.Referencia}", "RC" => $"paga {d.Referencia}", "RR" => $"reserva n.º {d.Referencia}", _ => null,
        };
        return d.Cliente + (nota is null ? "" : $" · {nota}") + (d.Anulado ? " · ANULADO" : "");
    }
}
