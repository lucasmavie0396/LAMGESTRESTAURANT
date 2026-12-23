using System.Linq.Expressions;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Agenda;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Agenda;

/// <summary>
/// Marcações do salão ou spa. Um profissional e um lugar nunca têm duas marcações ao mesmo tempo: as gravações fazem fila
/// (bloqueio da agenda na base de dados) e a disponibilidade é verificada já dentro dela. Nada se apaga: cancela-se com motivo.
/// </summary>
public class ServicoMarcacoes(IAppDbContext db, IAuditoria auditoria, IUtilizadorActual actual, INotificador notificador, ConfiguracoesSistema config,
    ServicoPedidos pedidos, TimeProvider relogio)
{
    private const int PassoVagasMinutos = 15;
    private const int MaximoLista = 2000;

    private static readonly Dictionary<EstadoMarcacao, EstadoMarcacao[]> Transicoes = new()
    {
        [EstadoMarcacao.Pendente] = [EstadoMarcacao.Confirmada, EstadoMarcacao.Chegada, EstadoMarcacao.Cancelada, EstadoMarcacao.Faltou],
        [EstadoMarcacao.Confirmada] = [EstadoMarcacao.Chegada, EstadoMarcacao.Cancelada, EstadoMarcacao.Faltou],
        [EstadoMarcacao.Chegada] = [EstadoMarcacao.Concluida],
    };

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    private static readonly Expression<Func<Marcacao, MarcacaoAgendaDto>> Projeccao = m => new MarcacaoAgendaDto(
        m.Id, m.ClienteId, m.NomeCliente, m.Telefone, m.InicioUtc, m.FimUtc,
        m.Estado == EstadoMarcacao.Chegada && m.Pedido != null && m.Pedido.Estado == EstadoPedido.Pago ? EstadoMarcacao.Concluida : m.Estado,
        m.Observacoes, m.MotivoCancelamento, m.Servicos.Sum(s => s.PrecoPrevisto), m.PedidoId, m.Pedido != null ? m.Pedido.Numero : null,
        m.Pedido != null ? m.Pedido.Estado : null,
        m.Servicos.OrderBy(s => s.Ordem).Select(s => new MarcacaoServicoDto(s.Id, s.ProdutoId, s.NomeServico, s.PrecoPrevisto, s.ProfissionalId, s.Profissional.Nome,
            s.ProfissionalEscolhido, s.MesaId, s.Mesa != null ? s.Mesa.Nome : null, s.InicioUtc, s.FimUtc)).ToList(),
        m.RowVersion);

    public async Task<IReadOnlyList<MarcacaoAgendaDto>> ListarAsync(DateOnly desde, DateOnly ate, string? pesquisa, int? profissionalId, CancellationToken ct)
    {
        if (ate < desde || ate.DayNumber - desde.DayNumber > 92) throw new RegraNegocioException("Escolha um período até 3 meses.");
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var q = db.Marcacoes.AsNoTracking().Where(m => m.InicioUtc >= inicio && m.InicioUtc < fim);
        if (profissionalId is int p) q = q.Where(m => m.Servicos.Any(s => s.ProfissionalId == p));
        if (!string.IsNullOrWhiteSpace(pesquisa))
        {
            var texto = pesquisa.Trim();
            var tel = ServicoClientes.NormalizarTelefone(texto);
            q = q.Where(m => m.NomeCliente.Contains(texto) || (tel != null && m.Telefone!.Contains(tel)));
        }
        return await q.OrderBy(m => m.InicioUtc).ThenBy(m => m.Id).Take(MaximoLista).Select(Projeccao).ToListAsync(ct);
    }

    /// <summary>Visitas e marcações de um cliente, da mais recente para a mais antiga.</summary>
    public async Task<IReadOnlyList<MarcacaoAgendaDto>> DoClienteAsync(int clienteId, CancellationToken ct) =>
        await db.Marcacoes.AsNoTracking().Where(m => m.ClienteId == clienteId).OrderByDescending(m => m.InicioUtc).Take(100).Select(Projeccao).ToListAsync(ct);

    public async Task<MarcacaoAgendaDto> ObterAsync(int id) =>
        await db.Marcacoes.AsNoTracking().Where(m => m.Id == id).Select(Projeccao).FirstOrDefaultAsync() ?? throw new NaoEncontradoException("Marcação não encontrada.");

    public async Task<(MarcacaoAgendaDto Marcacao, bool Criada)> CriarAsync(GuardarMarcacao dados, string? chaveIdempotencia)
    {
        var chave = ServicoPedidos.ValidarChave(chaveIdempotencia);
        await using var transacao = await db.Database.BeginTransactionAsync();
        await BloquearAgendaAsync(db);
        if (await db.Marcacoes.Where(m => m.IdempotencyKey == chave).Select(m => (int?)m.Id).FirstOrDefaultAsync() is int existente)
            return (await ObterAsync(existente), false);
        var marcacao = new Marcacao { IdempotencyKey = chave };
        await AplicarAsync(marcacao, dados);
        db.Marcacoes.Add(marcacao);
        await db.SaveChangesAsync();
        auditoria.Registar("marcacao.criar", "Marcacao", marcacao.Id, Resumo(marcacao, dados.ForaHorario));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return (await ObterAsync(marcacao.Id), true);
    }

    /// <summary>Altera ou remarca (outra hora, profissional ou serviços). Só antes de o cliente chegar.</summary>
    public async Task<MarcacaoAgendaDto> EditarAsync(int id, GuardarMarcacao dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        await BloquearAgendaAsync(db);
        var marcacao = await db.Marcacoes.Include(m => m.Servicos).FirstOrDefaultAsync(m => m.Id == id) ?? throw new NaoEncontradoException("Marcação não encontrada.");
        db.VerificarVersao(marcacao, dados.RowVersion);
        if (marcacao.Estado is not (EstadoMarcacao.Pendente or EstadoMarcacao.Confirmada))
            throw new RegraNegocioException("Só se alteram marcações pendentes ou confirmadas.");
        var antes = marcacao.InicioUtc;
        db.MarcacoesServicos.RemoveRange(marcacao.Servicos);
        await AplicarAsync(marcacao, dados);
        // Mudar só os serviços também tem de fazer avançar a versão da marcação.
        marcacao.AlteradoEmUtc = Agora;
        auditoria.Registar(antes == marcacao.InicioUtc ? "marcacao.editar" : "marcacao.remarcar", "Marcacao", id,
            new { De = antes, Para = marcacao.InicioUtc, Dados = Resumo(marcacao, dados.ForaHorario) });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return await ObterAsync(id);
    }

    public async Task<MarcacaoAgendaDto> AlterarEstadoAsync(int id, AlterarEstadoMarcacao dados)
    {
        var marcacao = await db.Marcacoes.FindAsync(id) ?? throw new NaoEncontradoException("Marcação não encontrada.");
        db.VerificarVersao(marcacao, dados.RowVersion);
        if (!Transicoes.TryGetValue(marcacao.Estado, out var permitidos) || !permitidos.Contains(dados.Estado))
            throw new RegraNegocioException($"Não é possível passar de {marcacao.Estado} para {dados.Estado}.");
        if (dados.Estado == EstadoMarcacao.Faltou && marcacao.InicioUtc > Agora)
            throw new RegraNegocioException("A hora da marcação ainda não chegou. Se o cliente desistiu, cancele-a.");
        if (dados.Estado == EstadoMarcacao.Cancelada)
        {
            if (string.IsNullOrWhiteSpace(dados.Motivo) || dados.Motivo.Trim().Length < 3)
                throw new RegraNegocioException("Indique o motivo do cancelamento.");
            marcacao.MotivoCancelamento = dados.Motivo.Trim();
        }
        var anterior = marcacao.Estado;
        marcacao.Estado = dados.Estado;
        if (dados.Estado == EstadoMarcacao.Chegada) marcacao.ChegouEmUtc = Agora;
        auditoria.Registar("marcacao.estado", "Marcacao", id, new { De = anterior.ToString(), Para = dados.Estado.ToString(), Motivo = marcacao.MotivoCancelamento });
        await db.SaveChangesAsync();
        await notificador.MesasAlteradasAsync();
        return await ObterAsync(id);
    }

    /// <summary>
    /// O cliente chegou: abre a conta no POS com o cliente e os serviços lançados, no lugar do primeiro serviço (ou ao balcão, sem lugares).
    /// Os preços são os de agora, calculados pelo POS. Repetir o pedido devolve a mesma conta.
    /// </summary>
    public async Task<MarcacaoAgendaDto> AbrirContaAsync(int id, AbrirContaMarcacao dados)
    {
        if (!actual.TemPermissao(Permissoes.PosUsar)) throw new AcessoNegadoException("Não tem permissão para abrir contas no POS.");
        var marcacao = await db.Marcacoes.Include(m => m.Servicos).ThenInclude(s => s.Profissional).Include(m => m.Pedido)
            .FirstOrDefaultAsync(m => m.Id == id) ?? throw new NaoEncontradoException("Marcação não encontrada.");
        if (marcacao.Pedido is { Estado: not (EstadoPedido.Cancelado or EstadoPedido.Descartado) })
            return await ObterAsync(id);
        if (marcacao.Estado is not (EstadoMarcacao.Pendente or EstadoMarcacao.Confirmada or EstadoMarcacao.Chegada))
            throw new RegraNegocioException("Esta marcação já não pode abrir conta.");
        // Verifica já a versão: a conta é aberta antes de gravar a marcação.
        db.VerificarVersao(marcacao, dados.RowVersion);
        if (!marcacao.RowVersion.SequenceEqual(dados.RowVersion!))
            throw new ConflitoException("A marcação foi alterada por outra pessoa. Actualize e tente novamente.");

        var servicos = marcacao.Servicos.OrderBy(s => s.Ordem).ToList();
        var lugar = servicos[0].MesaId;
        int? responsavel = servicos[0].Profissional.FuncionarioId is int f && await db.Funcionarios.AnyAsync(x => x.Id == f && x.Activo) ? f : null;
        var (pedido, _) = await pedidos.CriarAsync(new NovoPedido(lugar is null ? TipoPedido.Balcao : TipoPedido.Mesa, lugar, marcacao.ClienteId, responsavel, 1, null, null,
                $"Marcação n.º {marcacao.Id} · {marcacao.NomeCliente}", ConfirmarMesaReservada: true, [.. servicos.Select(s => new NovoItem(s.ProdutoId, 1, null))],
                NomeEntrega: marcacao.NomeCliente, TerminalId: dados.TerminalId),
            $"marcacao-{marcacao.Id:000000}-{marcacao.PedidoId ?? 0}");

        var linhas = await db.PedidoItens.Where(i => i.PedidoId == pedido.Id && !i.Cancelado).OrderBy(i => i.Id).Select(i => new { i.Id, i.ProdutoId }).ToListAsync();
        foreach (var s in servicos)
        {
            var linha = linhas.FirstOrDefault(l => l.ProdutoId == s.ProdutoId);
            s.PedidoItemId = linha?.Id;
            if (linha is not null) linhas.Remove(linha);
        }
        marcacao.PedidoId = pedido.Id;
        marcacao.ChegouEmUtc ??= Agora;
        marcacao.Estado = EstadoMarcacao.Chegada;
        auditoria.Registar("marcacao.conta", "Marcacao", id, new { Pedido = pedido.Numero, pedido.Total });
        await db.SaveChangesAsync();
        await notificador.MesasAlteradasAsync();
        return await ObterAsync(id);
    }

    /// <summary>Horas de início em que todos os serviços cabem nesse dia, de 15 em 15 minutos.</summary>
    public async Task<IReadOnlyList<VagaDto>> VagasAsync(ProcurarVagas dados)
    {
        var fuso = await config.FusoAsync();
        var servicos = await PrepararAsync(dados.Servicos);
        DateTime Utc(TimeSpan hora) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dados.Dia.ToDateTime(TimeOnly.MinValue) + hora, DateTimeKind.Unspecified), fuso);
        var (motor, profissionais) = await MotorAsync(Utc(TimeSpan.Zero), Utc(TimeSpan.FromHours(24)), dados.IgnorarMarcacaoId ?? 0, fuso);
        var horarios = profissionais.SelectMany(p => p.Horarios).Where(h => h.DiaSemana == (int)dados.Dia.DayOfWeek).ToList();
        var vagas = new List<VagaDto>();
        if (horarios.Count == 0) return vagas;
        for (var hora = horarios.Min(h => h.Inicio).ToTimeSpan(); hora < horarios.Max(h => h.Fim).ToTimeSpan(); hora += TimeSpan.FromMinutes(PassoVagasMinutos))
        {
            var inicio = Utc(hora);
            if (inicio < Agora || motor.Tentar(servicos, inicio) is not { } atribuidos) continue;
            vagas.Add(new VagaDto(inicio, atribuidos[^1].FimUtc, [.. atribuidos.Select(a => a.Profissional.Nome).Distinct()]));
        }
        return vagas;
    }

    // ---------------- Auxiliares ----------------

    /// <summary>Uma gravação da agenda de cada vez (até ao fim da transacção): duas pessoas nunca marcam a mesma hora.</summary>
    internal static async Task BloquearAgendaAsync(IAppDbContext db) =>
        await db.Database.ExecuteSqlRawAsync(
            "DECLARE @r int; EXEC @r = sp_getapplock @Resource = 'lamgest-agenda', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; "
            + "IF @r < 0 THROW 50001, 'Agenda ocupada por outra gravação.', 1;");

    private async Task AplicarAsync(Marcacao marcacao, GuardarMarcacao dados)
    {
        var inicio = DateTime.SpecifyKind(dados.InicioUtc, DateTimeKind.Utc);
        // Editar sem mudar a hora é sempre possível; marcar ou remarcar para o passado não.
        if (inicio != marcacao.InicioUtc && inicio < Agora.AddMinutes(-15))
            throw new RegraNegocioException("A data e hora da marcação já passaram.");
        if (dados.ClienteId is int c && !await db.Clientes.AnyAsync(x => x.Id == c && x.Activo))
            throw new RegraNegocioException("Cliente inexistente ou inactivo.");

        var fuso = await config.FusoAsync();
        var servicos = await PrepararAsync(dados.Servicos);
        var fim = inicio.AddMinutes(servicos.Sum(s => s.Minutos));
        var dia = TimeZoneInfo.ConvertTimeFromUtc(inicio, fuso).Date;
        DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso);
        var fimDia = Utc(dia.AddDays(1));
        if (await Reservas.ServicoReservas.Sobrepostas(db, inicio, fim).Where(r => r.Ambito == AmbitoReserva.Estabelecimento).Select(r => r.NomeCliente).FirstOrDefaultAsync() is { } reservante)
            throw new ConflitoException($"Todo o estabelecimento está reservado nesse horário ({reservante}).");
        var (motor, _) = await MotorAsync(Utc(dia), fim > fimDia ? fim : fimDia, marcacao.Id, fuso);
        var atribuidos = motor.Atribuir(servicos, inicio, dados.ForaHorario);

        marcacao.ClienteId = dados.ClienteId;
        marcacao.NomeCliente = dados.NomeCliente.Trim();
        marcacao.Telefone = ServicoClientes.NormalizarTelefone(dados.Telefone);
        marcacao.Observacoes = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim();
        marcacao.InicioUtc = inicio;
        marcacao.FimUtc = fim;
        marcacao.Servicos = [.. atribuidos.Select((a, n) => new MarcacaoServico
        {
            Ordem = n, ProdutoId = a.Servico.ProdutoId, NomeServico = a.Servico.Produto.Nome, PrecoPrevisto = a.Servico.Produto.PrecoVenda,
            ProfissionalId = a.Profissional.Id, ProfissionalEscolhido = a.Escolhido, MesaId = a.LugarId, InicioUtc = a.InicioUtc, FimUtc = a.FimUtc,
        })];
    }

    private async Task<List<ServicoAMarcar>> PrepararAsync(IReadOnlyList<ServicoPedido> escolhidos)
    {
        var ids = escolhidos.Select(p => p.ProdutoId).Distinct().ToList();
        var servicos = await db.ServicosAgenda.AsNoTracking().Include(s => s.Produto).Include(s => s.Lugares)
            .Where(s => ids.Contains(s.ProdutoId) && s.Activo && s.Produto.Activo).ToDictionaryAsync(s => s.ProdutoId);
        return [.. escolhidos.Select(p => servicos.TryGetValue(p.ProdutoId, out var s)
            ? new ServicoAMarcar(s, p.DuracaoMinutos ?? s.DuracaoMinutos, p.ProfissionalId, p.LugarId)
            : throw new RegraNegocioException("Serviço inexistente ou retirado da agenda."))];
    }

    private async Task<(MotorAgenda Motor, List<Profissional> Profissionais)> MotorAsync(DateTime desde, DateTime ate, int ignorarId, TimeZoneInfo fuso)
    {
        var profissionais = await db.Profissionais.AsNoTracking().Include(p => p.Servicos).Include(p => p.Horarios).Where(p => p.Activo).ToListAsync();
        var lugares = await ServicoPreparacaoAgenda.Lugares(db).ToListAsync();
        var ocupacoes = await db.MarcacoesServicos.AsNoTracking()
            .Where(s => s.MarcacaoId != ignorarId && s.InicioUtc < ate && s.FimUtc > desde
                && s.Marcacao.Estado != EstadoMarcacao.Cancelada && s.Marcacao.Estado != EstadoMarcacao.Faltou)
            .Select(s => new Ocupacao(s.ProfissionalId, s.MesaId, s.InicioUtc, s.FimUtc, s.Marcacao.NomeCliente, false)).ToListAsync();
        ocupacoes.AddRange(await db.BloqueiosAgenda.AsNoTracking().Where(b => !b.Anulado && b.InicioUtc < ate && b.FimUtc > desde)
            .Select(b => new Ocupacao(b.ProfissionalId, null, b.InicioUtc, b.FimUtc, b.Motivo ?? "ausência", true)).ToListAsync());
        // Reservas de mesa feitas antes de a zona passar a ser de serviços: o lugar continua prometido a esse cliente.
        var limite = desde.AddHours(-12);
        ocupacoes.AddRange(await db.Reservas.AsNoTracking()
            .Where(r => r.MesaId != null && r.Mesa!.Zona.Tipo == TipoZona.Servicos && r.InicioUtc >= limite && r.InicioUtc < ate
                && (r.Estado == EstadoReserva.Pendente || r.Estado == EstadoReserva.Confirmada || r.Estado == EstadoReserva.Chegada))
            .Select(r => new Ocupacao(null, r.MesaId, r.InicioUtc, r.InicioUtc.AddMinutes(r.DuracaoMinutos), r.NomeCliente, false)).ToListAsync());
        // Todo o estabelecimento reservado: ninguém atende marcações nesse período.
        foreach (var r in await Reservas.ServicoReservas.Sobrepostas(db, desde, ate).Where(r => r.Ambito == AmbitoReserva.Estabelecimento)
                     .Select(r => new { r.NomeCliente, r.InicioUtc, r.DuracaoMinutos }).ToListAsync())
            ocupacoes.AddRange(profissionais.Select(p => new Ocupacao(p.Id, null, r.InicioUtc, r.InicioUtc.AddMinutes(r.DuracaoMinutos), $"estabelecimento reservado por {r.NomeCliente}", true)));
        return (new MotorAgenda(profissionais, lugares, ocupacoes, fuso), profissionais);
    }

    private static object Resumo(Marcacao m, bool foraHorario) => new
    {
        m.InicioUtc, m.ClienteId, ForaHorario = foraHorario,
        Servicos = m.Servicos.Select(s => new { s.NomeServico, s.ProfissionalId, s.MesaId }).ToList(),
    };
}
