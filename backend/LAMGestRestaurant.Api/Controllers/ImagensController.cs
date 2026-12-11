using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.Imagens;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

public record ImportarImagem(
    [Required(ErrorMessage = "Indique o endereço da imagem.")][StringLength(2000)] string Url,
    [StringLength(300)] string? Autor,
    [StringLength(100)] string? Licenca);

/// <summary>Imagens dos produtos: pesquisa na internet, importação, carregamento e leitura.</summary>
[ApiController]
[Route("api/imagens")]
public class ImagensController(ServicoImagens imagens) : ControllerBase
{
    /// <summary>Pesquisa imagens com licença livre (Openverse).</summary>
    [HttpGet("pesquisa")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<IReadOnlyList<ImagemEncontrada>> Pesquisar([FromQuery] string q, CancellationToken ct) => imagens.PesquisarAsync(q ?? "", ct);

    [HttpGet("miniatura")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public async Task<IActionResult> Miniatura([FromQuery] string url, CancellationToken ct)
    {
        var (dados, tipo) = await imagens.MiniaturaAsync(url, ct);
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(dados, tipo);
    }

    [HttpPost("importar")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<ImagemGuardada> Importar(ImportarImagem dados, CancellationToken ct) => imagens.ImportarAsync(dados.Url, dados.Autor, dados.Licenca, ct);

    /// <summary>
    /// Imagens de produtos e o logótipo do estabelecimento (Configurações). Com <c>uso=fundo</c> (foto de fundo do ecrã de entrada,
    /// só com a permissão das configurações) a imagem fica com até 1920 píxeis, para não ficar desfocada no ecrã inteiro.
    /// Com <c>uso=planta</c> (fundo da planta da sala, com a permissão de gerir mesas), também até 1920 píxeis.
    /// </summary>
    [HttpPost("carregar")]
    [ExigeAlgumaPermissao(Permissoes.ProdutosGerir, Permissoes.ConfiguracoesGerir, Permissoes.MesasGerir)]
    [RequestSizeLimit(ServicoImagens.BytesMaximos + 64 * 1024)]
    public async Task<IActionResult> Carregar(IFormFile ficheiro, [FromQuery] string? uso, CancellationToken ct)
    {
        var fundo = string.Equals(uso, "fundo", StringComparison.Ordinal);
        var planta = string.Equals(uso, "planta", StringComparison.Ordinal);
        bool Tem(string permissao) => User.HasClaim(Permissoes.ClaimType, permissao);
        if (fundo ? !Tem(Permissoes.ConfiguracoesGerir)
            : planta ? !Tem(Permissoes.MesasGerir)
            : !Tem(Permissoes.ProdutosGerir) && !Tem(Permissoes.ConfiguracoesGerir))
            return Forbid();
        fundo |= planta;
        await using var conteudo = ficheiro.OpenReadStream();
        return Ok(await imagens.CarregarAsync(conteudo, ficheiro.FileName, ct, fundo ? ServicoImagens.LadoMaximoFundo : ServicoImagens.LadoMaximo));
    }

    /// <summary>Qualquer utilizador com sessão (o POS mostra as imagens). O conteúdo de um id nunca muda.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (await imagens.ObterAsync(id, ct) is not { } imagem)
            return NotFound();
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return File(imagem.Dados, imagem.Tipo);
    }
}
