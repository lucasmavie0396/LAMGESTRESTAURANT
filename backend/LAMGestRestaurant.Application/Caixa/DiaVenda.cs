using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary>Resposta de <c>GET api/caixa/dias/venda</c>: null = pode vender; senão, a razão (mostrada no ecrã de venda).</summary>
public record EstadoVendaDia(string? Bloqueio, DateOnly Hoje);

/// <summary>
/// Só se vende no dia comercial em curso (data local menos a hora de fim do dia, ver
/// <see cref="ConfiguracoesSistema.DiaComercialAsync"/>): o dia de operação aberto — e, sem dia de operação, o caixa aberto do posto —
/// tem de ser de hoje. Abrir contas e juntar produtos é recusado; enviar o que já está na conta, retirar produtos e receber o
/// pagamento das contas que ficaram abertas continuam (no caixa antigo, antes de o fechar).
/// </summary>
public static class DiaVenda
{
    public static async Task<EstadoVendaDia> EstadoAsync(IAppDbContext db, ConfiguracoesSistema config, TimeProvider relogio, int? terminalId,
        CancellationToken ct = default)
    {
        var hoje = await config.DiaComercialAsync(relogio);
        var aberto = await db.DiasOperacao.AsNoTracking().Where(d => d.Estado == EstadoDia.Aberto).Select(d => (DateOnly?)d.Data)
            .FirstOrDefaultAsync(ct);
        if (aberto is DateOnly dia && dia != hoje)
            return new(
                $"O dia de operação aberto é {dia:dd/MM/yyyy} e hoje é {hoje:dd/MM/yyyy}: não pode abrir contas nem juntar produtos. " +
                "Receba as contas que ficaram abertas, feche os caixas e o dia (menu Caixa) e abra o dia de hoje.", hoje);
        if (terminalId is int terminal)
        {
            // Caixas abertos sem dia de operação (configuração sem «Abrir Dia»): conta o dia comercial em que foram abertos.
            var aberturas = await db.SessoesCaixa.AsNoTracking()
                .Where(s => s.TerminalId == terminal && s.Estado == EstadoSessaoCaixa.Aberta && s.DiaOperacaoId == null)
                .Select(s => s.AbertaEmUtc).ToListAsync(ct);
            if (aberturas.Count > 0)
            {
                var fuso = await config.FusoAsync();
                var horaFim = await config.HoraFimDiaAsync();
                if (aberturas.Select(a => ConfiguracoesSistema.DiaComercialDe(a, fuso, horaFim)).Where(d => d != hoje).Order().FirstOrDefault() is { } antigo
                    && antigo != default)
                    return new(
                        $"O caixa deste posto foi aberto no dia {antigo:dd/MM/yyyy} e hoje é {hoje:dd/MM/yyyy}: não pode abrir contas nem juntar produtos. " +
                        "Receba as contas que ficaram abertas, feche o caixa e abra-o de novo.", hoje);
            }
        }
        return new(null, hoje);
    }

    /// <summary>Recusa (regra de negócio) se não for possível vender agora.</summary>
    public static async Task VerificarAsync(IAppDbContext db, ConfiguracoesSistema config, TimeProvider relogio, int? terminalId)
    {
        if ((await EstadoAsync(db, config, relogio, terminalId)).Bloqueio is string motivo)
            throw new RegraNegocioException(motivo);
    }
}
