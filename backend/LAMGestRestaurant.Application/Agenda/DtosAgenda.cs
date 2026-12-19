using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Application.Agenda;

// ---------- Preparação da agenda: lugares, serviços e profissionais ----------

public record LugarAgendaDto(int Id, string Nome, int ZonaId, string ZonaNome);

/// <summary><see cref="Lugares"/>: ids dos lugares onde se faz; vazio = em qualquer um.</summary>
public record ServicoAgendaDto(int Id, int ProdutoId, string Nome, string Categoria, decimal Preco, int DuracaoMinutos, bool Activo, IReadOnlyList<int> Lugares);

public record GuardarServicoAgenda(
    [Range(1, int.MaxValue, ErrorMessage = "Escolha o produto do serviço.")] int ProdutoId,
    [Range(5, 600, ErrorMessage = "A duração deve estar entre 5 minutos e 10 horas.")] int DuracaoMinutos,
    IReadOnlyList<int>? Lugares = null);

/// <summary>Horas no formato HH:mm. <see cref="DiaSemana"/>: 0 = domingo … 6 = sábado.</summary>
public record HorarioProfissionalDto(
    [Range(0, 6, ErrorMessage = "Dia da semana inválido.")] int DiaSemana,
    [RegularExpression(HorarioProfissionalDto.Hora, ErrorMessage = "Hora inválida (HH:mm).")] string Inicio,
    [RegularExpression(HorarioProfissionalDto.Hora, ErrorMessage = "Hora inválida (HH:mm).")] string Fim,
    [RegularExpression(HorarioProfissionalDto.Hora, ErrorMessage = "Hora inválida (HH:mm).")] string? PausaInicio = null,
    [RegularExpression(HorarioProfissionalDto.Hora, ErrorMessage = "Hora inválida (HH:mm).")] string? PausaFim = null)
{
    internal const string Hora = @"^([01]\d|2[0-3]):[0-5]\d$";
}

/// <summary><see cref="Servicos"/>: ids dos serviços da agenda que faz; vazio = todos.</summary>
public record ProfissionalDto(int Id, string Nome, int? FuncionarioId, int Ordem, bool Activo, IReadOnlyList<int> Servicos,
    IReadOnlyList<HorarioProfissionalDto> Horarios, byte[] RowVersion);

public record GuardarProfissional(
    [Required(ErrorMessage = "Indique o nome do profissional.")][StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string Nome,
    int? FuncionarioId,
    [Range(0, 999, ErrorMessage = "A ordem deve estar entre 0 e 999.")] int Ordem,
    IReadOnlyList<int>? Servicos,
    [Required(ErrorMessage = "Indique o horário do profissional.")] IReadOnlyList<HorarioProfissionalDto> Horarios,
    byte[]? RowVersion);

public record BloqueioAgendaDto(int Id, int ProfissionalId, string Profissional, DateTime InicioUtc, DateTime FimUtc, string? Motivo);

public record NovoBloqueioAgenda(
    [Range(1, int.MaxValue, ErrorMessage = "Escolha o profissional.")] int ProfissionalId,
    DateTime InicioUtc,
    DateTime FimUtc,
    [StringLength(1000)] string? Motivo);

// ---------- Marcações ----------

public record MarcacaoServicoDto(int Id, int ProdutoId, string Servico, decimal PrecoPrevisto, int ProfissionalId, string Profissional, bool ProfissionalEscolhido,
    int? LugarId, string? Lugar, DateTime InicioUtc, DateTime FimUtc);

/// <summary><see cref="Estado"/>: uma marcação com a conta já paga sai como Concluida.</summary>
public record MarcacaoAgendaDto(int Id, int? ClienteId, string NomeCliente, string? Telefone, DateTime InicioUtc, DateTime FimUtc, EstadoMarcacao Estado,
    string? Observacoes, string? MotivoCancelamento, decimal TotalPrevisto, int? PedidoId, string? PedidoNumero, EstadoPedido? PedidoEstado,
    IReadOnlyList<MarcacaoServicoDto> Servicos, byte[] RowVersion);

/// <summary>
/// Um serviço da marcação. Sem <see cref="ProfissionalId"/> ou <see cref="LugarId"/>, o servidor atribui quem e o que estiver livre.
/// <see cref="DuracaoMinutos"/> vazio = a duração normal do serviço.
/// </summary>
public record ServicoPedido(
    [Range(1, int.MaxValue, ErrorMessage = "Escolha o serviço.")] int ProdutoId,
    int? ProfissionalId = null,
    int? LugarId = null,
    [Range(5, 600, ErrorMessage = "A duração deve estar entre 5 minutos e 10 horas.")] int? DuracaoMinutos = null);

public record GuardarMarcacao(
    int? ClienteId,
    [Required(ErrorMessage = "Indique o nome do cliente.")][StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string NomeCliente,
    [RegularExpression(@"^\+?[0-9 ]{7,20}$", ErrorMessage = "Telefone inválido.")] string? Telefone,
    DateTime InicioUtc,
    [Required(ErrorMessage = "Escolha pelo menos um serviço.")]
    [MinLength(1, ErrorMessage = "Escolha pelo menos um serviço.")]
    [MaxLength(10, ErrorMessage = "Uma marcação tem no máximo 10 serviços.")] IReadOnlyList<ServicoPedido> Servicos,
    [StringLength(1000)] string? Observacoes,
    /// <summary>Marcar mesmo fora do horário ou na pausa do profissional (nunca por cima de outra marcação ou de uma ausência).</summary>
    bool ForaHorario = false,
    byte[]? RowVersion = null);

public record AlterarEstadoMarcacao(EstadoMarcacao Estado, [StringLength(1000)] string? Motivo, byte[]? RowVersion);

public record AbrirContaMarcacao(byte[]? RowVersion, int? TerminalId = null);

public record ProcurarVagas(
    DateOnly Dia,
    [Required(ErrorMessage = "Escolha pelo menos um serviço.")]
    [MinLength(1, ErrorMessage = "Escolha pelo menos um serviço.")]
    [MaxLength(10, ErrorMessage = "Uma marcação tem no máximo 10 serviços.")] IReadOnlyList<ServicoPedido> Servicos,
    /// <summary>Ao remarcar: a própria marcação não conta como ocupada.</summary>
    int? IgnorarMarcacaoId = null);

public record VagaDto(DateTime InicioUtc, DateTime FimUtc, IReadOnlyList<string> Profissionais);
