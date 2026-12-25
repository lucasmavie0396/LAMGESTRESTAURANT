using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Application.Impressao;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Documento a converter em PDF, no papel escolhido (58, 80 ou 210 mm).</summary>
public record GerarPdf(DocumentoImpressao Documento, int LarguraPapelMm);
public record PdfGerado(string Url, string Titulo, string Impressora);

/// <summary>PDF das impressoras em modo PDF e dos relatórios. Só quem pediu a impressão o pode abrir (dentro da aplicação, num visualizador).</summary>
[ApiController]
[Route("api/impressao")]
[Authorize]
public class ImpressaoController(DocumentosPdf documentos, IUtilizadorActual actual) : ControllerBase
{
    /// <summary>
    /// Converte em PDF um documento já composto (relatório, factura ou lista) para o abrir na aplicação, sem depender das impressoras do
    /// Windows (com a XPS predefinida, a janela de impressão gravava em OXPS). Só apresenta: não grava nada e só quem o pediu o abre.
    /// </summary>
    [HttpPost("pdf")]
    public async Task<PdfGerado> Gerar(GerarPdf dados, [FromServices] IGeradorPdf gerador, [FromServices] ServicoImpressao impressao,
        [FromServices] ConfiguracoesSistema config, CancellationToken ct)
    {
        if (dados.LarguraPapelMm is not (Impressora.Largura58 or Impressora.Largura80 or Impressora.LarguraA4))
            throw new RegraNegocioException("Papel inválido: escolha 58 mm, 80 mm ou A4.");
        if (dados.Documento is not { Linhas.Count: > 0, Etiquetas: null } documento)
            throw new RegraNegocioException("O documento está vazio.");
        var logotipo = dados.LarguraPapelMm == Impressora.Largura80 && !await config.BoolAsync(ChavesConfiguracao.Logotipo80mm, padrao: true)
            ? null : await impressao.LogotipoAsync(ct);
        var pdf = documentos.Guardar(documento.Titulo, "", actual.Id, gerador.Gerar(dados.LarguraPapelMm, documento, logotipo));
        return new PdfGerado($"/api/impressao/pdf/{pdf.Id:N}", pdf.Titulo, "");
    }

    [HttpGet("pdf/{id:guid}")]
    public IActionResult Pdf(Guid id)
    {
        if (documentos.Obter(id, actual.Id) is not { } pdf)
            return NotFound();
        // Excepção ao DENY global: o visualizador da aplicação mostra o PDF numa moldura da mesma origem.
        Response.Headers.XFrameOptions = "SAMEORIGIN";
        Response.Headers.CacheControl = "no-store";
        var nome = string.Concat(pdf.Titulo.Split(Path.GetInvalidFileNameChars())).Replace('"', '\'');
        Response.Headers.ContentDisposition = $"inline; filename=\"{Uri.EscapeDataString(nome)}.pdf\"";
        return File(pdf.Dados, "application/pdf");
    }
}
