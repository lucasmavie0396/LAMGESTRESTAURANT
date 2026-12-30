using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.Dados;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Infrastructure.Identidade;

/// <summary>
/// Código de instalação com bloqueio: 5 errados seguidos em menos de 15 minutos, contados pela auditoria (reiniciar o serviço não os
/// apaga) e em conjunto para todas as operações que o pedem.
/// </summary>
public class VerificacaoCodigoInstalacao(AppDbContext db, CodigoInstalacao codigoInstalacao, IAuditoria auditoria, TimeProvider relogio) : IVerificacaoCodigoInstalacao
{
    public const int MaximoErros = 5;
    public static readonly TimeSpan Bloqueio = TimeSpan.FromMinutes(15);

    private static readonly string[] Errados = [ServicoRecuperacao.AccaoErrado, ServicoLicenca.AccaoCodigoErrado];
    private static readonly string[] Contam = [.. Errados, ServicoRecuperacao.AccaoCerto, ServicoLicenca.AccaoCodigoCerto];

    /// <summary>Uma verificação de cada vez: pedidos em simultâneo não passam à frente da contagem de erros.</summary>
    private static readonly SemaphoreSlim Vez = new(1, 1);

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    public async Task ConfirmarAsync(string codigo, string accaoErrado, CancellationToken ct = default)
    {
        await Vez.WaitAsync(ct);
        try
        {
            if (await BloqueadaAteAsync(ct) is { } ate)
                throw new AcessoNegadoException(MensagemBloqueio(ate - Agora));
            if (codigoInstalacao.Valido(codigo))
                return;
            auditoria.Registar(accaoErrado);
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
        var ultimas = await db.RegistosAuditoria.AsNoTracking().Where(r => Contam.Contains(r.Accao))
            .OrderByDescending(r => r.Id).Take(MaximoErros).Select(r => new { r.Accao, r.DataUtc }).ToListAsync(ct);
        if (ultimas.Count < MaximoErros || ultimas.Any(r => !Errados.Contains(r.Accao)) || ultimas[0].DataUtc - ultimas[^1].DataUtc >= Bloqueio)
            return null;
        // Erros com data futura (o relógio esteve adiantado e foi acertado) não podem bloquear até essa data.
        if (ultimas[0].DataUtc > Agora + Bloqueio)
            return null;
        var fim = ultimas[0].DataUtc + Bloqueio;
        return fim > Agora ? fim : null;
    }

    private static string MensagemBloqueio(TimeSpan falta) =>
        $"Demasiados códigos errados. Tente de novo daqui a {Math.Max(1, (int)Math.Ceiling(falta.TotalMinutes))} min.";
}
