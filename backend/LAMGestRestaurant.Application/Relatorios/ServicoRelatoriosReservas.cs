using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

public record LinhaSinal(DateTime DataUtc, TipoMovimentoSinal Tipo, int ReservaId, string Cliente, string Local, string? Numero, string? Metodo, string? Pedido, string? Motivo,
    string Operador, decimal Valor);
public record SinalPorUsar(int ReservaId, string Cliente, string Local, DateTime InicioUtc, EstadoReserva Estado, decimal Saldo);
/// <summary><see cref="Descontado"/>: já sem os descontos anulados. <see cref="PorUsar"/> e a lista são os de hoje (não dependem do período).</summary>
public record RelatorioSinais(DateOnly Desde, DateOnly Ate, decimal Recebido, decimal Descontado, decimal Devolvido, decimal Retido, decimal PorUsar,
    IReadOnlyList<LinhaValorQuantidade> PorMetodo, IReadOnlyList<LinhaValorQuantidade> PorOperador, IReadOnlyList<SinalPorUsar> ReservasPorUsar,
    IReadOnlyList<LinhaSinal> Linhas, bool Cortado);

public record LinhaAgendaReservas(int Id, DateTime InicioUtc, DateTime FimUtc, string Cliente, string? Telefone, string Local, string? Evento, int Pessoas, EstadoReserva Estado,
    string? Observacoes, decimal SaldoSinal);
public record AgendaReservas(DateOnly Desde, DateOnly Ate, int Reservas, int Pessoas, IReadOnlyList<LinhaAgendaReservas> Linhas);

/// <summary>Sinais das reservas (o dinheiro adiantado) e a agenda dos próximos dias, para a sala e a cozinha.</summary>
public class ServicoRelatoriosReservas(IAppDbContext db, ConfiguracoesSistema config, IConsultaUtilizadores utilizadores)
{
    public async Task<RelatorioSinais> SinaisAsync(DateOnly desde, DateOnly ate, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var todos = await db.MovimentosSinal.AsNoTracking().Where(m => m.DataUtc >= inicio && m.DataUtc < fim).OrderBy(m => m.Id)
            .Select(m => new
            {
                m.DataUtc, m.Tipo, m.Valor, m.ReservaId, Cliente = m.Reserva!.NomeCliente, m.Reserva.Ambito, Mesa = m.Reserva.Mesa != null ? m.Reserva.Mesa.Nome : null,
                Zona = m.Reserva.Zona != null ? m.Reserva.Zona.Nome : null, m.Numero, Metodo = m.MetodoPagamento != null ? m.MetodoPagamento.Nome : null,
                Pedido = m.Pagamento != null ? m.Pagamento.Pedido.Numero : null, m.Motivo, m.UtilizadorId,
            }).ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(todos.Select(m => m.UtilizadorId).Distinct(), ct);
        var linhas = todos.Select(m => new LinhaSinal(m.DataUtc, m.Tipo, m.ReservaId, m.Cliente, ServicoSinais.Local(m.Ambito, m.Mesa, m.Zona), m.Numero, m.Metodo, m.Pedido,
            m.Motivo, nomes.GetValueOrDefault(m.UtilizadorId, "?"), m.Valor)).ToList();
        decimal Soma(params TipoMovimentoSinal[] tipos) => linhas.Where(l => tipos.Contains(l.Tipo)).Sum(l => l.Valor);
        var recebidos = linhas.Where(l => l.Tipo == TipoMovimentoSinal.Recebido).ToList();
        List<LinhaValorQuantidade> Por(Func<LinhaSinal, string> chave) =>
            [.. recebidos.GroupBy(chave).Select(g => new LinhaValorQuantidade(g.Key, g.Count(), g.Sum(l => l.Valor))).OrderByDescending(l => l.Valor)];
        var porUsar = (await db.Reservas.AsNoTracking().Where(r => r.SaldoSinal > 0).OrderBy(r => r.InicioUtc)
                .Select(r => new { r.Id, r.NomeCliente, r.Ambito, Mesa = r.Mesa != null ? r.Mesa.Nome : null, Zona = r.Zona != null ? r.Zona.Nome : null, r.InicioUtc, r.Estado, r.SaldoSinal })
                .ToListAsync(ct))
            .Select(r => new SinalPorUsar(r.Id, r.NomeCliente, ServicoSinais.Local(r.Ambito, r.Mesa, r.Zona), r.InicioUtc, r.Estado, r.SaldoSinal)).ToList();
        return new RelatorioSinais(desde, ate, Soma(TipoMovimentoSinal.Recebido), -Soma(TipoMovimentoSinal.Descontado, TipoMovimentoSinal.DescontoAnulado),
            -Soma(TipoMovimentoSinal.Devolvido), -Soma(TipoMovimentoSinal.Retido), porUsar.Sum(r => r.Saldo), Por(l => l.Metodo ?? "—"), Por(l => l.Operador), porUsar,
            [.. linhas.Take(ServicoRelatoriosOperacao.MaximoLinhas)], linhas.Count > ServicoRelatoriosOperacao.MaximoLinhas);
    }

    /// <summary>Reservas por cumprir ou já chegadas que ocupam algum dia do período (sem as canceladas nem as concluídas).</summary>
    public async Task<AgendaReservas> AgendaAsync(DateOnly desde, DateOnly ate, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var reservas = await ServicoReservas.Sobrepostas(db, inicio, fim).OrderBy(r => r.InicioUtc).ThenBy(r => r.Id).Take(ServicoRelatoriosOperacao.MaximoLinhas)
            .Select(r => new
            {
                r.Id, r.InicioUtc, r.DuracaoMinutos, r.NomeCliente, r.Telefone, r.Ambito, Mesa = r.Mesa != null ? r.Mesa.Nome : null,
                Zona = r.Zona != null ? r.Zona.Nome : r.Mesa != null ? r.Mesa.Zona.Nome : null, r.Evento, r.NumeroPessoas, r.Estado, r.Observacoes, r.SaldoSinal,
            }).ToListAsync(ct);
        return new AgendaReservas(desde, ate, reservas.Count, reservas.Sum(r => r.NumeroPessoas),
            [.. reservas.Select(r => new LinhaAgendaReservas(r.Id, r.InicioUtc, r.InicioUtc.AddMinutes(r.DuracaoMinutos), r.NomeCliente, r.Telefone,
                ServicoSinais.Local(r.Ambito, r.Mesa, r.Zona), r.Evento, r.NumeroPessoas, r.Estado, r.Observacoes, r.SaldoSinal))]);
    }
}
