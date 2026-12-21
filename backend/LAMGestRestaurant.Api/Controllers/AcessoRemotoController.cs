using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Infrastructure.Identidade;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Configurações → Acesso remoto: link externo do restaurante (túnel Cloudflare).</summary>
[ApiController]
[Route("api/configuracoes/acesso-remoto")]
[ExigePermissao(Permissoes.ConfiguracoesGerir)]
public class AcessoRemotoController(ServicoAcessoRemoto servico, ServicoEntradaRemota entrada) : ControllerBase
{
    [HttpGet]
    public Task<AcessoRemotoDto> Obter(CancellationToken ct) => servico.ObterAsync(ct);

    [HttpPut]
    public async Task<ActionResult<AcessoRemotoDto>> Guardar(GuardarAcessoRemoto dados, CancellationToken ct) =>
        dados.ExigirCodigo == false && PedidoRemoto.EhRemoto(HttpContext)
            ? Problem(statusCode: StatusCodes.Status403Forbidden, title: "Só no restaurante", detail: "Só dentro do restaurante se pode dispensar o código do telemóvel.")
            : await servico.GuardarAsync(dados, ct);

    /// <summary>Aparelhos por onde se entrou de fora; <paramref name="novos"/>: só os que ainda ninguém reconheceu (avisos do sino).</summary>
    [HttpGet("aparelhos")]
    public Task<IReadOnlyList<AparelhoRemotoDto>> Aparelhos(CancellationToken ct, bool novos = false) => entrada.ListarAparelhosAsync(novos, ct);

    [HttpPost("aparelhos/{id:int}/reconhecer")]
    public async Task<IActionResult> Reconhecer(int id, CancellationToken ct)
    {
        await entrada.ReconhecerAsync(id, ct);
        return NoContent();
    }

    /// <summary>Não reconhecido: termina as sessões do utilizador e esquece o aparelho.</summary>
    [HttpPost("aparelhos/{id:int}/expulsar")]
    public async Task<IActionResult> Expulsar(int id, CancellationToken ct)
    {
        await entrada.ExpulsarAsync(id, ct);
        return NoContent();
    }

    /// <summary>Corta já o acesso remoto (pode ser feito também de fora, pelo próprio link).</summary>
    [HttpPost("desligar")]
    public async Task<IActionResult> Desligar(CancellationToken ct)
    {
        await servico.DesligarAsync(ct);
        return NoContent();
    }
}
