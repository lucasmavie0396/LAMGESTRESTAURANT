using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

/// <summary><see cref="Receita"/>: valor dos serviços em contas pagas. <see cref="OcupacaoPercentagem"/>: tempo marcado sobre o horário, sem pausas nem ausências.</summary>
public record LinhaMarcacoesProfissional(int ProfissionalId, string Profissional, int Servicos, int Faltas, int MinutosMarcados, int MinutosHorario,
    decimal? OcupacaoPercentagem, decimal Receita);
public record LinhaMarcacoesServico(string Servico, int Marcados, int Realizados, decimal Receita);
public record LinhaMarcacoesCliente(string Cliente, string? Telefone, int Marcacoes, int Visitas, int Faltas, int Canceladas, decimal Receita);
public record LinhaMarcacao(int Id, DateTime InicioUtc, DateTime FimUtc, string Cliente, string? Telefone, string Servicos, string Profissionais, string? Lugares,
    SituacaoReserva Situacao, string? Motivo, decimal Receita);
/// <summary>Cliente com ficha que não volta há algum tempo e não tem nada marcado.</summary>
public record ClienteAusente(int ClienteId, string Cliente, string? Telefone, DateTime UltimaVisitaUtc, int DiasSemVir, int Visitas);
public record RelatorioMarcacoes(DateOnly Desde, DateOnly Ate, int Marcacoes, int Compareceram, int Faltaram, int Canceladas, int PorVir, decimal? TaxaComparencia,
    decimal Receita, decimal? OcupacaoPercentagem, IReadOnlyList<LinhaMarcacoesProfissional> PorProfissional, IReadOnlyList<LinhaMarcacoesServico> PorServico,
    IReadOnlyList<LinhaMarcacoesCliente> PorCliente, IReadOnlyList<LinhaMarcacao> Linhas, int DiasAusencia, IReadOnlyList<ClienteAusente> ClientesAusentes, bool Cortado);

/// <summary>
/// Relatório da agenda (salão, spa) pela data marcada. A receita vem das linhas das contas pagas que nasceram das marcações:
/// produtos vendidos à parte e contas por pagar, anuladas ou estornadas não entram.
/// </summary>
public class ServicoRelatorioMarcacoes(IAppDbContext db, ConfiguracoesSistema config, TimeProvider relogio)
{
    public const int DiasAusenciaPadrao = 60;
    private const int MaximoLinhas = 5000;

    public async Task<RelatorioMarcacoes> ObterAsync(DateOnly desde, DateOnly ate, int diasAusencia = DiasAusenciaPadrao, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        if (diasAusencia is < 1 or > 3650) throw new RegraNegocioException("O número de dias sem vir deve estar entre 1 e 3650.");
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var agora = relogio.GetUtcNow().UtcDateTime;

        var marcacoes = await db.Marcacoes.AsNoTracking().Where(m => m.InicioUtc >= inicio && m.InicioUtc < fim).OrderBy(m => m.InicioUtc).ThenBy(m => m.Id).Take(MaximoLinhas + 1)
            .Select(m => new
            {
                m.Id, m.InicioUtc, m.FimUtc, m.ClienteId, m.NomeCliente, m.Telefone, m.Estado, m.MotivoCancelamento,
                Servicos = m.Servicos.OrderBy(s => s.Ordem).Select(s => new
                {
                    s.ProdutoId, Servico = s.NomeServico, s.ProfissionalId, Profissional = s.Profissional.Nome, Lugar = s.Mesa != null ? s.Mesa.Nome : null, s.InicioUtc, s.FimUtc,
                    Receita = s.PedidoItem != null && !s.PedidoItem.Cancelado && s.PedidoItem.Pedido.Estado == EstadoPedido.Pago ? s.PedidoItem.Total : 0m,
                }).ToList(),
            }).ToListAsync(ct);
        var cortado = marcacoes.Count > MaximoLinhas;
        if (cortado) marcacoes.RemoveAt(MaximoLinhas);

        SituacaoReserva Situacao(EstadoMarcacao estado, DateTime hora) => estado switch
        {
            EstadoMarcacao.Chegada or EstadoMarcacao.Concluida => SituacaoReserva.Compareceu,
            EstadoMarcacao.Cancelada => SituacaoReserva.Cancelada,
            EstadoMarcacao.Faltou => SituacaoReserva.Faltou,
            // Pendente ou confirmada e já passou mais de 1 hora: o cliente não apareceu (a mesma regra das reservas).
            _ => hora.AddHours(1) < agora ? SituacaoReserva.Faltou : SituacaoReserva.PorVir,
        };
        var comSituacao = marcacoes.Select(m => (M: m, S: Situacao(m.Estado, m.InicioUtc))).ToList();
        var servicos = comSituacao.SelectMany(x => x.M.Servicos.Select(s => (Servico: s, x.S))).ToList();
        int Conta(SituacaoReserva s) => comSituacao.Count(x => x.S == s);

        var horario = await MinutosDeHorarioAsync(desde, ate, ct);
        var nomes = servicos.Select(s => (Id: s.Servico.ProfissionalId, Nome: s.Servico.Profissional)).Concat(horario.Select(h => (Id: h.Key, h.Value.Nome))).DistinctBy(x => x.Id);
        var porProfissional = nomes.Select(p =>
        {
            var dele = servicos.Where(s => s.Servico.ProfissionalId == p.Id).ToList();
            var validos = dele.Where(s => s.S is not (SituacaoReserva.Cancelada or SituacaoReserva.Faltou)).ToList();
            var marcados = (int)validos.Sum(s => (s.Servico.FimUtc - s.Servico.InicioUtc).TotalMinutes);
            var minutos = horario.TryGetValue(p.Id, out var h) ? h.Minutos : 0;
            return new LinhaMarcacoesProfissional(p.Id, p.Nome, validos.Count, dele.Count(s => s.S == SituacaoReserva.Faltou), marcados, minutos,
                Percentagem(marcados, minutos), dele.Sum(s => s.Servico.Receita));
        }).OrderByDescending(p => p.Receita).ThenByDescending(p => p.Servicos).ThenBy(p => p.Profissional).ToList();

        var porServico = servicos.GroupBy(s => s.Servico.ProdutoId).Select(g => new LinhaMarcacoesServico(g.Last().Servico.Servico,
                g.Count(s => s.S != SituacaoReserva.Cancelada), g.Count(s => s.S == SituacaoReserva.Compareceu), g.Sum(s => s.Servico.Receita)))
            .OrderByDescending(s => s.Receita).ThenByDescending(s => s.Marcados).ThenBy(s => s.Servico).ToList();

        // Clientes com ficha juntam-se pela ficha; os outros pelo telefone ou, sem ele, pelo nome.
        var porCliente = comSituacao.GroupBy(x => x.M.ClienteId is int c ? $"c{c}" : x.M.Telefone is { } t ? $"t{t}" : "n" + x.M.NomeCliente.ToUpperInvariant())
            .Select(g => new LinhaMarcacoesCliente(g.Last().M.NomeCliente, g.Select(x => x.M.Telefone).LastOrDefault(t => t != null), g.Count(),
                g.Count(x => x.S == SituacaoReserva.Compareceu), g.Count(x => x.S == SituacaoReserva.Faltou), g.Count(x => x.S == SituacaoReserva.Cancelada),
                g.SelectMany(x => x.M.Servicos).Sum(s => s.Receita)))
            .OrderByDescending(c => c.Receita).ThenByDescending(c => c.Visitas).ThenBy(c => c.Cliente).ToList();

        var linhas = comSituacao.Select(x => new LinhaMarcacao(x.M.Id, x.M.InicioUtc, x.M.FimUtc, x.M.NomeCliente, x.M.Telefone,
            string.Join(", ", x.M.Servicos.Select(s => s.Servico)), string.Join(", ", x.M.Servicos.Select(s => s.Profissional).Distinct()),
            string.Join(", ", x.M.Servicos.Where(s => s.Lugar != null).Select(s => s.Lugar).Distinct()) is { Length: > 0 } lugares ? lugares : null,
            x.S, x.M.MotivoCancelamento, x.M.Servicos.Sum(s => s.Receita))).ToList();

        var decididas = Conta(SituacaoReserva.Compareceu) + Conta(SituacaoReserva.Faltou);
        return new RelatorioMarcacoes(desde, ate, linhas.Count, Conta(SituacaoReserva.Compareceu), Conta(SituacaoReserva.Faltou), Conta(SituacaoReserva.Cancelada),
            Conta(SituacaoReserva.PorVir), Percentagem(Conta(SituacaoReserva.Compareceu), decididas), linhas.Sum(l => l.Receita),
            Percentagem(porProfissional.Sum(p => p.MinutosMarcados), porProfissional.Sum(p => p.MinutosHorario)), porProfissional, porServico, porCliente, linhas,
            diasAusencia, await AusentesAsync(diasAusencia, agora, ct), cortado);
    }

    private static decimal? Percentagem(int parte, int total) => total == 0 ? null : Math.Round(100m * parte / total, 1, MidpointRounding.AwayFromZero);

    private async Task<IReadOnlyList<ClienteAusente>> AusentesAsync(int dias, DateTime agora, CancellationToken ct)
    {
        var limite = agora.AddDays(-dias);
        var lista = await db.Clientes.AsNoTracking().Where(c => c.Activo)
            .Select(c => new
            {
                c.Id, c.Nome, c.Telefone,
                Ultima = db.Marcacoes.Where(m => m.ClienteId == c.Id && (m.Estado == EstadoMarcacao.Chegada || m.Estado == EstadoMarcacao.Concluida)).Max(m => (DateTime?)m.InicioUtc),
                Visitas = db.Marcacoes.Count(m => m.ClienteId == c.Id && (m.Estado == EstadoMarcacao.Chegada || m.Estado == EstadoMarcacao.Concluida)),
                TemMarcada = db.Marcacoes.Any(m => m.ClienteId == c.Id && m.InicioUtc >= agora && (m.Estado == EstadoMarcacao.Pendente || m.Estado == EstadoMarcacao.Confirmada)),
            })
            .Where(c => c.Ultima != null && c.Ultima < limite && !c.TemMarcada).OrderBy(c => c.Ultima).Take(500).ToListAsync(ct);
        return [.. lista.Select(c => new ClienteAusente(c.Id, c.Nome, c.Telefone, c.Ultima!.Value, (int)(agora - c.Ultima.Value).TotalDays, c.Visitas))];
    }

    /// <summary>Minutos de atendimento de cada profissional activo no período, pelo horário actual, sem a pausa nem as ausências.</summary>
    private async Task<Dictionary<int, (string Nome, int Minutos)>> MinutosDeHorarioAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var fuso = await config.FusoAsync();
        DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso);
        var profissionais = await db.Profissionais.AsNoTracking().Include(p => p.Horarios).Where(p => p.Activo).ToListAsync(ct);
        DateTime inicio = Utc(desde.ToDateTime(TimeOnly.MinValue)), fim = Utc(ate.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var ausencias = (await db.BloqueiosAgenda.AsNoTracking().Where(b => !b.Anulado && b.InicioUtc < fim && b.FimUtc > inicio)
            .Select(b => new { b.ProfissionalId, b.InicioUtc, b.FimUtc }).ToListAsync(ct)).ToLookup(b => b.ProfissionalId);

        var resultado = new Dictionary<int, (string, int)>();
        foreach (var p in profissionais)
        {
            var total = 0d;
            for (var d = desde; d <= ate; d = d.AddDays(1))
            {
                if (p.Horarios.FirstOrDefault(h => h.DiaSemana == (int)d.DayOfWeek) is not { } h) continue;
                // Antes e depois da pausa contam-se à parte, para uma ausência em cima da pausa não se descontar duas vezes.
                (TimeOnly De, TimeOnly A)[] periodos = h.PausaInicio is { } pi && h.PausaFim is { } pf ? [(h.Inicio, pi), (pf, h.Fim)] : [(h.Inicio, h.Fim)];
                foreach (var (de, a) in periodos)
                    total += MinutosLivres(Utc(d.ToDateTime(de)), Utc(d.ToDateTime(a)), ausencias[p.Id].Select(b => (b.InicioUtc, b.FimUtc)));
            }
            resultado[p.Id] = (p.Nome, (int)total);
        }
        return resultado;
    }

    private static double MinutosLivres(DateTime de, DateTime a, IEnumerable<(DateTime Inicio, DateTime Fim)> ausencias)
    {
        double livres = 0;
        var cursor = de;
        foreach (var (inicio, fim) in ausencias.Where(b => b.Inicio < a && b.Fim > de).OrderBy(b => b.Inicio))
        {
            if (inicio > cursor) livres += (inicio - cursor).TotalMinutes;
            if (fim > cursor) cursor = fim;
        }
        return cursor < a ? livres + (a - cursor).TotalMinutes : livres;
    }
}

public partial class ServicoDocumentosRelatorio
{
    /// <summary>Marcações do período: comparência, receita e ocupação, por profissional, serviço e cliente, e clientes que não voltam.</summary>
    private async Task<DocumentoImpressao> MarcacoesAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var r = await marcacoes.ObterAsync(desde, ate, ct: ct);
        var l = await CabecalhoAsync("Marcações", Periodo(desde, ate));
        l.Add(LinhaImpressao.NovoCartao($"Marcações ({r.Canceladas} canceladas)", Inteiro(r.Marcacoes)));
        l.Add(LinhaImpressao.NovoCartao("Receita dos serviços", Valor(r.Receita)));
        l.Add(LinhaImpressao.NovoCartao("Faltaram", Inteiro(r.Faltaram), alerta: r.Faltaram > 0));
        l.Add(LinhaImpressao.NovoCartao("Ocupação da agenda", r.OcupacaoPercentagem is decimal o ? Percentagem(o) : "—"));
        Grelha(l, "Por profissional", null, ["Profissional", "Serviços", "Faltas", "Ocupação", "Receita"],
            r.PorProfissional.Select(p => Lin(p.Profissional, Inteiro(p.Servicos), Inteiro(p.Faltas), p.OcupacaoPercentagem is decimal x ? Percentagem(x) : "—", Valor(p.Receita))),
            vazio: "Sem profissionais na agenda.");
        Grelha(l, "Por serviço", null, ["Serviço", "Marcados", "Realizados", "Receita"],
            r.PorServico.Select(s => Lin(s.Servico, Inteiro(s.Marcados), Inteiro(s.Realizados), Valor(s.Receita))), vazio: "Sem serviços marcados.");
        Grelha(l, "Por cliente", null, ["Cliente", "Visitas", "Faltas", "Canceladas", "Receita"],
            r.PorCliente.Select(c => Lin(c.Cliente, Inteiro(c.Visitas), Inteiro(c.Faltas), Inteiro(c.Canceladas), Valor(c.Receita))), vazio: "Sem clientes.");
        Grelha(l, "Marcações do período", null, ["Data", "Cliente", "Serviços", "Profissional", "Situação", "Receita"],
            r.Linhas.Select(x => Lin(x.Situacao == SituacaoReserva.Faltou, DataHora(x.InicioUtc), x.Cliente, x.Servicos, x.Profissionais, NomeSituacaoReserva(x.Situacao), Valor(x.Receita))),
            texto: 5, vazio: "Sem marcações no período.");
        Grelha(l, $"Clientes que não vêm há mais de {r.DiasAusencia} dias", null, ["Cliente", "Telefone", "Última visita", "Dias"],
            r.ClientesAusentes.Select(c => Lin(c.Cliente, c.Telefone ?? "—", Dia(c.UltimaVisitaUtc), Inteiro(c.DiasSemVir))), texto: 3, vazio: "Nenhum.");
        if (r.Cortado) l.Add(new("(Lista limitada às primeiras 5000 marcações.)"));
        Rodape(l);
        return new DocumentoImpressao("Marcações " + Periodo(desde, ate), l, cabecalho);
    }
}
