using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Clientes;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Pessoal;
using LAMGestRestaurant.Domain.Sala;
using LAMGestRestaurant.Domain.Vendas;

namespace LAMGestRestaurant.Domain.Agenda;

/// <summary>Produto que se vende por marcação (corte, massagem…): duração e, se for preciso, os lugares onde se faz.</summary>
public class ServicoAgenda : EntidadeAuditavel, IDesactivavel
{
    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;
    public int DuracaoMinutos { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Lugares (mesas das zonas de serviços) onde se faz; vazio = em qualquer um.</summary>
    public List<ServicoAgendaLugar> Lugares { get; set; } = [];
}

public class ServicoAgendaLugar : Entidade
{
    public int ServicoAgendaId { get; set; }
    public int MesaId { get; set; }
}

/// <summary>Quem atende na agenda. Pode estar ligado a um funcionário (fica então como responsável na conta).</summary>
public class Profissional : EntidadeAuditavel, IDesactivavel, IConcorrente
{
    public string Nome { get; set; } = string.Empty;
    public int? FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public int Ordem { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Serviços que faz; vazio = todos.</summary>
    public List<ProfissionalServico> Servicos { get; set; } = [];
    public List<HorarioProfissional> Horarios { get; set; } = [];
    public byte[] RowVersion { get; set; } = [];
}

public class ProfissionalServico : Entidade
{
    public int ProfissionalId { get; set; }
    public int ServicoAgendaId { get; set; }
}

/// <summary>Horário de um dia da semana (0 = domingo … 6 = sábado, hora local), com uma pausa opcional. Dia sem registo = folga.</summary>
public class HorarioProfissional : Entidade
{
    public int ProfissionalId { get; set; }
    public int DiaSemana { get; set; }
    public TimeOnly Inicio { get; set; }
    public TimeOnly Fim { get; set; }
    public TimeOnly? PausaInicio { get; set; }
    public TimeOnly? PausaFim { get; set; }
}

/// <summary>Período em que o profissional não atende (férias, folga, formação). Não se apaga: anula-se.</summary>
public class BloqueioAgenda : EntidadeAuditavel
{
    public int ProfissionalId { get; set; }
    public Profissional Profissional { get; set; } = null!;
    public DateTime InicioUtc { get; set; }
    public DateTime FimUtc { get; set; }
    public string? Motivo { get; set; }
    public bool Anulado { get; set; }
}

/// <summary>Marcação de um cliente: um ou mais serviços seguidos, cada um com o seu profissional e lugar.</summary>
public class Marcacao : EntidadeAuditavel, IConcorrente
{
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    /// <summary>Nome e telefone ficam na marcação para clientes sem ficha.</summary>
    public string NomeCliente { get; set; } = string.Empty;
    public string? Telefone { get; set; }
    public DateTime InicioUtc { get; set; }
    public DateTime FimUtc { get; set; }
    public EstadoMarcacao Estado { get; set; } = EstadoMarcacao.Pendente;
    public DateTime? ChegouEmUtc { get; set; }
    public string? Observacoes { get; set; }
    public string? MotivoCancelamento { get; set; }
    /// <summary>Conta aberta no POS para esta marcação.</summary>
    public int? PedidoId { get; set; }
    public Pedido? Pedido { get; set; }
    public string? IdempotencyKey { get; set; }
    public List<MarcacaoServico> Servicos { get; set; } = [];
    public byte[] RowVersion { get; set; } = [];
}

public class MarcacaoServico : Entidade
{
    public int MarcacaoId { get; set; }
    public Marcacao Marcacao { get; set; } = null!;
    public int Ordem { get; set; }
    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;
    /// <summary>Nome e preço no momento da marcação (o preço a cobrar é calculado ao abrir a conta).</summary>
    public string NomeServico { get; set; } = string.Empty;
    public decimal PrecoPrevisto { get; set; }
    public int ProfissionalId { get; set; }
    public Profissional Profissional { get; set; } = null!;
    /// <summary>O cliente pediu este profissional; falso = foi atribuído o que estava livre.</summary>
    public bool ProfissionalEscolhido { get; set; }
    public int? MesaId { get; set; }
    public Mesa? Mesa { get; set; }
    public DateTime InicioUtc { get; set; }
    public DateTime FimUtc { get; set; }
    /// <summary>Linha da conta do POS (a receita do serviço vem dela).</summary>
    public int? PedidoItemId { get; set; }
    public PedidoItem? PedidoItem { get; set; }
}
