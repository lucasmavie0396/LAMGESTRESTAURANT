using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Infrastructure.Dados;
using LAMGestRestaurant.Infrastructure.Identidade;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LAMGestRestaurant.Api.Seguranca;

namespace LAMGestRestaurant.Api.Controllers;

public record PedidoLogin([Required] string NomeUtilizador, [Required] string PalavraPasse, int? TerminalId = null,
    /// <summary>De fora: código do telemóvel ou de reserva.</summary>
    [StringLength(20)] string? Codigo = null);

public record PedidoAlterarPalavraPasse([Required] string PalavraPasseActual, [Required] string NovaPalavraPasse);

public record SessaoUtilizador(
    int Id,
    string NomeUtilizador,
    string NomeCompleto,
    IReadOnlyList<string> Perfis,
    IReadOnlyList<string> Permissoes,
    bool DeveAlterarPalavraPasse,
    bool Remoto = false,
    /// <summary>De fora só pode consultar.</summary>
    bool SoConsulta = false);

[ApiController]
[Route("api/auth")]
public class AuthController(
    SignInManager<Utilizador> signIn,
    UserManager<Utilizador> utilizadores,
    AppDbContext db,
    IAuditoria auditoria,
    TimeProvider relogio) : ControllerBase
{
    private const string MensagemCredenciaisInvalidas = "Utilizador ou palavra-passe inválidos.";

    /// <summary>Resposta que faz o ecrã de entrada pedir o código do telemóvel.</summary>
    private const string TipoCodigo = "codigo-telemovel";
    private const string CookieAparelho = "LAMGest.Aparelho";

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public async Task<ActionResult<SessaoUtilizador>> Login(PedidoLogin pedido, [FromServices] ServicoPin pin, [FromServices] IAparelhoActual aparelho,
        [FromServices] ServicoEntradaRemota entradaRemota)
    {
        var utilizador = await utilizadores.FindByNameAsync(pedido.NomeUtilizador.Trim());

        // A mesma mensagem para utilizador inexistente, desactivado ou palavra-passe errada:
        // não revelar que contas existem.
        if (utilizador is null)
            return await Recusar(pedido.NomeUtilizador, "inexistente");

        if (!utilizador.Activo)
            return await Recusar(utilizador.UserName, "conta desactivada", utilizador.Id);

        if (PedidoRemoto.EhRemoto(HttpContext))
            return await LoginDeFora(utilizador, pedido, entradaRemota);

        var resultado = await signIn.PasswordSignInAsync(utilizador, pedido.PalavraPasse, isPersistent: false, lockoutOnFailure: true);
        if (resultado.IsLockedOut)
            return await Bloqueada(utilizador);
        if (!resultado.Succeeded)
            return await Recusar(utilizador.UserName, "palavra-passe errada", utilizador.Id);

        if (!await pin.PodeEntrarNoPostoAsync(utilizador.Id, aparelho.Aparelho?.TerminalId ?? pedido.TerminalId))
        {
            await signIn.SignOutAsync();
            return await OutroPosto(utilizador);
        }

        utilizador.UltimoLoginUtc = relogio.GetUtcNow().UtcDateTime;
        await utilizadores.UpdateAsync(utilizador);
        auditoria.Registar("login", "Utilizador", utilizador.Id, new { utilizador.UserName });
        await db.SaveChangesAsync();

        return await CriarSessao(utilizador);
    }

    /// <summary>
    /// Entrada pelo link externo: palavra-passe, permissão do acesso remoto e código do telemóvel, e só no fim se abre a sessão.
    /// Códigos errados contam para o bloqueio da conta, e a contagem só volta a zero com a entrada completa: quem souber a palavra-passe
    /// não consegue ir experimentando códigos.
    /// </summary>
    private async Task<ActionResult<SessaoUtilizador>> LoginDeFora(Utilizador u, PedidoLogin pedido, ServicoEntradaRemota entrada)
    {
        if (await utilizadores.IsLockedOutAsync(u))
            return await Bloqueada(u);
        if (!await utilizadores.CheckPasswordAsync(u, pedido.PalavraPasse))
        {
            await utilizadores.AccessFailedAsync(u);
            return await utilizadores.IsLockedOutAsync(u) ? await Bloqueada(u) : await Recusar(u.UserName, "palavra-passe errada", u.Id);
        }
        // De fora do restaurante só entra quem tem a permissão do acesso remoto.
        if (!(await signIn.CreateUserPrincipalAsync(u)).HasClaim(Permissoes.ClaimType, Permissoes.AcessoRemoto))
            return await RecusarDeFora(u, "sem acesso remoto",
                "Este utilizador não pode entrar pelo acesso remoto. Peça ao administrador a permissão «Entrar pelo acesso remoto».");

        switch (await entrada.VerificarAsync(u.Id, pedido.Codigo))
        {
            case ResultadoCodigo.Falta:
                return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Código do telemóvel", type: TipoCodigo,
                    detail: "Escreva o código da app do telemóvel.");
            case ResultadoCodigo.PorActivar:
                return await RecusarDeFora(u, "código do telemóvel por activar",
                    "Para entrar de fora é preciso o código do telemóvel. Active-o dentro do restaurante, na chave do topo do ecrã (Alterar palavra-passe).");
            case ResultadoCodigo.Errado:
                await utilizadores.AccessFailedAsync(u);
                return await utilizadores.IsLockedOutAsync(u) ? await Bloqueada(u)
                    : await RecusarDeFora(u, "código do telemóvel errado", "Código errado ou já usado. Espere pelo código seguinte e tente de novo.", TipoCodigo);
        }

        await utilizadores.ResetAccessFailedCountAsync(u);
        await signIn.SignInAsync(u, isPersistent: false);
        u.UltimoLoginUtc = relogio.GetUtcNow().UtcDateTime;
        await utilizadores.UpdateAsync(u);
        var token = await entrada.RegistarAparelhoAsync(u, Request.Cookies[CookieAparelho], Request.Headers.UserAgent, HttpContext.Connection.RemoteIpAddress?.ToString());
        Response.Cookies.Append(CookieAparelho, token, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, IsEssential = true, MaxAge = TimeSpan.FromDays(365), Path = "/api/auth",
        });
        auditoria.Registar("login", "Utilizador", u.Id, new { u.UserName, Via = "acesso remoto" });
        await db.SaveChangesAsync();
        return await CriarSessao(u);
    }

    private async Task<ActionResult<SessaoUtilizador>> RecusarDeFora(Utilizador u, string motivo, string detalhe, string? tipo = null)
    {
        auditoria.Registar("login.falhado", "Utilizador", u.Id, new { u.UserName, Motivo = motivo });
        await db.SaveChangesAsync();
        return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Acesso remoto", detail: detalhe, type: tipo);
    }

    private async Task<ActionResult<SessaoUtilizador>> Bloqueada(Utilizador u)
    {
        auditoria.Registar("login.bloqueado", "Utilizador", u.Id, new { u.UserName });
        await db.SaveChangesAsync();
        return Problem(statusCode: StatusCodes.Status423Locked, title: "Conta bloqueada",
            detail: "Conta bloqueada temporariamente por tentativas falhadas. Tente mais tarde ou contacte o administrador.");
    }

    // ---------- Código do telemóvel (só dentro do restaurante: ver AcessoRemotoHttp) ----------

    [HttpGet("codigo-telemovel")]
    [Authorize]
    public Task<EstadoCodigoTelemovel> CodigoTelemovelActual([FromServices] ServicoEntradaRemota entrada, CancellationToken ct) => entrada.EstadoAsync(ct);

    /// <summary>Mostra o QR code para a app do telemóvel (confirma com a palavra-passe). Só passa a valer depois de confirmar um código.</summary>
    [HttpPost("codigo-telemovel/iniciar")]
    [Authorize]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public async Task<CodigoTelemovelNovo> IniciarCodigoTelemovel(ConfirmarPalavraPasse pedido, [FromServices] ServicoEntradaRemota entrada)
    {
        var (segredo, endereco) = await entrada.IniciarAsync(pedido.PalavraPasse);
        return new CodigoTelemovelNovo(segredo, QrSvg.Desenhar(endereco));
    }

    [HttpPost("codigo-telemovel/confirmar")]
    [Authorize]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public Task<CodigosDeReserva> ConfirmarCodigoTelemovel(ConfirmarCodigoTelemovel pedido, [FromServices] ServicoEntradaRemota entrada) =>
        entrada.ConfirmarAsync(pedido.Codigo);

    [HttpPost("codigo-telemovel/desactivar")]
    [Authorize]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public async Task<IActionResult> DesactivarCodigoTelemovel(ConfirmarPalavraPasse pedido, [FromServices] ServicoEntradaRemota entrada)
    {
        await entrada.DesactivarMeuAsync(pedido.PalavraPasse);
        return NoContent();
    }

    /// <summary>Botões do ecrã de entrada táctil (só nomes de quem tem código e foi marcado pelo administrador). Num tablet, os do posto dele.</summary>
    [HttpGet("tactil")]
    [AllowAnonymous]
    public async Task<IReadOnlyList<UtilizadorTactil>> Tactil([FromServices] ServicoPin pin, [FromServices] IAparelhoActual aparelho, CancellationToken ct, int? terminalId = null) =>
        PedidoRemoto.EhRemoto(HttpContext) ? [] : await pin.ListarTactilAsync(aparelho.Aparelho?.TerminalId ?? terminalId, ct); // de fora não se mostram os nomes nem se entra com código

    /// <summary>Entrada com código no ecrã táctil. Erros contam para o mesmo bloqueio da palavra-passe.</summary>
    [HttpPost("login-pin")]
    [AllowAnonymous]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public async Task<ActionResult<SessaoUtilizador>> LoginPin(LoginPin pedido, [FromServices] ServicoPin pin, [FromServices] IAparelhoActual aparelho)
    {
        var (resultado, utilizador) = await pin.VerificarAsync(pedido.UtilizadorId, pedido.Pin);
        switch (resultado)
        {
            case ResultadoPin.Bloqueado:
                auditoria.Registar("login.bloqueado", "Utilizador", utilizador!.Id, new { utilizador.UserName, Via = "código" });
                await db.SaveChangesAsync();
                return Problem(statusCode: StatusCodes.Status423Locked, title: "Conta bloqueada",
                    detail: "Conta bloqueada temporariamente por tentativas falhadas. Tente mais tarde ou contacte o administrador.");
            case ResultadoPin.SoPalavraPasse:
                await Recusar(utilizador!.UserName, "código não permitido", utilizador.Id);
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Autenticação falhou",
                    detail: "Este utilizador tem de entrar com a palavra-passe.");
            case ResultadoPin.Invalido:
                await Recusar(utilizador?.UserName, "código errado", utilizador?.Id);
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Autenticação falhou", detail: "Código errado.");
        }

        var u = utilizador!;
        if (!await pin.PodeEntrarNoPostoAsync(u.Id, aparelho.Aparelho?.TerminalId ?? pedido.TerminalId))
            return await OutroPosto(u);
        await signIn.SignInAsync(u, isPersistent: false);
        u.UltimoLoginUtc = relogio.GetUtcNow().UtcDateTime;
        await utilizadores.UpdateAsync(u);
        auditoria.Registar("login", "Utilizador", u.Id, new { u.UserName, Via = "código" });
        await db.SaveChangesAsync();
        return await CriarSessao(u);
    }

    /// <summary>Credenciais certas, mas num posto que não é o do utilizador.</summary>
    private async Task<ActionResult<SessaoUtilizador>> OutroPosto(Utilizador u)
    {
        auditoria.Registar("login.falhado", "Utilizador", u.Id, new { u.UserName, Motivo = "posto não permitido" });
        await db.SaveChangesAsync();
        return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Posto",
            detail: "Este utilizador não pode entrar neste posto. O administrador escolhe os postos em Utilizadores.");
    }

    /// <summary>O utilizador muda o seu código de entrada (confirma com a palavra-passe).</summary>
    [HttpPost("alterar-pin")]
    [Authorize]
    public async Task<IActionResult> AlterarPin(AlterarMeuPin pedido, [FromServices] ServicoPin pin)
    {
        await pin.AlterarMeuAsync(pedido);
        return NoContent();
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        auditoria.Registar("logout", "Utilizador", User.FindFirstValue(ClaimTypes.NameIdentifier));
        await db.SaveChangesAsync();
        await signIn.SignOutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<SessaoUtilizador>> Me()
    {
        var utilizador = await utilizadores.GetUserAsync(User);
        if (utilizador is null || !utilizador.Activo)
            return Unauthorized();
        return await CriarSessao(utilizador);
    }

    [HttpPost("alterar-palavra-passe")]
    [Authorize]
    public async Task<IActionResult> AlterarPalavraPasse(PedidoAlterarPalavraPasse pedido)
    {
        var utilizador = await utilizadores.GetUserAsync(User) ?? throw new NaoEncontradoException("Utilizador não encontrado.");
        var resultado = await utilizadores.ChangePasswordAsync(utilizador, pedido.PalavraPasseActual, pedido.NovaPalavraPasse);
        if (!resultado.Succeeded)
            throw new RegraNegocioException(string.Join(" ", resultado.Errors.Select(e => e.Description)));

        utilizador.DeveAlterarPalavraPasse = false;
        await utilizadores.UpdateAsync(utilizador);
        auditoria.Registar("utilizador.alterar-palavra-passe", "Utilizador", utilizador.Id);
        await db.SaveChangesAsync();
        // A alteração renova o carimbo de segurança; renova-se também o cookie desta sessão.
        await signIn.RefreshSignInAsync(utilizador);
        return NoContent();
    }

    private async Task<ActionResult<SessaoUtilizador>> Recusar(string? nomeUtilizador, string motivo, int? utilizadorId = null)
    {
        auditoria.Registar("login.falhado", "Utilizador", utilizadorId, new { NomeUtilizador = nomeUtilizador, Motivo = motivo });
        await db.SaveChangesAsync();
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Autenticação falhou", detail: MensagemCredenciaisInvalidas);
    }

    private async Task<SessaoUtilizador> CriarSessao(Utilizador utilizador)
    {
        var principal = await signIn.CreateUserPrincipalAsync(utilizador);
        return new SessaoUtilizador(
            utilizador.Id,
            utilizador.UserName!,
            utilizador.NomeCompleto,
            [.. principal.FindAll(ClaimTypes.Role).Select(c => c.Value).Order()],
            [.. principal.FindAll(Permissoes.ClaimType).Select(c => c.Value).Distinct().Order()],
            utilizador.DeveAlterarPalavraPasse,
            principal.HasClaim(PedidoRemoto.Claim, "true"),
            principal.HasClaim(PedidoRemoto.ClaimSoConsulta, "true"));
    }
}
