using System.Security.Claims;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Comum;

namespace LAMGestRestaurant.Api.Seguranca;

/// <summary>
/// Aparelhos da app de venda: o token do aparelho chega no cabeçalho <see cref="Cabecalho"/> (pedidos da própria app) ou no
/// cookie <see cref="Cookie"/> (posto pela app no WebView). Com token, o aparelho tem de estar registado e activo; senão o
/// pedido é recusado (403 «aparelho-bloqueado») e a app volta ao emparelhamento. Sem token (navegadores dos postos) nada muda.
/// </summary>
public static class AparelhosHttp
{
    public const string Cabecalho = "X-LAMGest-Aparelho";
    public const string Cookie = "lamgest_aparelho";
    private const string Chave = "lamgest.aparelho";

    public static IApplicationBuilder UseAparelhos(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var caminho = ctx.Request.Path;
        if (!(caminho.StartsWithSegments("/api") || caminho.StartsWithSegments("/hubs"))
            || caminho.StartsWithSegments("/api/saude") || caminho.StartsWithSegments("/api/tablets/emparelhar") || caminho.StartsWithSegments("/api/tablets/ligacao"))
        {
            await next();
            return;
        }
        var token = ctx.Request.Headers[Cabecalho].FirstOrDefault() is { Length: > 0 } h ? h : ctx.Request.Cookies[Cookie];
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
        {
            await next();
            return;
        }
        var utilizador = int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
        var verificacao = await ctx.RequestServices.GetRequiredService<ServicoAparelhos>()
            .VerificarAsync(token, ctx.Connection.RemoteIpAddress?.ToString(), utilizador, ctx.RequestAborted);
        if (verificacao.Aparelho is null)
        {
            ctx.Response.Headers[Cabecalho] = "bloqueado";
            await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Aparelho", type: "aparelho-bloqueado",
                detail: verificacao.Erro).ExecuteAsync(ctx);
            return;
        }
        ctx.Items[Chave] = verificacao.Aparelho;
        await next();
    });

    internal static AparelhoLigado? Do(HttpContext? ctx) => ctx?.Items.TryGetValue(Chave, out var a) == true ? a as AparelhoLigado : null;
}

/// <summary>Aparelho do pedido actual (ver <see cref="AparelhosHttp"/>).</summary>
public class AparelhoActual(IHttpContextAccessor acessor) : IAparelhoActual
{
    public AparelhoLigado? Aparelho => AparelhosHttp.Do(acessor.HttpContext);
}
