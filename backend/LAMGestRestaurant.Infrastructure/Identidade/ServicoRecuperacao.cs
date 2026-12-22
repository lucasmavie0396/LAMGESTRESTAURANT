using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.Dados;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Infrastructure.Identidade;

/// <summary>
/// Código de instalação: o mesmo do LAMGest-Setup.exe. Só a derivação PBKDF2 (SHA-256, 200 000 iterações, com sal) fica no programa;
/// o código em si não está aqui nem no repositório.
/// </summary>
public class CodigoInstalacao
{
    /// <summary>Iguais aos de LAMGestRestaurant.Instalador.Motor.CodigoInstalacao (um teste garante-o).</summary>
    public const string SalBase64 = "gdGMZRGW6Sq3qCsQk0keIw==";
    public const string DerivadoBase64 = "aZl34N6/GEWRCc58+gnzuxeFY+fQFFwp+L85VlM4GQE=";
    private const int Iteracoes = 200_000;

    public virtual bool Valido(string? codigo)
    {
        if (string.IsNullOrEmpty(codigo))
            return false;
        var derivado = Convert.FromBase64String(DerivadoBase64);
        var tentativa = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(codigo), Convert.FromBase64String(SalBase64), Iteracoes, HashAlgorithmName.SHA256, derivado.Length);
        return CryptographicOperations.FixedTimeEquals(tentativa, derivado);
    }
}

/// <summary>Código próprio dos testes automáticos (só nos ambientes E2E e Testing): o verdadeiro nunca entra nos testes.</summary>
public sealed class CodigoInstalacaoTeste(string esperado) : CodigoInstalacao
{
    public override bool Valido(string? codigo) => codigo == esperado;
}

public sealed record CodigoRecuperacao([Required(ErrorMessage = "Escreva o código de instalação."), StringLength(100)] string Codigo);

public sealed record RecuperarAdministrador(
    [Required(ErrorMessage = "Escreva o código de instalação."), StringLength(100)] string Codigo,
    int UtilizadorId,
    [Required(ErrorMessage = "Indique a nova palavra-passe."), StringLength(100)] string NovaPalavraPasse);

public sealed record AdministradorRecuperavel(int Id, string NomeUtilizador, string NomeCompleto, bool Activo);

/// <summary>Recuperação recente, para o aviso aos administradores.</summary>
public sealed record RecuperacaoFeita(long Id, string Utilizador, DateTime DataUtc);

/// <summary>
/// Recuperação da palavra-passe de um administrador com o código de instalação, quando não há outro administrador que a reponha.
/// O código é igual em todos os clientes: por isso só se usa no próprio servidor (ver <c>RecuperacaoController</c>), 5 códigos errados
/// bloqueiam-na durante 15 minutos (contados pela auditoria: reiniciar o serviço não os apaga) e cada recuperação avisa os administradores.
/// </summary>
public class ServicoRecuperacao(
    AppDbContext db,
    UserManager<Utilizador> utilizadores,
    CodigoInstalacao codigoInstalacao,
    IAuditoria auditoria,
    TimeProvider relogio)
{
    public const string AccaoErrado = "administrador.recuperacao-codigo-errado";
    public const string AccaoCerto = "administrador.recuperacao-codigo-certo";
    public const string AccaoRecuperar = "administrador.recuperar";
    public const int MaximoErros = 5;
    public static readonly TimeSpan Bloqueio = TimeSpan.FromMinutes(15);
    /// <summary>Durante quanto tempo os administradores vêem o aviso.</summary>
    public static readonly TimeSpan DuracaoAviso = TimeSpan.FromDays(15);

    /// <summary>Uma verificação de cada vez: pedidos em simultâneo não passam à frente da contagem de erros.</summary>
    private static readonly SemaphoreSlim Vez = new(1, 1);

    /// <summary>Confirma o código e devolve os administradores que se podem recuperar (também os desactivados).</summary>
    public async Task<IReadOnlyList<AdministradorRecuperavel>> VerificarAsync(string codigo, CancellationToken ct = default)
    {
        await ConfirmarCodigoAsync(codigo, ct);
        auditoria.Registar(AccaoCerto);
        await db.SaveChangesAsync(ct);
        return [.. (await utilizadores.GetUsersInRoleAsync(PerfisPadrao.Administrador))
            .OrderByDescending(u => u.Activo).ThenBy(u => u.NomeCompleto).ThenBy(u => u.Id)
            .Select(u => new AdministradorRecuperavel(u.Id, u.UserName!, u.NomeCompleto, u.Activo))];
    }

    /// <summary>Define a palavra-passe, desbloqueia e activa a conta. As sessões abertas desse utilizador terminam.</summary>
    public async Task RecuperarAsync(RecuperarAdministrador dados, CancellationToken ct = default)
    {
        await ConfirmarCodigoAsync(dados.Codigo, ct);

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        var u = await utilizadores.FindByIdAsync(dados.UtilizadorId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (u is null || !await utilizadores.IsInRoleAsync(u, PerfisPadrao.Administrador))
            throw new RegraNegocioException("Só se recupera a palavra-passe de um administrador.");

        // Renova também o carimbo de segurança (termina as sessões abertas).
        ServicoUtilizadores.Verificar(await utilizadores.ResetPasswordAsync(u, await utilizadores.GeneratePasswordResetTokenAsync(u), dados.NovaPalavraPasse));
        var estavaDesactivado = !u.Activo;
        u.Activo = true;
        u.DeveAlterarPalavraPasse = false;
        ServicoUtilizadores.Verificar(await utilizadores.UpdateAsync(u));
        ServicoUtilizadores.Verificar(await utilizadores.SetLockoutEndDateAsync(u, null));
        ServicoUtilizadores.Verificar(await utilizadores.ResetAccessFailedCountAsync(u));
        auditoria.Registar(AccaoRecuperar, "Utilizador", u.Id, new { u.UserName, Reactivado = estavaDesactivado });
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<RecuperacaoFeita>> RecentesAsync(CancellationToken ct = default)
    {
        var desde = Agora - DuracaoAviso;
        var registos = await db.RegistosAuditoria.AsNoTracking().Where(r => r.Accao == AccaoRecuperar && r.DataUtc >= desde)
            .OrderByDescending(r => r.DataUtc).Take(5).Select(r => new { r.Id, r.EntidadeId, r.DataUtc }).ToListAsync(ct);
        var ids = registos.Select(r => int.TryParse(r.EntidadeId, out var id) ? id : 0).ToList();
        var nomes = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.NomeCompleto, ct);
        return [.. registos.Select((r, i) => new RecuperacaoFeita(r.Id, nomes.GetValueOrDefault(ids[i], "?"), r.DataUtc))];
    }

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    private async Task ConfirmarCodigoAsync(string codigo, CancellationToken ct)
    {
        await Vez.WaitAsync(ct);
        try
        {
            if (await BloqueadaAteAsync(ct) is { } ate)
                throw new AcessoNegadoException(MensagemBloqueio(ate - Agora));
            if (codigoInstalacao.Valido(codigo))
                return;
            auditoria.Registar(AccaoErrado);
            // O erro fica registado mesmo que quem pediu desista a meio.
            await db.SaveChangesAsync(CancellationToken.None);
            throw new AcessoNegadoException(await BloqueadaAteAsync(CancellationToken.None) is { } fim ? MensagemBloqueio(fim - Agora) : "Código de instalação errado.");
        }
        finally
        {
            Vez.Release();
        }
    }

    /// <summary>Fim do bloqueio: 5 erros seguidos (sem um código certo pelo meio) em menos de 15 minutos.</summary>
    private async Task<DateTime?> BloqueadaAteAsync(CancellationToken ct)
    {
        var ultimas = await db.RegistosAuditoria.AsNoTracking().Where(r => r.Accao == AccaoErrado || r.Accao == AccaoCerto)
            .OrderByDescending(r => r.Id).Take(MaximoErros).Select(r => new { r.Accao, r.DataUtc }).ToListAsync(ct);
        if (ultimas.Count < MaximoErros || ultimas.Any(r => r.Accao == AccaoCerto) || ultimas[0].DataUtc - ultimas[^1].DataUtc >= Bloqueio)
            return null;
        var fim = ultimas[0].DataUtc + Bloqueio;
        return fim > Agora ? fim : null;
    }

    private static string MensagemBloqueio(TimeSpan falta) =>
        $"Demasiados códigos errados. Tente de novo daqui a {Math.Max(1, (int)Math.Ceiling(falta.TotalMinutes))} min.";
}
