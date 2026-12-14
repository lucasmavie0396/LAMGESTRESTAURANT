using System.Security.Claims;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Authentication;

namespace LAMGestRestaurant.Api.Seguranca;

/// <summary>
/// Em cada pedido, retira da sessão as permissões dos módulos que a licença não inclui (Configurações → Licença). Vale também para
/// as sessões abertas antes de activar uma licença nova. O estado da licença está em cache (5 minutos).
/// </summary>
public sealed class ModulosLicencaClaims(ServicoLicenca licenca) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || !principal.HasClaim(c => c.Type == Permissoes.ClaimType))
            return principal;
        ModulosPermissoes.Retirar(principal, (await licenca.EstadoAsync()).ModulosExcluidos);
        return principal;
    }
}
