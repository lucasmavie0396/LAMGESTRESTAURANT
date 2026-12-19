using System.Globalization;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Agenda;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Agenda;

/// <summary>Preparação da agenda: serviços (produtos com duração), profissionais com horário e ausências. Os lugares são as mesas das zonas de serviços.</summary>
public class ServicoPreparacaoAgenda(IAppDbContext db, IAuditoria auditoria, ConfiguracoesSistema config, INotificador notificador, TimeProvider relogio)
{
    internal static IQueryable<LugarAgendaDto> Lugares(IAppDbContext db) =>
        db.Mesas.AsNoTracking().Where(m => m.Activo && !m.Retirada && m.Estado != EstadoMesa.Indisponivel && m.Zona.Activo && m.Zona.Tipo == TipoZona.Servicos)
            .OrderBy(m => m.Zona.Ordem).ThenBy(m => m.Zona.Nome).ThenBy(m => m.Nome.Length).ThenBy(m => m.Nome)
            .Select(m => new LugarAgendaDto(m.Id, m.Nome, m.ZonaId, m.Zona.Nome));

    public async Task<IReadOnlyList<LugarAgendaDto>> LugaresAsync(CancellationToken ct) => await Lugares(db).ToListAsync(ct);

    // ---------------- Serviços ----------------

    public async Task<IReadOnlyList<ServicoAgendaDto>> ServicosAsync(bool incluirInactivos, CancellationToken ct) =>
        await db.ServicosAgenda.AsNoTracking().Where(s => incluirInactivos || (s.Activo && s.Produto.Activo))
            .OrderBy(s => s.Produto.Categoria.Nome).ThenBy(s => s.Produto.Nome)
            .Select(s => new ServicoAgendaDto(s.Id, s.ProdutoId, s.Produto.Nome, s.Produto.Categoria.Nome, s.Produto.PrecoVenda, s.DuracaoMinutos,
                s.Activo && s.Produto.Activo, s.Lugares.Select(l => l.MesaId).ToList())).ToListAsync(ct);

    /// <summary>Põe um produto na agenda ou altera a sua duração e lugares (um serviço retirado volta a ficar activo).</summary>
    public async Task<ServicoAgendaDto> GuardarServicoAsync(GuardarServicoAgenda dados)
    {
        if (!await db.Produtos.AnyAsync(p => p.Id == dados.ProdutoId && p.Activo)) throw new RegraNegocioException("Produto inexistente ou inactivo.");
        var lugares = (dados.Lugares ?? []).Distinct().ToList();
        if (lugares.Count > 0 && await db.Mesas.CountAsync(m => lugares.Contains(m.Id) && !m.Retirada && m.Zona.Tipo == TipoZona.Servicos) != lugares.Count)
            throw new RegraNegocioException("Os lugares têm de ser de uma zona de serviços.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        await ServicoMarcacoes.BloquearAgendaAsync(db);
        var servico = await db.ServicosAgenda.Include(s => s.Lugares).FirstOrDefaultAsync(s => s.ProdutoId == dados.ProdutoId);
        if (servico is null) db.ServicosAgenda.Add(servico = new ServicoAgenda { ProdutoId = dados.ProdutoId });
        servico.Activo = true;
        servico.DuracaoMinutos = dados.DuracaoMinutos;
        var novos = lugares.Except(servico.Lugares.Select(l => l.MesaId)).ToList();
        db.Entry(servico).Context.RemoveRange(servico.Lugares.Where(l => !lugares.Contains(l.MesaId)).ToList());
        servico.Lugares.AddRange(novos.Select(m => new ServicoAgendaLugar { MesaId = m }));
        await db.SaveChangesAsync();
        auditoria.Registar("agenda.servico", "ServicoAgenda", servico.Id, new { servico.ProdutoId, servico.DuracaoMinutos, Lugares = lugares });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await ServicosAsync(true, default)).Single(s => s.Id == servico.Id);
    }

    /// <summary>Tira o serviço da agenda (o produto continua à venda no POS; as marcações feitas mantêm-se).</summary>
    public async Task RetirarServicoAsync(int id)
    {
        var servico = await db.ServicosAgenda.FindAsync(id) ?? throw new NaoEncontradoException("Serviço não encontrado.");
        servico.Activo = false;
        auditoria.Registar("agenda.servico-retirar", "ServicoAgenda", id, new { servico.ProdutoId });
        await db.SaveChangesAsync();
    }

    // ---------------- Profissionais ----------------

    public async Task<IReadOnlyList<ProfissionalDto>> ProfissionaisAsync(bool incluirInactivos, CancellationToken ct)
    {
        var lista = await db.Profissionais.AsNoTracking().Include(p => p.Servicos).Include(p => p.Horarios)
            .Where(p => incluirInactivos || p.Activo).OrderBy(p => p.Ordem).ThenBy(p => p.Nome).ToListAsync(ct);
        return [.. lista.Select(p => new ProfissionalDto(p.Id, p.Nome, p.FuncionarioId, p.Ordem, p.Activo, [.. p.Servicos.Select(s => s.ServicoAgendaId)],
            [.. p.Horarios.OrderBy(h => h.DiaSemana).Select(h => new HorarioProfissionalDto(h.DiaSemana, Texto(h.Inicio), Texto(h.Fim),
                h.PausaInicio is { } i ? Texto(i) : null, h.PausaFim is { } f ? Texto(f) : null))], p.RowVersion))];
    }

    /// <summary>Funcionários activos para ligar a um profissional (só nomes).</summary>
    public async Task<IReadOnlyList<Opcao>> FuncionariosAsync(CancellationToken ct) =>
        await db.Funcionarios.AsNoTracking().Where(f => f.Activo).OrderBy(f => f.Nome).Select(f => new Opcao(f.Id, f.Nome)).ToListAsync(ct);

    public async Task<ProfissionalDto> GuardarProfissionalAsync(int? id, GuardarProfissional dados)
    {
        var nome = dados.Nome.Trim();
        if (await db.Profissionais.AnyAsync(p => p.Id != id && p.Nome == nome)) throw new ConflitoException("Já existe um profissional com este nome.", nameof(dados.Nome));
        if (dados.FuncionarioId is int f)
        {
            if (!await db.Funcionarios.AnyAsync(x => x.Id == f && x.Activo)) throw new RegraNegocioException("Funcionário inexistente ou inactivo.");
            if (await db.Profissionais.AnyAsync(p => p.Id != id && p.FuncionarioId == f)) throw new ConflitoException("Este funcionário já está ligado a outro profissional.");
        }
        var servicos = (dados.Servicos ?? []).Distinct().ToList();
        if (servicos.Count > 0 && await db.ServicosAgenda.CountAsync(s => servicos.Contains(s.Id)) != servicos.Count) throw new RegraNegocioException("Serviço inexistente.");
        var horarios = Horarios(dados.Horarios);

        await using var transacao = await db.Database.BeginTransactionAsync();
        await ServicoMarcacoes.BloquearAgendaAsync(db);
        Profissional profissional;
        if (id is int existente)
        {
            profissional = await db.Profissionais.Include(p => p.Servicos).Include(p => p.Horarios).FirstOrDefaultAsync(p => p.Id == existente)
                ?? throw new NaoEncontradoException("Profissional não encontrado.");
            db.VerificarVersao(profissional, dados.RowVersion);
            // O índice (profissional, dia) é único: saem primeiro os dias antigos.
            var contexto = db.Entry(profissional).Context;
            contexto.RemoveRange(profissional.Servicos.ToList());
            contexto.RemoveRange(profissional.Horarios.ToList());
            profissional.AlteradoEmUtc = relogio.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }
        else db.Profissionais.Add(profissional = new Profissional());
        profissional.Nome = nome;
        profissional.FuncionarioId = dados.FuncionarioId;
        profissional.Ordem = dados.Ordem;
        profissional.Servicos.AddRange(servicos.Select(s => new ProfissionalServico { ServicoAgendaId = s }));
        profissional.Horarios.AddRange(horarios);
        await db.SaveChangesAsync();
        auditoria.Registar(id is null ? "agenda.profissional-criar" : "agenda.profissional-editar", "Profissional", profissional.Id,
            new { profissional.Nome, profissional.FuncionarioId, Servicos = servicos, dados.Horarios });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return (await ProfissionaisAsync(true, default)).Single(p => p.Id == profissional.Id);
    }

    public async Task DefinirProfissionalActivoAsync(int id, bool activo)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        await ServicoMarcacoes.BloquearAgendaAsync(db);
        var profissional = await db.Profissionais.FindAsync(id) ?? throw new NaoEncontradoException("Profissional não encontrado.");
        if (!activo) await RecusarComMarcacoesAsync(id, relogio.GetUtcNow().UtcDateTime, null, $"{profissional.Nome} ainda tem");
        profissional.Activo = activo;
        auditoria.Registar(activo ? "agenda.profissional-activar" : "agenda.profissional-desactivar", "Profissional", id, new { profissional.Nome });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
    }

    // ---------------- Ausências ----------------

    public async Task<IReadOnlyList<BloqueioAgendaDto>> BloqueiosAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        return await db.BloqueiosAgenda.AsNoTracking().Where(b => !b.Anulado && b.InicioUtc < fim && b.FimUtc > inicio).OrderBy(b => b.InicioUtc)
            .Select(b => new BloqueioAgendaDto(b.Id, b.ProfissionalId, b.Profissional.Nome, b.InicioUtc, b.FimUtc, b.Motivo)).ToListAsync(ct);
    }

    public async Task<BloqueioAgendaDto> BloquearAsync(NovoBloqueioAgenda dados)
    {
        DateTime inicio = DateTime.SpecifyKind(dados.InicioUtc, DateTimeKind.Utc), fim = DateTime.SpecifyKind(dados.FimUtc, DateTimeKind.Utc);
        if (fim <= inicio) throw new RegraNegocioException("O fim da ausência tem de ser depois do início.");
        if (fim - inicio > TimeSpan.FromDays(366)) throw new RegraNegocioException("Uma ausência tem no máximo um ano.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        await ServicoMarcacoes.BloquearAgendaAsync(db);
        var profissional = await db.Profissionais.FirstOrDefaultAsync(p => p.Id == dados.ProfissionalId && p.Activo)
            ?? throw new RegraNegocioException("Profissional inexistente ou inactivo.");
        await RecusarComMarcacoesAsync(profissional.Id, inicio, fim, $"{profissional.Nome} tem nesse período");
        var bloqueio = new BloqueioAgenda
        {
            ProfissionalId = profissional.Id, InicioUtc = inicio, FimUtc = fim, Motivo = string.IsNullOrWhiteSpace(dados.Motivo) ? null : dados.Motivo.Trim(),
        };
        db.BloqueiosAgenda.Add(bloqueio);
        auditoria.Registar("agenda.ausencia", "Profissional", profissional.Id, new { profissional.Nome, bloqueio.InicioUtc, bloqueio.FimUtc, bloqueio.Motivo });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return new BloqueioAgendaDto(bloqueio.Id, profissional.Id, profissional.Nome, inicio, fim, bloqueio.Motivo);
    }

    public async Task AnularBloqueioAsync(int id)
    {
        var bloqueio = await db.BloqueiosAgenda.FirstOrDefaultAsync(b => b.Id == id && !b.Anulado) ?? throw new NaoEncontradoException("Ausência não encontrada.");
        bloqueio.Anulado = true;
        auditoria.Registar("agenda.ausencia-anular", "Profissional", bloqueio.ProfissionalId, new { bloqueio.InicioUtc, bloqueio.FimUtc });
        await db.SaveChangesAsync();
        await notificador.MesasAlteradasAsync();
    }

    // ---------------- Auxiliares ----------------

    private async Task RecusarComMarcacoesAsync(int profissionalId, DateTime inicio, DateTime? fim, string quem)
    {
        var n = await db.MarcacoesServicos.Where(s => s.ProfissionalId == profissionalId && s.FimUtc > inicio && (fim == null || s.InicioUtc < fim)
                && (s.Marcacao.Estado == EstadoMarcacao.Pendente || s.Marcacao.Estado == EstadoMarcacao.Confirmada || s.Marcacao.Estado == EstadoMarcacao.Chegada))
            .Select(s => s.MarcacaoId).Distinct().CountAsync();
        if (n > 0) throw new RegraNegocioException($"{quem} {n} {(n == 1 ? "marcação" : "marcações")} por cumprir. Remarque ou cancele primeiro.");
    }

    private static List<HorarioProfissional> Horarios(IReadOnlyList<HorarioProfissionalDto> dados)
    {
        if (dados.Count == 0) throw new RegraNegocioException("Indique pelo menos um dia de trabalho.");
        if (dados.Select(h => h.DiaSemana).Distinct().Count() != dados.Count) throw new RegraNegocioException("Há dias da semana repetidos no horário.");
        return [.. dados.Select(h =>
        {
            TimeOnly inicio = Hora(h.Inicio), fim = Hora(h.Fim);
            TimeOnly? pausaInicio = string.IsNullOrEmpty(h.PausaInicio) ? null : Hora(h.PausaInicio), pausaFim = string.IsNullOrEmpty(h.PausaFim) ? null : Hora(h.PausaFim);
            if (fim <= inicio) throw new RegraNegocioException("No horário, a hora de saída tem de ser depois da de entrada.");
            if (pausaInicio is null != pausaFim is null) throw new RegraNegocioException("Indique o início e o fim da pausa.");
            if (pausaInicio is { } pi && pausaFim is { } pf && (pf <= pi || pi < inicio || pf > fim))
                throw new RegraNegocioException("A pausa tem de estar dentro do horário.");
            return new HorarioProfissional { DiaSemana = h.DiaSemana, Inicio = inicio, Fim = fim, PausaInicio = pausaInicio, PausaFim = pausaFim };
        })];
    }

    private static TimeOnly Hora(string texto) => TimeOnly.ParseExact(texto, "HH:mm", CultureInfo.InvariantCulture);
    private static string Texto(TimeOnly hora) => hora.ToString("HH:mm", CultureInfo.InvariantCulture);
}
