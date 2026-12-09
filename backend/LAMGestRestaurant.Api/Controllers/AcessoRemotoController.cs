using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Configurações → Acesso remoto: link externo do restaurante (túnel Cloudflare).</summary>
[ApiController]
[Route("api/configuracoes/acesso-remoto")]
[ExigePermissao(Permissoes.ConfiguracoesGerir)]
public class AcessoRemotoController(ServicoAcessoRemoto servico) : ControllerBase
{
    [HttpGet]
    public Task<AcessoRemotoDto> Obter(CancellationToken ct) => servico.ObterAsync(ct);

    [HttpPut]
    public Task<AcessoRemotoDto> Guardar(GuardarAcessoRemoto dados, CancellationToken ct) => servico.GuardarAsync(dados, ct);

    /// <summary>Corta já o acesso remoto (pode ser feito também de fora, pelo próprio link).</summary>
    [HttpPost("desligar")]
    public async Task<IActionResult> Desligar(CancellationToken ct)
    {
        await servico.DesligarAsync(ct);
        return NoContent();
    }
}
