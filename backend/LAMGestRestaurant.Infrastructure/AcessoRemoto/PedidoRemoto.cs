using System.Net;
using LAMGestRestaurant.Application.Sistema;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LAMGestRestaurant.Infrastructure.AcessoRemoto;

/// <summary>
/// Pedidos que chegam pelo link externo do restaurante. O túnel (cloudflared) corre neste servidor e entrega-os a partir da própria
/// máquina, com o cabeçalho <c>Cf-Connecting-IP</c> (o endereço real de quem abriu o link), posto pela Cloudflare.
/// É remoto um pedido com esse cabeçalho ou dirigido ao endereço do acesso remoto. Um computador da rede que envie o cabeçalho
/// só fica com as regras do acesso remoto (mais apertadas): não ganha nada com isso.
/// </summary>
public static class PedidoRemoto
{
    public const string CabecalhoIp = "Cf-Connecting-IP";
    /// <summary>Claim da sessão aberta pelo acesso remoto.</summary>
    public const string Claim = "acesso_remoto";
    /// <summary>Claim de quem, de fora, só consulta: a API recusa todas as gravações desta sessão.</summary>
    public const string ClaimSoConsulta = "so_consulta";
    private const string Item = "LAMGest.AcessoRemoto";

    public static bool EhRemoto(HttpContext ctx)
    {
        if (ctx.Items.TryGetValue(Item, out var guardado) && guardado is bool b)
            return b;
        var remoto = ctx.Request.Headers.ContainsKey(CabecalhoIp)
            || ctx.RequestServices.GetService<ConfigAcessoRemoto>()?.Endereco is { } endereco
               && string.Equals(ctx.Request.Host.Host, endereco, StringComparison.OrdinalIgnoreCase);
        ctx.Items[Item] = remoto;
        return remoto;
    }

    /// <summary>
    /// Endereço de quem fez o pedido: no acesso remoto, o indicado pela Cloudflare (só quando o pedido vem do túnel, nesta máquina);
    /// senão, o da ligação.
    /// </summary>
    public static IPAddress? IpReal(HttpContext ctx)
    {
        var ligacao = ctx.Connection.RemoteIpAddress;
        if ((ligacao is null || IPAddress.IsLoopback(ligacao))
            && ctx.Request.Headers.TryGetValue(CabecalhoIp, out var valor) && IPAddress.TryParse(valor.ToString(), out var real))
            return real;
        return ligacao is { IsIPv4MappedToIPv6: true } ? ligacao.MapToIPv4() : ligacao;
    }

    /// <summary>O pedido chegou pelo túnel nesta máquina (não de um computador da rede a fingir).</summary>
    public static bool PeloTunel(HttpContext ctx) =>
        ctx.Request.Headers.ContainsKey(CabecalhoIp) && (ctx.Connection.RemoteIpAddress is not { } ip || IPAddress.IsLoopback(ip));
}
