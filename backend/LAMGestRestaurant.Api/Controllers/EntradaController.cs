using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Infrastructure.Imagens;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Aparência do ecrã de entrada: endereço da foto de fundo, ou null para o fundo azul de sempre.</summary>
public record AparenciaEntrada(string? Fundo);

/// <summary>
/// Ecrã de entrada, antes de haver sessão: só a foto de fundo escolhida em Configurações é servida assim.
/// As outras imagens (produtos, logótipo) continuam a pedir sessão em /api/imagens.
/// </summary>
[ApiController]
[Route("api/entrada")]
[AllowAnonymous]
public class EntradaController(ServicoConfiguracoes configuracoes, ServicoImagens imagens) : ControllerBase
{
    [HttpGet("aparencia")]
    public async Task<AparenciaEntrada> Aparencia(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-cache";
        return new AparenciaEntrada(await configuracoes.FundoEntradaAsync(ct) is Guid id ? $"/api/entrada/fundo/{id:N}" : null);
    }

    /// <summary>O id faz parte do endereço: trocar a foto muda o endereço, por isso pode ficar em cache.</summary>
    [HttpGet("fundo/{id:guid}")]
    public async Task<IActionResult> Fundo(Guid id, CancellationToken ct)
    {
        if (await configuracoes.FundoEntradaAsync(ct) != id || await imagens.ObterAsync(id, ct) is not { } imagem)
            return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(imagem.Dados, imagem.Tipo);
    }
}
