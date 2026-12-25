using System.Net;
using LAMGestRestaurant.Agente.Janela;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Relatórios em PDF gerado no servidor: nunca em OXPS, mesmo com a impressora XPS predefinida no Windows.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RelatoriosPdfTests(AplicacaoTeste app)
{
    private sealed record Pronto(string Url, string Titulo, string Impressora);

    [Theory]
    [InlineData(58)]
    [InlineData(80)]
    [InlineData(210)]
    public async Task O_relatorio_abre_em_PDF_e_so_para_quem_o_pediu(int papel)
    {
        var (c, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var documento = await c.Obter<DocumentoImpressao>("/api/relatorios/documento?tipo=Vendas&desde=2018-03-01&ate=2018-03-02");
        var pdf = await (await c.Post("/api/impressao/pdf", new { documento, larguraPapelMm = papel }).Esperar(HttpStatusCode.OK)).Ler<Pronto>();
        Assert.Equal(documento.Titulo, pdf.Titulo);
        var r = await c.GetAsync(pdf.Url).Esperar(HttpStatusCode.OK);
        Assert.Equal("application/pdf", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF"u8.ToArray(), (await r.Content.ReadAsByteArrayAsync())[..4]);

        var outro = await app.ClienteComPermissoesAsync(Permissoes.RelatoriosVendas);
        await outro.GetAsync(pdf.Url).Esperar(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Recusa_papel_desconhecido_documento_vazio_e_quem_nao_entrou()
    {
        var (c, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var documento = new DocumentoImpressao("Teste", [new LinhaImpressao("Linha")]);
        await c.Post("/api/impressao/pdf", new { documento, larguraPapelMm = 100 }).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Post("/api/impressao/pdf", new { documento = documento with { Linhas = [] }, larguraPapelMm = 210 }).Esperar(HttpStatusCode.UnprocessableEntity);
        await app.CreateClient().Post("/api/impressao/pdf", new { documento, larguraPapelMm = 210 }).Esperar(HttpStatusCode.Unauthorized);
    }

    /// <summary>Impressora configurada em «Directo» mas ligada à XPS do Windows: entrega o PDF a quem pediu, em vez de um OXPS.</summary>
    [Fact]
    public async Task Impressora_XPS_do_servidor_entrega_PDF()
    {
        var (c, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var impressora = await (await c.Post("/api/configuracoes/impressoras", new GuardarImpressora(Unico("XPS "), FuncaoImpressora.Bar,
            null, 210, null, null, ModoImpressora.Pdf)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        // Este computador pode não ter a XPS instalada: liga-se directamente na base.
        await using (var db = app.CriarContexto())
            await db.Impressoras.Where(i => i.Id == impressora.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Modo, ModoImpressora.Directo).SetProperty(i => i.NomeWindows, "Microsoft XPS Document Writer"));
        try
        {
            await c.Post("/api/relatorios/documento/imprimir", new { tipo = "Vendas", desde = "2018-04-05", ate = "2018-04-06", impressoraId = impressora.Id, larguraPapelMm = 210 })
                .Esperar(HttpStatusCode.Accepted);
            var pdf = await app.Pdfs.EsperarAsync("Vendas 05/04/2018 a 06/04/2018");
            Assert.Equal("%PDF"u8.ToArray(), (await c.GetByteArrayAsync(pdf.Url))[..4]);
        }
        finally
        {
            await c.Post($"/api/configuracoes/impressoras/{impressora.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Theory]
    [InlineData("Microsoft XPS Document Writer", true)]
    [InlineData("Microsoft XPS Document Writer (redirecionado 2)", true)]
    [InlineData("Microsoft Print to PDF", true)]
    [InlineData("EPSON TM-T20III", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Reconhece_as_impressoras_que_gravam_ficheiros(string? nome, bool ficheiro) => Assert.Equal(ficheiro, ImpressoraVirtual.GravaEmFicheiro(nome));

    [Fact]
    public void No_programa_do_posto_o_PDF_fica_em_Documentos_com_o_titulo()
    {
        var agora = new DateTime(2026, 12, 25, 11, 5, 9);
        Assert.Equal(@"C:\D\LAMGest\Vendas 01-12-2026 a 25-12-2026 2026-12-25 110509.pdf", OpcoesJanela.FicheiroPdf(@"C:\D", "Vendas 01/12/2026 a 25/12/2026", agora));
        Assert.Equal(@"C:\D\LAMGest\Documento 2026-12-25 110509.pdf", OpcoesJanela.FicheiroPdf(@"C:\D", " ", agora));
        Assert.Equal(210 / 25.4, OpcoesJanela.LarguraPagina(210), 6);
    }
}
