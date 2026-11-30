using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Pessoal;

/// <summary>Funcionário (garçom, cozinheiro, estafeta...). Pode ou não ter conta de utilizador.</summary>
public class Funcionario : EntidadeAuditavel, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    public FuncaoFuncionario Funcao { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    /// <summary>Dado pessoal: visível apenas com a permissão funcionarios.dados-pessoais.</summary>
    public string? DocumentoIdentificacao { get; set; }
    public DateOnly? DataAdmissao { get; set; }
    public int? UtilizadorId { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Número (ID) com que o funcionário está registado no leitor de impressão digital. Único quando preenchido.</summary>
    public string? NumeroLeitor { get; set; }
    /// <summary>Minutos de tolerância na entrada antes de contar atraso.</summary>
    public int ToleranciaMinutos { get; set; } = 10;
}

public class CategoriaDespesa : Entidade, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}

public class Despesa : EntidadeAuditavel, IConcorrente
{
    public int CategoriaDespesaId { get; set; }
    public CategoriaDespesa CategoriaDespesa { get; set; } = null!;
    public DateTime DataUtc { get; set; }
    public decimal Valor { get; set; }
    public string Descricao { get; set; } = string.Empty;
    public int MetodoPagamentoId { get; set; }
    public MetodoPagamento MetodoPagamento { get; set; } = null!;
    /// <summary>Número de factura/recibo do fornecedor da despesa.</summary>
    public string? Referencia { get; set; }
    /// <summary>Preenchido quando a despesa foi paga com dinheiro da caixa.</summary>
    public int? SessaoCaixaId { get; set; }
    public SessaoCaixa? SessaoCaixa { get; set; }
    public EstadoDespesa Estado { get; set; } = EstadoDespesa.Confirmada;
    public DateTime? AnuladaEmUtc { get; set; }
    public int? AnuladaPorId { get; set; }
    public string? MotivoAnulacao { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// Leitor de impressão digital (assiduidade), identificado pelo número de série. Um leitor novo que contacte o servidor fica
/// registado inactivo: só depois de activado nas configurações as suas marcações contam. A impressão digital fica no leitor.
/// </summary>
public class LeitorAssiduidade : Entidade
{
    public string NumeroSerie { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public bool Activo { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public DateTime? UltimoContactoUtc { get; set; }
    public string? EnderecoIp { get; set; }
}

public enum OrigemMarcacao { Leitor, Importacao, Manual }

/// <summary>
/// Marcação de ponto (entrada ou saída: a primeira do dia é a entrada, a última a saída). Nunca se apaga: anula-se com motivo.
/// Uma marcação do leitor sem funcionário com esse número fica guardada e passa a contar quando o número for atribuído.
/// </summary>
public class MarcacaoAssiduidade : Entidade
{
    public string NumeroLeitor { get; set; } = string.Empty;
    public int? FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public DateTime DataUtc { get; set; }
    public int? LeitorAssiduidadeId { get; set; }
    public LeitorAssiduidade? Leitor { get; set; }
    public OrigemMarcacao Origem { get; set; }
    /// <summary>Marcação manual: porquê (ex.: esqueceu-se de marcar) e quem a registou.</summary>
    public string? Motivo { get; set; }
    public int? UtilizadorId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public bool Anulada { get; set; }
    public DateTime? AnuladaEmUtc { get; set; }
    public int? AnuladaPorId { get; set; }
    public string? MotivoAnulacao { get; set; }
}

/// <summary>Horário de um dia da semana (0 = segunda … 6 = domingo). Saída menor que a entrada = turno que passa a meia-noite.</summary>
public class HorarioFuncionario : Entidade
{
    public int FuncionarioId { get; set; }
    public int DiaSemana { get; set; }
    public TimeOnly Entrada { get; set; }
    public TimeOnly Saida { get; set; }
    public int IntervaloMinutos { get; set; }
}

public enum TipoJustificacao { Doenca, Ferias, Folga, Outro }

/// <summary>Justificação de uma ausência num dia (deixa de contar como falta). Nunca se apaga: anula-se.</summary>
public class JustificacaoAusencia : Entidade
{
    public int FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public DateOnly Data { get; set; }
    public TipoJustificacao Tipo { get; set; }
    public string? Motivo { get; set; }
    public int UtilizadorId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public bool Anulada { get; set; }
}
