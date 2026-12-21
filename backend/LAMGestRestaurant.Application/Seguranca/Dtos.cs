using System.ComponentModel.DataAnnotations;

namespace LAMGestRestaurant.Application.Seguranca;

public record UtilizadorResumo(
    int Id,
    string NomeUtilizador,
    string NomeCompleto,
    bool Activo,
    bool DeveAlterarPalavraPasse,
    DateTime? BloqueadoAteUtc,
    DateTime? UltimoLoginUtc,
    IReadOnlyList<string> Perfis,
    bool TemPin = false,
    bool EcraTactil = false,
    /// <summary>Postos onde aparece e pode entrar; vazio = todos.</summary>
    IReadOnlyList<int>? Postos = null,
    /// <summary>Pelo acesso remoto só consulta.</summary>
    bool SoConsultaRemoto = false,
    /// <summary>Tem o código do telemóvel activo para entrar de fora.</summary>
    bool CodigoTelemovel = false);

/// <summary>
/// Administrador: Pin novo (ou null para manter o actual), se aparece no ecrã táctil, ou Retirar o código
/// (deixa de poder entrar com código e sai do ecrã táctil).
/// </summary>
public record DefinirPin([StringLength(20, ErrorMessage = "O código tem de ter 4 a 6 algarismos.")] string? Pin, bool EcraTactil, bool Retirar = false);

/// <summary>O próprio utilizador muda o seu código (confirma com a palavra-passe).</summary>
public record AlterarMeuPin(
    [Required(ErrorMessage = "Indique a palavra-passe actual.")] string PalavraPasseActual,
    [Required(ErrorMessage = "Indique o novo código.")][StringLength(20, ErrorMessage = "O código tem de ter 4 a 6 algarismos.")] string NovoPin);

/// <summary>Botão do ecrã de entrada táctil (só o nome; não revela perfis nem o nome de utilizador). Algarismos: ao último, o ecrã entra logo (null = não se sabe).</summary>
public record UtilizadorTactil(int Id, string Nome, int? Algarismos = null);

public record LoginPin(int UtilizadorId, [Required(ErrorMessage = "Indique o código.")][StringLength(20, ErrorMessage = "O código tem de ter 4 a 6 algarismos.")] string Pin, int? TerminalId = null);

/// <summary>Utilizador na escolha de quem aparece num posto.</summary>
public record UtilizadorDoPosto(int Id, string Nome, IReadOnlyList<string> Perfis, bool Aparece, bool TodosOsPostos);

public record DefinirUtilizadoresPosto([Required] IReadOnlyList<int> Utilizadores);

public record CriarUtilizador(
    [Required(ErrorMessage = "Indique o nome de utilizador.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "O nome de utilizador deve ter entre 3 e 50 caracteres.")]
    [RegularExpression(@"^[a-zA-Z0-9._@-]+$", ErrorMessage = "Use apenas letras, algarismos e . _ - @ (sem espaços).")]
    string NomeUtilizador,
    [Required(ErrorMessage = "Indique o nome completo.")]
    [StringLength(200, ErrorMessage = "O nome completo não pode exceder 200 caracteres.")]
    string NomeCompleto,
    [Required(ErrorMessage = "Indique uma palavra-passe temporária.")]
    string PalavraPasseTemporaria,
    [MinLength(1, ErrorMessage = "Seleccione pelo menos um perfil.")]
    IReadOnlyList<string> Perfis,
    IReadOnlyList<int>? Postos = null,
    bool SoConsultaRemoto = false);

public record EditarUtilizador(
    [Required(ErrorMessage = "Indique o nome completo.")]
    [StringLength(200, ErrorMessage = "O nome completo não pode exceder 200 caracteres.")]
    string NomeCompleto,
    [MinLength(1, ErrorMessage = "Seleccione pelo menos um perfil.")]
    IReadOnlyList<string> Perfis,
    /// <summary>Postos onde aparece (vazio = todos; null = não mexe).</summary>
    IReadOnlyList<int>? Postos = null,
    /// <summary>Pelo acesso remoto só consulta (null = não mexe).</summary>
    bool? SoConsultaRemoto = null);

public record ReporPalavraPasse(
    [Required(ErrorMessage = "Indique a nova palavra-passe temporária.")]
    string NovaPalavraPasse);

public record PerfilResumo(
    int Id,
    string Nome,
    string? Descricao,
    bool Sistema,
    int NumeroUtilizadores,
    IReadOnlyList<string> Permissoes);

public record GuardarPerfil(
    [Required(ErrorMessage = "Indique o nome do perfil.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 50 caracteres.")]
    string Nome,
    [StringLength(500)]
    string? Descricao,
    IReadOnlyList<string> Permissoes);

public record PermissaoInfo(string Codigo, string Modulo, string Descricao);
