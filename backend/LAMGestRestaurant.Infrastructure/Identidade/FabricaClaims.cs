using System.Security.Claims;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LAMGestRestaurant.Infrastructure.Identidade;

/// <summary>
/// Acrescenta o nome completo às claims da sessão (perfis e permissões vêm da base do Identity). Sessão aberta pelo acesso remoto:
/// marcada como tal e sem as permissões de vender, cobrar, caixa e cozinha (<see cref="Permissoes.BloqueadasRemoto"/>).
/// Sem as permissões dos módulos que a licença não inclui (<see cref="ModulosPermissoes"/>).
/// </summary>
public class FabricaClaims(UserManager<Utilizador> utilizadores, RoleManager<Perfil> perfis, IOptions<IdentityOptions> opcoes, IHttpContextAccessor acessor,
    IServiceProvider servicos)
    : UserClaimsPrincipalFactory<Utilizador, Perfil>(utilizadores, perfis, opcoes)
{
    public const string NomeCompleto = "nome_completo";
    /// <summary>Presente quando o utilizador tem de alterar a palavra-passe; a API só permite /api/auth até lá.</summary>
    public const string DeveAlterarPalavraPasse = "deve_alterar_palavra_passe";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Utilizador utilizador)
    {
        var identidade = await base.GenerateClaimsAsync(utilizador);
        identidade.AddClaim(new Claim(NomeCompleto, utilizador.NomeCompleto));
        if (utilizador.DeveAlterarPalavraPasse)
            identidade.AddClaim(new Claim(DeveAlterarPalavraPasse, "true"));
        if (servicos.GetService<Application.Licencas.ServicoLicenca>() is { } licenca)
            ModulosPermissoes.Retirar(new ClaimsPrincipal(identidade), (await licenca.EstadoAsync()).ModulosExcluidos);
        if (acessor.HttpContext is { } ctx && PedidoRemoto.EhRemoto(ctx))
        {
            var soConsulta = await servicos.GetRequiredService<Dados.AppDbContext>().UtilizadoresRemotos.AnyAsync(r => r.UtilizadorId == utilizador.Id && r.SoConsulta);
            foreach (var c in identidade.FindAll(c => c.Type == Permissoes.ClaimType
                         && (Permissoes.BloqueadasRemoto.Contains(c.Value) || soConsulta && !Permissoes.DeConsulta.Contains(c.Value))).ToList())
                identidade.RemoveClaim(c);
            identidade.AddClaim(new Claim(PedidoRemoto.Claim, "true"));
            if (soConsulta)
                identidade.AddClaim(new Claim(PedidoRemoto.ClaimSoConsulta, "true"));
        }
        return identidade;
    }
}
