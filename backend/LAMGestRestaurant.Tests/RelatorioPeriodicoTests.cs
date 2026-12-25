using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Facturacao;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Facturacao;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Relatório Periódico: documentos emitidos dia a dia, IVA de cada dia e soma do período.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RelatorioPeriodicoTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    /// <summary>Dias antigos, sem documentos dos outros testes (a base é partilhada).</summary>
    private static readonly DateOnly Dia1 = new(2019, 3, 11), Dia2 = Dia1.AddDays(1), Dia3 = Dia1.AddDays(2);

    private static DateTime Utc(DateOnly dia, int hora, int minuto = 0) => TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(new TimeOnly(hora, minuto)), Maputo);

    private static string Texto(DocumentoImpressao d) => TextoDocumento.De(d).Replace(" | ", " ");

    [Fact]
    public async Task Cada_dia_soma_vendas_e_facturas_menos_notas_de_credito_e_os_recibos_so_aparecem()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Maputo));
        var cliente = await (await c.Gerente.Post("/api/clientes", new GuardarCliente(TipoCliente.Empresa, Unico("Periodico "), null, null, null,
            "400777999", null, null, null)).Esperar(HttpStatusCode.OK)).Ler<ClienteDto>();
        async Task<DocumentoDto> Emitir(string tipo, object dados) =>
            await (await c.Gerente.PostComChave($"/api/documentos/{tipo}", CenarioVenda.Chave(), dados).Esperar(HttpStatusCode.Created)).Ler<DocumentoDto>();
        NovoDocumento Venda(decimal quantidade, DateOnly? vencimento) => new(cliente.Id, null, null, null, vencimento, null,
            [new NovaLinhaDocumento(c.Prato.Id, "Prato do dia", quantidade, 580m, null, null)]);
        NovoRecibo Recibo(int factura, decimal valor) => new(cliente.Id, c.Metodos["DINHEIRO"], null, c.Sessao.Id, null, [new LiquidacaoNova(factura, valor)]);

        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2));
        await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        var ft1 = await Emitir("facturas", Venda(2, hoje.AddDays(30)));
        var ft2 = await Emitir("facturas", Venda(3, hoje.AddDays(30)));
        var rc = await Emitir("recibos", Recibo(ft1.Id, 300m));
        var anulado = await Emitir("recibos", Recibo(ft1.Id, 200m));
        await c.Gerente.Post($"/api/documentos/{anulado.Id}/anular", new ComMotivo("Engano", anulado.RowVersion)).Esperar(HttpStatusCode.OK);
        var nc = await Emitir("notas-credito", new NovaNotaCredito(ft2.Id, "Um prato a mais", [new LinhaCredito(ft2.Linhas[0].Id, 1)]));
        var ct = await Emitir("cotacoes", Venda(10, null));
        var reserva = await (await c.Gerente.PostComChave("/api/reservas", CenarioVenda.Chave(), new GuardarReserva(null, "Ana Mondlane", "840000000", DateTime.UtcNow.Date.AddDays(3000), 120, 4,
            c.Mesa2.Id, null, null, AmbitoReserva.Mesa, null, null, null, new ReceberSinal(250m, c.Metodos["DINHEIRO"]))).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();

        // Datas dos documentos: a VD às 23:30 do dia 1, a FT1 à 00:30 do dia 2 e a nota de crédito no dia 3 (a factura que corrige é do dia 2).
        string vdNumero, rrNumero;
        decimal vdIva;
        await using (var db = app.CriarContexto())
        {
            var vd = await db.Documentos.SingleAsync(d => d.PedidoId == pedido.Id);
            (vdNumero, vdIva) = (vd.Numero, vd.Iva);
            var datas = new Dictionary<int, DateTime>
            {
                [vd.Id] = Utc(Dia1, 23, 30), [ft1.Id] = Utc(Dia2, 0, 30), [ft2.Id] = Utc(Dia2, 12), [ct.Id] = Utc(Dia1, 9),
                [rc.Id] = Utc(Dia2, 13), [anulado.Id] = Utc(Dia2, 14), [nc.Id] = Utc(Dia3, 10),
            };
            foreach (var d in await db.Documentos.Where(d => datas.Keys.Contains(d.Id)).ToListAsync()) d.EmitidoEmUtc = datas[d.Id];
            await db.SaveChangesAsync();
            rrNumero = (await db.MovimentosSinal.SingleAsync(m => m.ReservaId == reserva.Id)).Numero!;
            var recebido = Utc(Dia3, 11);
            await db.MovimentosSinal.Where(m => m.ReservaId == reserva.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.DataUtc, recebido));
        }

        var url = $"desde={Dia1:yyyy-MM-dd}&ate={Dia3:yyyy-MM-dd}";
        // O dia comercial configurado não muda este relatório: vale a data do documento.
        async Task DiaComercial(string hora) => await c.Gerente.Put("/api/configuracoes",
            new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.FimDiaComercial] = hora })).Esperar(HttpStatusCode.OK);
        RelatorioPeriodico r;
        await DiaComercial("6");
        try { r = await c.Gerente.Obter<RelatorioPeriodico>($"/api/relatorios/periodico?{url}"); }
        finally { await DiaComercial("0"); }

        Assert.Equal([Dia1, Dia2, Dia3], r.Dias.Select(d => d.Dia));
        Assert.Equal([["VD", "CT"], ["FT", "RC"], ["NC", "RR"]], r.Dias.Select(d => d.Linhas.Select(l => l.Serie).ToArray()));
        Assert.All(r.Dias, d => Assert.Empty(d.Documentos));
        Assert.Equal(new TotalPeriodico(1, pedido.Total - vdIva, vdIva, pedido.Total), r.Dias[0].Total);
        Assert.Equal(new TotalPeriodico(2, ft1.BaseTributavel + ft2.BaseTributavel, ft1.Iva + ft2.Iva, 2900m), r.Dias[1].Total);
        Assert.Equal(new TotalPeriodico(1, -nc.BaseTributavel, -nc.Iva, -580m), r.Dias[2].Total);
        Assert.Equal(new LinhaPeriodica("RC", false, 1, 1, rc.Numero, anulado.Numero, 0m, 0m, 300m), r.Dias[1].Linhas[1]); // o anulado só conta à parte
        Assert.Equal((250m, rrNumero), (r.Dias[2].Linhas[1].Total, r.Dias[2].Linhas[1].Primeiro));
        Assert.Equal((4, pedido.Total + 2900m - 580m), (r.Total.Documentos, r.Total.Total));
        Assert.Equal((r.Dias.Sum(d => d.Total.Iva), r.Dias.Sum(d => d.Total.SemIva)), (r.Total.Iva, r.Total.SemIva));
        Assert.Equal(r.Total.Total, r.Total.SemIva + r.Total.Iva);
        Assert.True(r.Total.Iva > 0);

        // Detalhado: documento a documento, com os mesmos totais.
        var det = await c.Gerente.Obter<RelatorioPeriodico>($"/api/relatorios/periodico?{url}&detalhado=true");
        Assert.Equal(r.Total, det.Total);
        Assert.Equal([ft1.Numero, ft2.Numero, rc.Numero, anulado.Numero], det.Dias[1].Documentos.Select(d => d.Numero));
        Assert.Equal((ft1.Numero, true), (det.Dias[1].Documentos[3].Referencia, det.Dias[1].Documentos[3].Anulado));
        Assert.Equal((ft2.Numero, -580m), (det.Dias[2].Documentos[0].Referencia, det.Dias[2].Documentos[0].Total));

        // Folhas impressas: título pedido, os dias, a soma e o que não conta.
        var folha = await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=RelatorioPeriodico&{url}");
        var texto = Texto(folha);
        Assert.Contains("RELATÓRIO PERIÓDICO", texto);
        Assert.Contains("Segunda-feira, 11/03/2019", texto);
        Assert.Contains("Recibos * (1 anul.)", texto);
        Assert.Contains("Total do período (4 doc.)", texto);
        Assert.Contains($"{rc.Numero} a {anulado.Numero[^6..]}", texto);
        var folhaDetalhada = await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=RelatorioPeriodicoDetalhado&{url}");
        texto = Texto(folhaDetalhada);
        Assert.Contains("RELATÓRIO PERIÓDICO — DETALHADO", texto);
        Assert.Contains($"corrige {ft2.Numero}", texto);
        Assert.Contains("ANULADO", texto);
        Assert.Contains(vdNumero, texto);
        // PERIODICO_COPIA=pasta: guarda as folhas em PDF para as ver.
        if (Environment.GetEnvironmentVariable("PERIODICO_COPIA") is { Length: > 0 } pasta)
            foreach (var largura in new[] { 210, 80, 58 })
            {
                await File.WriteAllBytesAsync(Path.Combine(pasta, $"periodico-{largura}.pdf"), new Infrastructure.Impressao.GeradorPdf().Gerar(largura, folha));
                await File.WriteAllBytesAsync(Path.Combine(pasta, $"periodico-detalhado-{largura}.pdf"), new Infrastructure.Impressao.GeradorPdf().Gerar(largura, folhaDetalhada));
            }

        // Período sem documentos; e só com permissão de relatórios de vendas.
        var vazio = await c.Gerente.Obter<RelatorioPeriodico>("/api/relatorios/periodico?desde=2018-01-01&ate=2018-01-31");
        Assert.Empty(vazio.Dias);
        Assert.Equal(new TotalPeriodico(0, 0m, 0m, 0m), vazio.Total);
        var pos = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        await pos.GetAsync($"/api/relatorios/periodico?{url}").Esperar(HttpStatusCode.Forbidden);
        await pos.GetAsync($"/api/relatorios/documento?tipo=RelatorioPeriodico&{url}").Esperar(HttpStatusCode.Forbidden);
    }
}
