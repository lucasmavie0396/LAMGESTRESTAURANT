using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;

namespace LAMGestRestaurant.Api.Seguranca;

/// <summary>
/// Regras dos pedidos que chegam pelo link externo do restaurante (túnel Cloudflare):
/// <list type="bullet">
/// <item>acesso remoto desligado → tudo recusado (o túnel também pára, isto é a segunda barreira);</item>
/// <item>o endereço real de quem abriu o link passa a ser o da ligação (limite de tentativas, auditoria, registos);</item>
/// <item>HTTPS: a Cloudflare recebe em HTTPS e o túnel entrega nesta máquina; o pedido conta como HTTPS (cookie só cifrado);</item>
/// <item>o que só serve dentro do restaurante é recusado: agentes de impressão, leitores de ponto, tablets, entrada com código, visor e balança;</item>
/// <item>uma sessão aberta no restaurante não serve de fora (e vice-versa): só vale a sessão aberta pelo acesso remoto;</item>
/// <item>o código do telemóvel só se activa e retira dentro do restaurante, e a recuperação do administrador só no servidor;</item>
/// <item>quem está em «só consulta» não grava nada de fora, tenha as permissões que tiver.</item>
/// </list>
/// </summary>
public static class AcessoRemotoHttp
{
    private static readonly PathString[] SoNoRestaurante =
    [
        "/api/agente", "/iclock", "/api/app-venda", "/api/tablets", "/api/auth/login-pin", "/api/postos", "/api/visor", "/api/balanca", "/swagger",
        "/api/auth/codigo-telemovel", "/api/auth/recuperar",
    ];

    /// <summary>Pedidos que não são GET mas não gravam nada do negócio: continuam possíveis em «só consulta».</summary>
    private static readonly PathString[] ConsultasPorPost = ["/api/auth", "/api/menus/pre-visualizar", "/api/impressao/pdf", "/api/sistema/erros-cliente"];

    public static bool Bloqueado(PathString caminho) => SoNoRestaurante.Any(p => caminho.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>Antes do HTTPS e da autenticação.</summary>
    public static IApplicationBuilder UseAcessoRemoto(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (!PedidoRemoto.EhRemoto(ctx))
        {
            await next();
            return;
        }
        if (PedidoRemoto.PeloTunel(ctx))
        {
            ctx.Connection.RemoteIpAddress = PedidoRemoto.IpReal(ctx);
            ctx.Request.Scheme = "https";
        }
        if (!ctx.RequestServices.GetRequiredService<ConfigAcessoRemoto>().Activo)
        {
            await Recusar(ctx, "Acesso remoto desligado", "O acesso remoto a este restaurante está desligado. Peça ao responsável para o ligar em Configurações → Acesso remoto.");
            return;
        }
        if (Bloqueado(ctx.Request.Path))
        {
            await Recusar(ctx, "Só no restaurante", "Esta função só está disponível na rede do restaurante.");
            return;
        }
        await next();
    });

    /// <summary>Depois da autenticação: de fora, só vale a sessão aberta pelo acesso remoto.</summary>
    public static IApplicationBuilder UseSessaoRemota(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (ctx.User.Identity?.IsAuthenticated == true && PedidoRemoto.EhRemoto(ctx) != ctx.User.HasClaim(PedidoRemoto.Claim, "true"))
        {
            await Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sessão",
                detail: "Entre de novo: a sessão foi aberta noutro endereço.").ExecuteAsync(ctx);
            return;
        }
        if (ctx.User.HasClaim(PedidoRemoto.ClaimSoConsulta, "true") && ctx.Request.Path.StartsWithSegments("/api")
            && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
            && !ConsultasPorPost.Any(p => ctx.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
        {
            await Recusar(ctx, "Só consulta", "Fora do restaurante, este utilizador só pode consultar. Para gravar, entre no restaurante.");
            return;
        }
        await next();
    });

    private static Task Recusar(HttpContext ctx, string titulo, string detalhe) =>
        ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/hubs")
            ? Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: titulo, detail: detalhe, type: "acesso-remoto").ExecuteAsync(ctx)
            : Results.Content($"<!doctype html><html lang=\"pt\"><meta charset=\"utf-8\"><title>LAMGest</title><body style=\"font-family:sans-serif;padding:2rem\"><h1>{titulo}</h1><p>{detalhe}</p></body></html>",
                "text/html; charset=utf-8", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(ctx);
}
