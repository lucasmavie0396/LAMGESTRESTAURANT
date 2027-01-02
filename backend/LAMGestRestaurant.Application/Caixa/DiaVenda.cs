using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary>Resposta de <c>GET api/caixa/dias/venda</c>: null = pode vender; senão, a razão (mostrada no ecrã de venda).</summary>
public record EstadoVendaDia(string? Bloqueio, DateOnly Hoje);

/// <summary>
/// Só se vende no dia comercial em curso (data local menos a hora de fim do dia, ver
/// <see cref="ConfiguracoesSistema.DiaComercialAsync"/>): o dia de operação aberto — e, sem dia de operação, o caixa aberto do posto —
/// tem de ser de hoje. Se a configuração exige «Abrir Dia», sem dia aberto (ainda não aberto, ou já fechado) também não se vende. Abrir contas e juntar produtos é recusado; enviar o que já está na conta, retirar produtos e receber o
/// pagamento das contas que ficaram abertas continuam (no caixa antigo, antes de o fechar).
/// </summary>
public static class DiaVenda
{
    public static async Task<EstadoVendaDia> EstadoAsync(IAppDbContext db, ConfiguracoesSistema config, TimeProvider relogio, int? terminalId,
        IConsultaUtilizadores utilizadores, CancellationToken ct = default)
    {
        var hoje = await config.DiaComercialAsync(relogio);
        var aberto = await db.DiasOperacao.AsNoTracking().Where(d => d.Estado == EstadoDia.Aberto).Select(d => (DateOnly?)d.Data)
            .FirstOrDefaultAsync(ct);
        if (aberto is DateOnly dia && dia != hoje)
            return new(
                $"O dia de operação aberto é {dia:dd/MM/yyyy} e hoje é {hoje:dd/MM/yyyy}: não pode abrir contas nem juntar produtos. " +
                $"{await ContasAntigasAsync(db, config, hoje, ct)}Feche os caixas e o dia (menu Caixa) e abra o dia de hoje.", hoje);
        if (terminalId is int terminal)
        {
            // Caixas abertos sem dia de operação (configuração sem «Abrir Dia»): conta o dia comercial em que foram abertos.
            var aberturas = await db.SessoesCaixa.AsNoTracking()
                .Where(s => s.TerminalId == terminal && s.Estado == EstadoSessaoCaixa.Aberta && s.DiaOperacaoId == null)
                .Select(s => new { s.AbertaEmUtc, s.UtilizadorAberturaId }).ToListAsync(ct);
            if (aberturas.Count > 0)
            {
                var fuso = await config.FusoAsync();
                var horaFim = await config.HoraFimDiaAsync();
                var antiga = aberturas.Select(a => new { a.UtilizadorAberturaId, Dia = ConfiguracoesSistema.DiaComercialDe(a.AbertaEmUtc, fuso, horaFim) })
                    .Where(a => a.Dia != hoje && a.Dia != default).OrderBy(a => a.Dia).FirstOrDefault();
                if (antiga is not null)
                {
                    var quem = (await utilizadores.NomesAsync([antiga.UtilizadorAberturaId], ct)).GetValueOrDefault(antiga.UtilizadorAberturaId);
                    return new(
                        $"O caixa deste posto foi aberto no dia {antiga.Dia:dd/MM/yyyy}{(quem is null ? "" : $" por {quem}")} e hoje é {hoje:dd/MM/yyyy}: " +
                        $"não pode abrir contas nem juntar produtos. {await ContasAntigasAsync(db, config, hoje, ct)}" +
                        "Feche esse caixa e abra-o de novo (menu Caixa).", hoje);
                }
            }
        }
        if (aberto is null && await config.BoolAsync(Domain.Sistema.ChavesConfiguracao.ExigirDiaAberto, padrao: true))
            return new(await db.DiasOperacao.AnyAsync(d => d.Data == hoje && d.Estado == EstadoDia.Fechado, ct)
                ? $"O dia {hoje:dd/MM/yyyy} já foi fechado: não pode abrir contas nem juntar produtos. Só o administrador o pode reabrir (menu Caixa)."
                : "O dia ainda não foi aberto: não pode abrir contas nem juntar produtos. O gerente tem de carregar em «Abrir Dia» no menu Caixa.", hoje);
        return new(null, hoje);
    }

    /// <summary>
    /// «Há N contas abertas de dias anteriores: receba-as primeiro. » — ou nada, se não houver: o aviso só fala de contas quando
    /// as há (sem elas, basta fechar o caixa ou o dia). Se as configurações deixam transitar mesas e pedidos sem mesa, não é preciso recebê-las.
    /// </summary>
    private static async Task<string> ContasAntigasAsync(IAppDbContext db, ConfiguracoesSistema config, DateOnly hoje, CancellationToken ct)
    {
        if (await config.BoolAsync(Domain.Sistema.ChavesConfiguracao.FecharDiaComMesasAbertas)
            && await config.BoolAsync(Domain.Sistema.ChavesConfiguracao.FecharDiaComContasAbertas, padrao: true)) return "";
        var abertas = await db.Pedidos.AsNoTracking().Where(p => p.Estado == EstadoPedido.Aberto).Select(p => p.CriadoEmUtc).ToListAsync(ct);
        if (abertas.Count == 0) return "";
        var fuso = await config.FusoAsync();
        var horaFim = await config.HoraFimDiaAsync();
        var n = abertas.Count(c => ConfiguracoesSistema.DiaComercialDe(c, fuso, horaFim) < hoje);
        return n switch
        {
            0 => "",
            1 => "Há 1 conta aberta de um dia anterior: receba-a primeiro. ",
            _ => $"Há {n} contas abertas de dias anteriores: receba-as primeiro. ",
        };
    }

    /// <summary>Recusa (regra de negócio) se não for possível vender agora.</summary>
    public static async Task VerificarAsync(IAppDbContext db, ConfiguracoesSistema config, TimeProvider relogio, int? terminalId, IConsultaUtilizadores utilizadores)
    {
        if ((await EstadoAsync(db, config, relogio, terminalId, utilizadores)).Bloqueio is string motivo)
            throw new RegraNegocioException(motivo);
    }
}
