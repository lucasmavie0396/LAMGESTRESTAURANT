using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Reservas;

public record ReservaDto(
    int Id,
    int? ClienteId,
    string NomeCliente,
    string? Telefone,
    DateTime InicioUtc,
    int DuracaoMinutos,
    int NumeroPessoas,
    int? MesaId,
    string? MesaNome,
    EstadoReserva Estado,
    string? Observacoes,
    string? MotivoCancelamento,
    byte[] RowVersion,
    AmbitoReserva Ambito = AmbitoReserva.Mesa,
    int? ZonaId = null,
    string? ZonaNome = null,
    string? Evento = null,
    decimal? ValorCombinado = null,
    /// <summary>Sinal recebido (menos o devolvido) e o que ainda está por usar.</summary>
    decimal SinalRecebido = 0,
    decimal SaldoSinal = 0,
    string? NumeroRecibo = null);

public record GuardarReserva(
    int? ClienteId,
    [Required(ErrorMessage = "Indique o nome do cliente.")][StringLength(200)] string NomeCliente,
    [RegularExpression(@"^\+?[0-9 ]{7,20}$", ErrorMessage = "Telefone inválido.")] string? Telefone,
    DateTime InicioUtc,
    [Range(15, 10080, ErrorMessage = "A reserva deve durar entre 15 minutos e 7 dias.")] int DuracaoMinutos,
    [Range(1, 5000, ErrorMessage = "Número de pessoas inválido.")] int NumeroPessoas,
    int? MesaId,
    [StringLength(1000)] string? Observacoes,
    byte[]? RowVersion,
    AmbitoReserva Ambito = AmbitoReserva.Mesa,
    int? ZonaId = null,
    [StringLength(200, ErrorMessage = "O evento tem no máximo 200 caracteres.")] string? Evento = null,
    [Range(typeof(decimal), "0", "100000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Valor combinado inválido.")]
    decimal? ValorCombinado = null,
    /// <summary>Só ao registar: sinal recebido agora (exige o cabeçalho Idempotency-Key e o caixa aberto).</summary>
    ReceberSinal? Sinal = null,
    /// <summary>Mais pessoas do que lugares na zona ou no estabelecimento: o utilizador confirmou.</summary>
    bool ConfirmarLotacao = false);

/// <summary><see cref="Sinal"/>: o que fazer ao sinal por usar (obrigatório ao cancelar ou concluir com sinal por usar).</summary>
public record AlterarEstadoReserva(EstadoReserva Estado, [StringLength(1000)] string? Motivo, byte[]? RowVersion, AcertarSinal? Sinal = null);

/// <summary>Reserva de zona ou de todo o estabelecimento que cobre uma mesa neste momento ou nas próximas horas.</summary>
public record ReservaDaMesa(int Id, string NomeCliente, AmbitoReserva Ambito, DateTime InicioUtc, DateTime FimUtc, /// <summary>Já começou ou começa dentro de 1 h: abrir a mesa pede confirmação.</summary>
    bool Confirmar);

/// <summary>
/// Reservas de uma mesa, de uma zona ou de todo o estabelecimento. Duas reservas activas (Pendente, Confirmada, Chegada) nunca disputam
/// o mesmo lugar à mesma hora: a zona ocupa as suas mesas e o estabelecimento ocupa tudo, também a agenda de marcações.
/// As reservas não alteram automaticamente o estado da mesa no mapa: ao chegar o cliente, a mesa é aberta no POS.
/// </summary>
public class ServicoReservas(IAppDbContext db, IAuditoria auditoria, ConfiguracoesSistema config, TimeProvider relogio, ServicoSinais sinais, INotificador notificador)
{
    private const int MaximoConflitosNaMensagem = 5;


    private static readonly EstadoReserva[] Activas = [EstadoReserva.Pendente, EstadoReserva.Confirmada, EstadoReserva.Chegada];

    private static readonly Dictionary<EstadoReserva, EstadoReserva[]> Transicoes = new()
    {
        [EstadoReserva.Pendente] = [EstadoReserva.Confirmada, EstadoReserva.Chegada, EstadoReserva.Cancelada],
        [EstadoReserva.Confirmada] = [EstadoReserva.Chegada, EstadoReserva.Cancelada],
        [EstadoReserva.Chegada] = [EstadoReserva.Concluida],
    };

    /// <summary>Reservas de um dia local (fuso configurado), opcionalmente filtradas.</summary>
    public async Task<IReadOnlyList<ReservaDto>> ListarAsync(DateOnly desde, DateOnly ate, EstadoReserva? estado, string? pesquisa, CancellationToken ct)
    {
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        // Uma zona ou o estabelecimento reservados por vários dias aparecem em todos eles.
        var q = db.Reservas.AsNoTracking().Where(r => r.InicioUtc < fim
            && (r.InicioUtc >= inicio || (r.Ambito != AmbitoReserva.Mesa && r.InicioUtc.AddMinutes(r.DuracaoMinutos) > inicio)));
        if (estado is { } e) q = q.Where(r => r.Estado == e);
        if (!string.IsNullOrWhiteSpace(pesquisa))
        {
            var p = pesquisa.Trim();
            var tel = ServicoClientes.NormalizarTelefone(p);
            q = q.Where(r => r.NomeCliente.Contains(p) || (tel != null && r.Telefone!.Contains(tel)));
        }
        return await Projectar(q.OrderBy(r => r.InicioUtc).ThenBy(r => r.Id)).ToListAsync(ct);
    }

    public async Task<ReservaDto> ObterAsync(int id) =>
        await Projectar(db.Reservas.AsNoTracking().Where(r => r.Id == id)).FirstOrDefaultAsync() ?? throw new NaoEncontradoException("Reserva não encontrada.");

    public async Task<(ReservaDto Reserva, bool Criada)> CriarAsync(GuardarReserva dados, string? chaveIdempotencia = null)
    {
        // Com sinal há dinheiro: o reenvio do mesmo pedido nunca o recebe duas vezes.
        var chave = dados.Sinal is null ? null : Vendas.ServicoPedidos.ValidarChave(chaveIdempotencia);
        await using var transacao = await db.Database.BeginTransactionAsync();
        await Agenda.ServicoMarcacoes.BloquearAgendaAsync(db);
        if (chave is not null && await db.MovimentosSinal.Where(m => m.IdempotencyKey == chave).Select(m => (int?)m.ReservaId).FirstOrDefaultAsync() is int feita)
            return (await ObterAsync(feita), false);
        if (dados.InicioUtc < relogio.GetUtcNow().UtcDateTime.AddMinutes(-15))
            throw new RegraNegocioException("A data e hora da reserva já passaram.");
        var reserva = new Reserva();
        await AplicarAsync(reserva, dados);
        db.Reservas.Add(reserva);
        await db.SaveChangesAsync();
        auditoria.Registar("reserva.criar", "Reserva", reserva.Id, Resumo(reserva));
        if (dados.Sinal is not null) await sinais.ReceberAsync(reserva, dados.Sinal, chave!);
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return (await ObterAsync(reserva.Id), true);
    }

    public async Task<ReservaDto> EditarAsync(int id, GuardarReserva dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        await Agenda.ServicoMarcacoes.BloquearAgendaAsync(db);
        var reserva = await db.Reservas.FindAsync(id) ?? throw new NaoEncontradoException("Reserva não encontrada.");
        db.VerificarVersao(reserva, dados.RowVersion);
        if (!Activas.Contains(reserva.Estado))
            throw new RegraNegocioException("Reservas concluídas ou canceladas não podem ser alteradas.");
        await AplicarAsync(reserva, dados);
        if (reserva.ValorCombinado is decimal combinado && await sinais.RecebidoAsync(id) is var recebido && recebido > combinado)
            throw new RegraNegocioException($"O valor combinado não pode ser menor do que o sinal já recebido ({recebido:N2}).");
        auditoria.Registar("reserva.editar", "Reserva", id, Resumo(reserva));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return await ObterAsync(id);
    }

    public async Task<ReservaDto> AlterarEstadoAsync(int id, AlterarEstadoReserva dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var reserva = await db.Reservas.FindAsync(id) ?? throw new NaoEncontradoException("Reserva não encontrada.");
        db.VerificarVersao(reserva, dados.RowVersion);
        if (!Transicoes.TryGetValue(reserva.Estado, out var permitidos) || !permitidos.Contains(dados.Estado))
            throw new RegraNegocioException($"Não é possível passar de {reserva.Estado} para {dados.Estado}.");
        if (dados.Estado == EstadoReserva.Cancelada)
        {
            if (string.IsNullOrWhiteSpace(dados.Motivo) || dados.Motivo.Trim().Length < 3)
                throw new RegraNegocioException("Indique o motivo do cancelamento.");
            reserva.MotivoCancelamento = dados.Motivo.Trim();
        }
        // O sinal que sobrou nunca fica esquecido: devolve-se ou fica para a casa, com motivo.
        if (reserva.SaldoSinal > 0 && dados.Estado is EstadoReserva.Cancelada or EstadoReserva.Concluida)
        {
            if (dados.Sinal is null)
                throw new RegraNegocioException($"A reserva tem {reserva.SaldoSinal:N2} de sinal por usar: escolha devolver ou reter.");
            await sinais.AcertarAsync(reserva, dados.Sinal, null);
        }
        var anterior = reserva.Estado;
        reserva.Estado = dados.Estado;
        auditoria.Registar("reserva.estado", "Reserva", id, new { De = anterior.ToString(), Para = dados.Estado.ToString(), Motivo = reserva.MotivoCancelamento });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return await ObterAsync(id);
    }

    private async Task AplicarAsync(Reserva reserva, GuardarReserva dados)
    {
        if (dados.ClienteId is int c && !await db.Clientes.AnyAsync(x => x.Id == c && x.Activo))
            throw new RegraNegocioException("Cliente inexistente ou inactivo.");
        var inicio = DateTime.SpecifyKind(dados.InicioUtc, DateTimeKind.Utc);
        var fim = inicio.AddMinutes(dados.DuracaoMinutos);
        var mesaId = dados.Ambito == AmbitoReserva.Mesa ? dados.MesaId : null;
        var zonaId = dados.Ambito == AmbitoReserva.Zona ? dados.ZonaId : null;
        string sujeito;
        if (dados.Ambito == AmbitoReserva.Zona)
        {
            var zona = await db.Zonas.FirstOrDefaultAsync(z => z.Id == zonaId && z.Activo && !z.Retirada) ?? throw new RegraNegocioException("Escolha a zona a reservar.");
            if (zona.Tipo == TipoZona.Servicos)
                throw new RegraNegocioException($"{zona.Nome} é uma zona de serviços. Use as Marcações.");
            await ValidarLotacaoAsync(dados, db.Mesas.Where(m => m.ZonaId == zona.Id), $"A zona {zona.Nome}");
            sujeito = $"A zona {zona.Nome}";
        }
        else if (dados.Ambito == AmbitoReserva.Estabelecimento)
        {
            await ValidarLotacaoAsync(dados, db.Mesas.Where(m => m.Zona.Tipo == TipoZona.Restaurante), "O estabelecimento");
            sujeito = "O estabelecimento";
        }
        else if (mesaId is not null)
        {
            var mesa = await db.Mesas.Include(m => m.Zona).FirstOrDefaultAsync(m => m.Id == mesaId && m.Activo) ?? throw new RegraNegocioException("Mesa inexistente ou inactiva.");
            if (mesa.Zona.Tipo == TipoZona.Servicos && reserva.MesaId != mesaId)
                throw new RegraNegocioException($"{mesa.Nome} é de uma zona de serviços. Use as Marcações.");
            if (dados.NumeroPessoas > mesa.Capacidade)
                throw new RegraNegocioException($"A mesa {mesa.Nome} só tem {mesa.Capacidade} lugares.");
            sujeito = $"A mesa {mesa.Nome}";
        }
        else sujeito = "O estabelecimento";

        var conflitos = await ConflitosAsync(reserva.Id, dados.Ambito, mesaId, zonaId, inicio, fim);
        if (conflitos.Count > 0)
            throw new ConflitoException($"{sujeito} já tem reservas nesse horário: {string.Join("; ", conflitos.Take(MaximoConflitosNaMensagem))}"
                + (conflitos.Count > MaximoConflitosNaMensagem ? $"; e mais {conflitos.Count - MaximoConflitosNaMensagem}." : "."));

        reserva.ClienteId = dados.ClienteId;
        reserva.NomeCliente = dados.NomeCliente.Trim();
        reserva.Telefone = ServicoClientes.NormalizarTelefone(dados.Telefone);
        reserva.InicioUtc = inicio;
        reserva.DuracaoMinutos = dados.DuracaoMinutos;
        reserva.NumeroPessoas = dados.NumeroPessoas;
        reserva.Ambito = dados.Ambito;
        reserva.MesaId = mesaId;
        reserva.ZonaId = zonaId;
        reserva.Evento = string.IsNullOrWhiteSpace(dados.Evento) ? null : dados.Evento.Trim();
        reserva.ValorCombinado = dados.ValorCombinado is decimal v && v > 0 ? decimal.Round(v, 2, MidpointRounding.AwayFromZero) : null;
        reserva.Observacoes = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim();
    }

    private static async Task ValidarLotacaoAsync(GuardarReserva dados, IQueryable<Mesa> mesas, string onde)
    {
        var lugares = await mesas.Where(m => m.Activo && !m.Retirada).SumAsync(m => m.Capacidade);
        if (dados.NumeroPessoas > lugares && !dados.ConfirmarLotacao)
            throw new RegraNegocioException($"{onde} só tem {lugares} lugares sentados para {dados.NumeroPessoas} pessoas. Confirme para reservar mesmo assim.");
    }

    /// <summary>Reservas (e, para todo o estabelecimento, marcações da agenda) que disputam o mesmo espaço nesse horário, já em texto.</summary>
    private async Task<List<string>> ConflitosAsync(int ignorarId, AmbitoReserva ambito, int? mesaId, int? zonaId, DateTime inicio, DateTime fim)
    {
        var q = Sobrepostas(db, inicio, fim).Where(r => r.Id != ignorarId);
        q = (ambito, mesaId) switch
        {
            (AmbitoReserva.Estabelecimento, _) => q,
            (AmbitoReserva.Zona, _) => q.Where(r => r.Ambito == AmbitoReserva.Estabelecimento || r.ZonaId == zonaId || (r.MesaId != null && r.Mesa!.ZonaId == zonaId)),
            (_, int m) => q.Where(r => r.Ambito == AmbitoReserva.Estabelecimento || r.MesaId == m || (r.ZonaId != null && db.Mesas.Any(x => x.Id == m && x.ZonaId == r.ZonaId))),
            // Sem mesa escolhida só interessa se a casa toda está reservada.
            _ => q.Where(r => r.Ambito == AmbitoReserva.Estabelecimento),
        };
        var fuso = await config.FusoAsync();
        string Quando(DateTime de, DateTime ate)
        {
            var (i, f) = (TimeZoneInfo.ConvertTimeFromUtc(de, fuso), TimeZoneInfo.ConvertTimeFromUtc(ate, fuso));
            return $"{i:dd/MM HH:mm} às {(i.Date == f.Date ? f.ToString("HH:mm") : f.ToString("dd/MM HH:mm"))}";
        }
        var reservas = await q.OrderBy(r => r.InicioUtc)
            .Select(r => new { r.NomeCliente, r.Ambito, r.InicioUtc, r.DuracaoMinutos, Mesa = r.Mesa != null ? r.Mesa.Nome : null, Zona = r.Zona != null ? r.Zona.Nome : null }).ToListAsync();
        var textos = reservas.Select(r => $"{r.NomeCliente} ({ServicoSinais.Local(r.Ambito, r.Mesa, r.Zona)}, {Quando(r.InicioUtc, r.InicioUtc.AddMinutes(r.DuracaoMinutos))})").ToList();
        if (ambito == AmbitoReserva.Estabelecimento)
            textos.AddRange((await db.Marcacoes.AsNoTracking()
                    .Where(m => m.InicioUtc < fim && m.FimUtc > inicio
                        && (m.Estado == EstadoMarcacao.Pendente || m.Estado == EstadoMarcacao.Confirmada || m.Estado == EstadoMarcacao.Chegada))
                    .OrderBy(m => m.InicioUtc).Select(m => new { m.NomeCliente, m.InicioUtc, m.FimUtc }).ToListAsync())
                .Select(m => $"{m.NomeCliente} (marcação, {Quando(m.InicioUtc, m.FimUtc)})"));
        return textos;
    }

    /// <summary>Reservas activas que ocupam parte do período.</summary>
    internal static IQueryable<Reserva> Sobrepostas(IAppDbContext db, DateTime inicio, DateTime fim) => db.Reservas.AsNoTracking()
        .Where(r => (r.Estado == EstadoReserva.Pendente || r.Estado == EstadoReserva.Confirmada || r.Estado == EstadoReserva.Chegada)
            && r.InicioUtc < fim && r.InicioUtc.AddMinutes(r.DuracaoMinutos) > inicio);

    /// <summary>
    /// Reservas de zona ou de todo o estabelecimento a decorrer ou que começam nas próximas 4 h: para mostrar nas mesas e para
    /// confirmar antes de abrir uma mesa coberta. A chave é a zona (null = todas as mesas).
    /// </summary>
    internal static async Task<IReadOnlyList<(int? ZonaId, ReservaDaMesa Reserva)>> CoberturasAsync(IAppDbContext db, DateTime agora, CancellationToken ct = default)
    {
        var lista = await Sobrepostas(db, agora, agora.AddHours(4)).Where(r => r.Ambito != AmbitoReserva.Mesa).OrderBy(r => r.InicioUtc)
            .Select(r => new { r.Id, r.NomeCliente, r.Ambito, r.ZonaId, r.InicioUtc, r.DuracaoMinutos }).ToListAsync(ct);
        return [.. lista.Select(r => (r.ZonaId, new ReservaDaMesa(r.Id, r.NomeCliente, r.Ambito, r.InicioUtc, r.InicioUtc.AddMinutes(r.DuracaoMinutos), r.InicioUtc <= agora.AddHours(1))))];
    }

    private static object Resumo(Reserva r) => new { r.InicioUtc, r.DuracaoMinutos, r.NumeroPessoas, Ambito = r.Ambito.ToString(), r.MesaId, r.ZonaId, r.Evento, r.ValorCombinado };

    private IQueryable<ReservaDto> Projectar(IQueryable<Reserva> q) => q.Select(r => new ReservaDto(
        r.Id, r.ClienteId, r.NomeCliente, r.Telefone, r.InicioUtc, r.DuracaoMinutos, r.NumeroPessoas, r.MesaId,
        r.Mesa != null ? r.Mesa.Nome : null, r.Estado, r.Observacoes, r.MotivoCancelamento, r.RowVersion,
        r.Ambito, r.ZonaId, r.Zona != null ? r.Zona.Nome : null, r.Evento, r.ValorCombinado,
        db.MovimentosSinal.Where(m => m.ReservaId == r.Id && (m.Tipo == TipoMovimentoSinal.Recebido || m.Tipo == TipoMovimentoSinal.Devolvido)).Sum(m => (decimal?)m.Valor) ?? 0m,
        r.SaldoSinal,
        db.MovimentosSinal.Where(m => m.ReservaId == r.Id && m.Numero != null).OrderByDescending(m => m.Id).Select(m => m.Numero).FirstOrDefault()));
}
