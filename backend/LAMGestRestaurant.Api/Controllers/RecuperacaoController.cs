using System.Net;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Infrastructure.Identidade;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>
/// «Recuperar administrador» do ecrã de entrada. Só responde a um navegador aberto no próprio servidor: nos outros postos, nos tablets
/// e pelo link externo é recusado, mesmo com o código certo.
/// </summary>
[ApiController]
[Route("api/auth/recuperar")]
public class RecuperacaoController(ServicoRecuperacao servico) : ControllerBase
{
    /// <summary>Se o ecrã de entrada deve mostrar a opção.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Disponivel() => Ok(new { disponivel = NoProprioServidor(HttpContext) });

    [HttpPost("codigo")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public Task<IReadOnlyList<AdministradorRecuperavel>> Codigo(CodigoRecuperacao pedido, CancellationToken ct)
    {
        ExigirServidor();
        return servico.VerificarAsync(pedido.Codigo, ct);
    }

    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public async Task<IActionResult> Recuperar(RecuperarAdministrador pedido, CancellationToken ct)
    {
        ExigirServidor();
        await servico.RecuperarAsync(pedido, ct);
        return NoContent();
    }

    /// <summary>Recuperações dos últimos dias: aviso no sino dos administradores.</summary>
    [HttpGet("recentes")]
    [ExigePermissao(Permissoes.UtilizadoresGerir)]
    public Task<IReadOnlyList<RecuperacaoFeita>> Recentes(CancellationToken ct) => servico.RecentesAsync(ct);

    private void ExigirServidor()
    {
        if (!NoProprioServidor(HttpContext))
            throw new AcessoNegadoException("A recuperação do administrador só se faz no computador do servidor.");
    }

    /// <summary>
    /// A ligação vem desta máquina (localhost, ou o endereço de rede do próprio servidor) e não passou por um intermediário
    /// (túnel do acesso remoto ou outro proxy, que também se ligam a partir daqui).
    /// </summary>
    public static bool NoProprioServidor(HttpContext ctx)
    {
        if (PedidoRemoto.EhRemoto(ctx) || ctx.Request.Headers.ContainsKey("X-Forwarded-For") || ctx.Request.Headers.ContainsKey("Forwarded"))
            return false;
        return ctx.Connection.RemoteIpAddress is { } ip
            && (IPAddress.IsLoopback(ip) || ctx.Connection.LocalIpAddress is { } local && ip.MapToIPv6().Equals(local.MapToIPv6()));
    }
}
