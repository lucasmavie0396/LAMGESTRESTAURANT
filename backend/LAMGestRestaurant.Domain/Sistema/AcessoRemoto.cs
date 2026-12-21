using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Sistema;

/// <summary>
/// Entrada de um utilizador pelo acesso remoto: o código do telemóvel (app de autenticação) e se de fora só consulta.
/// Sem registo: sem código activo e com as permissões normais do acesso remoto.
/// </summary>
public class UtilizadorRemoto : Entidade
{
    public int UtilizadorId { get; set; }
    /// <summary>Segredo do código do telemóvel, cifrado. Null = código não activo.</summary>
    public string? SegredoCifrado { get; set; }
    /// <summary>Segredo já mostrado mas ainda não confirmado com um código (o activo continua a valer até lá).</summary>
    public string? SegredoPorConfirmar { get; set; }
    public DateTime? CodigoActivoDesdeUtc { get; set; }
    /// <summary>Último intervalo de 30 segundos aceite: um código usado não serve outra vez.</summary>
    public long UltimoPasso { get; set; }
    /// <summary>Códigos de reserva por usar (hash, separados por vírgulas): cada um serve uma vez, se o telemóvel se perder.</summary>
    public string? CodigosReserva { get; set; }
    /// <summary>De fora só consulta: nenhuma gravação.</summary>
    public bool SoConsulta { get; set; }
}

/// <summary>Aparelho (navegador) por onde um utilizador já entrou de fora. A primeira entrada em cada aparelho avisa o administrador.</summary>
public class AparelhoRemoto : Entidade
{
    public int UtilizadorId { get; set; }
    /// <summary>Hash do identificador guardado no navegador (cookie).</summary>
    public string TokenHash { get; set; } = string.Empty;
    /// <summary>Navegador e sistema, ex.: «Chrome em Android».</summary>
    public string Descricao { get; set; } = string.Empty;
    public string? EnderecoIp { get; set; }
    public DateTime PrimeiraEntradaUtc { get; set; }
    public DateTime UltimaEntradaUtc { get; set; }
    /// <summary>Quando um administrador confirmou que conhece o aparelho; null = aviso por ver.</summary>
    public DateTime? VistoEmUtc { get; set; }
}
