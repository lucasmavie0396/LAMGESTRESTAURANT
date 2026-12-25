using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Facturacao;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

public record TotalPeriodico(int Documentos, decimal SemIva, decimal Iva, decimal Total);
/// <summary>
/// Documentos de uma série (VD, FT, NC, RC, CT ou RR) num dia. <see cref="Soma"/>: conta na facturação (as notas de crédito vêm negativas).
/// Os anulados entram só em <see cref="Anulados"/> e na numeração, nunca nos valores.
/// </summary>
public record LinhaPeriodica(string Serie, bool Soma, int Quantidade, int Anulados, string Primeiro, string Ultimo, decimal SemIva, decimal Iva, decimal Total);
/// <summary><see cref="Referencia"/>: documento corrigido (NC), facturas pagas (RC) ou n.º da reserva (RR).</summary>
public record DocumentoPeriodico(DateTime DataUtc, string Serie, string Numero, string Cliente, string? Referencia, bool Soma, bool Anulado, decimal SemIva, decimal Iva, decimal Total);
/// <summary><see cref="Total"/>: só o que conta na facturação. <see cref="Documentos"/>: vazio no resumido.</summary>
public record DiaPeriodico(DateOnly Dia, TotalPeriodico Total, IReadOnlyList<LinhaPeriodica> Linhas, IReadOnlyList<DocumentoPeriodico> Documentos);
public record RelatorioPeriodico(DateOnly Desde, DateOnly Ate, bool Detalhado, TotalPeriodico Total, IReadOnlyList<DiaPeriodico> Dias, bool Cortado);

/// <summary>
/// Relatório Periódico: os documentos emitidos, dia a dia, com o IVA e a soma do período. Facturação = VD + FT − NC, cada um no dia em que
/// foi emitido; recibos, cotações e recibos de reserva aparecem com o valor mas não somam (o recibo paga uma factura já contada).
/// O dia é o da data do documento (meia-noite a meia-noite), não o dia comercial dos outros relatórios.
/// </summary>
public class ServicoRelatorioPeriodico(IAppDbContext db, ConfiguracoesSistema config)
{
    /// <summary>Máximo de documentos listados no detalhado; os totais contam sempre todos.</summary>
    public const int MaximoDocumentos = 5000;

    private static readonly string[] Ordem = ["VD", "FT", "NC", "RC", "CT", ServicoSinais.SerieRecibo];

    public async Task<RelatorioPeriodico> ObterAsync(DateOnly desde, DateOnly ate, bool detalhado, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var fuso = await config.FusoAsync();
        DateTime Utc(DateOnly d) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), fuso);
        DateOnly Dia(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, fuso));
        var (inicio, fim) = (Utc(desde), Utc(ate.AddDays(1)));

        var documentos = db.Documentos.AsNoTracking().Where(d => d.EmitidoEmUtc >= inicio && d.EmitidoEmUtc < fim);
        var emitidos = (await documentos
                .Select(d => new
                {
                    d.Id, d.Tipo, d.Numero, d.EmitidoEmUtc, d.ClienteNome, d.Estado, d.BaseTributavel, d.Iva, d.Total,
                    Origem = d.Tipo == TipoDocumento.NotaCredito && d.DocumentoOrigem != null ? d.DocumentoOrigem.Numero : null,
                }).ToListAsync(ct))
            .Select(d =>
            {
                var sinal = d.Tipo switch { TipoDocumento.VendaDinheiro or TipoDocumento.Factura => 1, TipoDocumento.NotaCredito => -1, _ => 0 };
                var valor = sinal == 0 ? d.Total : sinal * d.Total;
                return (d.Id, Doc: new DocumentoPeriodico(d.EmitidoEmUtc, Documento.Prefixo(d.Tipo), d.Numero, d.ClienteNome, d.Origem, sinal != 0,
                    d.Estado == EstadoDocumento.Anulado, sinal * d.BaseTributavel, sinal * d.Iva, valor));
            }).ToList();
        var sinais = await db.MovimentosSinal.AsNoTracking()
            .Where(m => m.Tipo == TipoMovimentoSinal.Recebido && m.Numero != null && m.DataUtc >= inicio && m.DataUtc < fim)
            .Select(m => new { m.DataUtc, m.Numero, Cliente = m.Reserva!.NomeCliente, m.ReservaId, m.Valor }).ToListAsync(ct);
        var todos = emitidos
            .Concat(sinais.Select(m => (Id: 0, Doc: new DocumentoPeriodico(m.DataUtc, ServicoSinais.SerieRecibo, m.Numero!, m.Cliente, m.ReservaId.ToString(), false, false, 0m, 0m, m.Valor))))
            .OrderBy(x => x.Doc.DataUtc).ThenBy(x => x.Doc.Numero, StringComparer.Ordinal).ToList();

        // Só o detalhado mostra documento a documento: as facturas pagas por cada recibo lêem-se só nesse caso.
        var listados = new Dictionary<DateOnly, List<DocumentoPeriodico>>();
        if (detalhado)
        {
            var pagas = (await db.LiquidacoesFactura.AsNoTracking().Where(l => l.Recibo.EmitidoEmUtc >= inicio && l.Recibo.EmitidoEmUtc < fim)
                    .Select(l => new { l.ReciboId, l.Factura.Numero }).ToListAsync(ct))
                .ToLookup(l => l.ReciboId, l => l.Numero);
            listados = todos.Take(MaximoDocumentos)
                .Select(x => x.Doc.Serie == "RC" ? x.Doc with { Referencia = string.Join(", ", pagas[x.Id].Order(StringComparer.Ordinal)) } : x.Doc)
                .GroupBy(d => Dia(d.DataUtc)).ToDictionary(g => g.Key, g => g.ToList());
        }

        var dias = todos.Select(x => x.Doc).GroupBy(d => Dia(d.DataUtc)).OrderBy(g => g.Key)
            .Select(g => new DiaPeriodico(g.Key, Somar(g), [.. g.GroupBy(d => d.Serie).OrderBy(s => Array.IndexOf(Ordem, s.Key)).Select(Linha)], listados.GetValueOrDefault(g.Key) ?? []))
            .ToList();
        return new RelatorioPeriodico(desde, ate, detalhado, Somar(todos.Select(x => x.Doc)), dias, detalhado && todos.Count > MaximoDocumentos);
    }

    private static TotalPeriodico Somar(IEnumerable<DocumentoPeriodico> documentos)
    {
        var contam = documentos.Where(d => d.Soma && !d.Anulado).ToList();
        return new TotalPeriodico(contam.Count, contam.Sum(d => d.SemIva), contam.Sum(d => d.Iva), contam.Sum(d => d.Total));
    }

    private static LinhaPeriodica Linha(IGrouping<string, DocumentoPeriodico> serie)
    {
        var validos = serie.Where(d => !d.Anulado).ToList();
        var numeros = serie.Select(d => d.Numero).Order(StringComparer.Ordinal).ToList();
        return new LinhaPeriodica(serie.Key, serie.First().Soma, validos.Count, numeros.Count - validos.Count, numeros[0], numeros[^1],
            validos.Sum(d => d.SemIva), validos.Sum(d => d.Iva), validos.Sum(d => d.Total));
    }
}
