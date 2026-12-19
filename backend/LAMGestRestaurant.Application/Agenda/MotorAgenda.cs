using System.Globalization;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Agenda;

namespace LAMGestRestaurant.Application.Agenda;

/// <summary>Período ocupado de um profissional ou de um lugar. <see cref="Motivo"/>: para a mensagem («Marta S.», «Férias»).</summary>
internal sealed record Ocupacao(int? ProfissionalId, int? LugarId, DateTime InicioUtc, DateTime FimUtc, string Motivo, bool Ausencia);

internal sealed record ServicoAMarcar(ServicoAgenda Servico, int Minutos, int? ProfissionalId, int? LugarId);

internal sealed record ServicoAtribuido(ServicoAgenda Servico, Profissional Profissional, bool Escolhido, int? LugarId, DateTime InicioUtc, DateTime FimUtc);

/// <summary>
/// Regras da agenda, só em memória: diz se uma marcação cabe numa hora e atribui profissional e lugar quando não foram escolhidos.
/// O mesmo código serve para gravar e para procurar vagas, para o ecrã nunca propor uma hora que depois é recusada.
/// </summary>
internal sealed class MotorAgenda(IReadOnlyList<Profissional> profissionais, IReadOnlyList<LugarAgendaDto> lugares, IReadOnlyList<Ocupacao> ocupacoes, TimeZoneInfo fuso)
{
    /// <summary>Os serviços seguem-se uns aos outros. Lança com a razão se não couber.</summary>
    public List<ServicoAtribuido> Atribuir(IReadOnlyList<ServicoAMarcar> servicos, DateTime inicioUtc, bool foraHorario)
    {
        var resultado = new List<ServicoAtribuido>();
        var inicio = inicioUtc;
        foreach (var s in servicos)
        {
            var fim = inicio.AddMinutes(s.Minutos);
            var profissional = EscolherProfissional(s, inicio, fim, foraHorario, resultado.LastOrDefault()?.Profissional.Id);
            var lugar = EscolherLugar(s, inicio, fim, resultado.LastOrDefault()?.LugarId);
            resultado.Add(new ServicoAtribuido(s.Servico, profissional, s.ProfissionalId is not null, lugar, inicio, fim));
            inicio = fim;
        }
        return resultado;
    }

    public List<ServicoAtribuido>? Tentar(IReadOnlyList<ServicoAMarcar> servicos, DateTime inicioUtc)
    {
        try { return Atribuir(servicos, inicioUtc, foraHorario: false); }
        catch (Exception e) when (e is RegraNegocioException or ConflitoException) { return null; }
    }

    private static bool Faz(Profissional p, ServicoAgenda s) => p.Servicos.Count == 0 || p.Servicos.Any(x => x.ServicoAgendaId == s.Id);

    private Profissional EscolherProfissional(ServicoAMarcar s, DateTime inicio, DateTime fim, bool foraHorario, int? anterior)
    {
        if (s.ProfissionalId is int id)
        {
            var p = profissionais.FirstOrDefault(x => x.Id == id) ?? throw new RegraNegocioException("Profissional inexistente ou inactivo.");
            if (!Faz(p, s.Servico)) throw new RegraNegocioException($"{p.Nome} não faz o serviço {s.Servico.Produto.Nome}.");
            if (Ocupado(p, inicio, fim) is { } o)
                throw new ConflitoException(o.Ausencia
                    ? $"{p.Nome} está ausente nesse horário ({o.Motivo})."
                    : $"{p.Nome} já tem uma marcação nesse horário ({o.Motivo}, {Hora(o.InicioUtc)} às {Hora(o.FimUtc)}).");
            if (!foraHorario && !NoHorario(p, inicio, fim))
                throw new RegraNegocioException($"{p.Nome} não atende das {Hora(inicio)} às {Hora(fim)} nesse dia (fora do horário ou na pausa).");
            return p;
        }
        var candidatos = profissionais.Where(p => Faz(p, s.Servico)).ToList();
        if (candidatos.Count == 0) throw new RegraNegocioException($"Nenhum profissional faz o serviço {s.Servico.Produto.Nome}.");
        var dia = Local(inicio).Date;
        // Primeiro quem já está com este cliente; depois quem tem menos trabalho nesse dia, para distribuir.
        return candidatos.Where(p => Ocupado(p, inicio, fim) is null && (foraHorario || NoHorario(p, inicio, fim)))
                   .OrderByDescending(p => p.Id == anterior)
                   .ThenByDescending(p => NoHorario(p, inicio, fim))
                   .ThenBy(p => ocupacoes.Where(o => o.ProfissionalId == p.Id && !o.Ausencia && Local(o.InicioUtc).Date == dia).Sum(o => (o.FimUtc - o.InicioUtc).TotalMinutes))
                   .ThenBy(p => p.Ordem).ThenBy(p => p.Nome, StringComparer.CurrentCulture)
                   .FirstOrDefault()
               ?? throw new ConflitoException($"Não há profissional livre para {s.Servico.Produto.Nome} das {Hora(inicio)} às {Hora(fim)}.");
    }

    private int? EscolherLugar(ServicoAMarcar s, DateTime inicio, DateTime fim, int? anterior)
    {
        var permitidos = s.Servico.Lugares.Select(l => l.MesaId).ToHashSet();
        if (s.LugarId is int id)
        {
            var lugar = lugares.FirstOrDefault(l => l.Id == id) ?? throw new RegraNegocioException("Lugar inexistente ou indisponível.");
            if (permitidos.Count > 0 && !permitidos.Contains(id))
                throw new RegraNegocioException($"O serviço {s.Servico.Produto.Nome} não se faz em {lugar.Nome}.");
            if (Ocupado(id, inicio, fim) is { } o)
                throw new ConflitoException($"{lugar.Nome} já está ocupado nesse horário ({o.Motivo}, {Hora(o.InicioUtc)} às {Hora(o.FimUtc)}).");
            return id;
        }
        var candidatos = lugares.Where(l => permitidos.Count == 0 || permitidos.Contains(l.Id)).ToList();
        // Sem lugares criados, a marcação é só do profissional. Com lugares obrigatórios entretanto desactivados, não há onde fazer.
        if (candidatos.Count == 0)
            return permitidos.Count == 0 ? null : throw new RegraNegocioException($"Os lugares do serviço {s.Servico.Produto.Nome} estão desactivados.");
        return candidatos.Where(l => Ocupado(l.Id, inicio, fim) is null).OrderByDescending(l => l.Id == anterior).Select(l => (int?)l.Id).FirstOrDefault()
               ?? throw new ConflitoException($"Não há lugar livre para {s.Servico.Produto.Nome} das {Hora(inicio)} às {Hora(fim)}.");
    }

    private Ocupacao? Ocupado(Profissional p, DateTime inicio, DateTime fim) =>
        ocupacoes.FirstOrDefault(o => o.ProfissionalId == p.Id && o.InicioUtc < fim && o.FimUtc > inicio);

    private Ocupacao? Ocupado(int lugarId, DateTime inicio, DateTime fim) =>
        ocupacoes.FirstOrDefault(o => o.LugarId == lugarId && o.InicioUtc < fim && o.FimUtc > inicio);

    private bool NoHorario(Profissional p, DateTime inicioUtc, DateTime fimUtc)
    {
        DateTime inicio = Local(inicioUtc), fim = Local(fimUtc);
        if (p.Horarios.FirstOrDefault(h => h.DiaSemana == (int)inicio.DayOfWeek) is not { } h) return false;
        var dia = inicio.Date;
        if (inicio < dia + h.Inicio.ToTimeSpan() || fim > dia + h.Fim.ToTimeSpan()) return false;
        return h.PausaInicio is not { } pi || h.PausaFim is not { } pf || fim <= dia + pi.ToTimeSpan() || inicio >= dia + pf.ToTimeSpan();
    }

    private DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso);
    private string Hora(DateTime utc) => Local(utc).ToString("HH:mm", CultureInfo.InvariantCulture);
}
