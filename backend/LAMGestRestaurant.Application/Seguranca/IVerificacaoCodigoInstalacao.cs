namespace LAMGestRestaurant.Application.Seguranca;

/// <summary>
/// Confirma o código de instalação (recuperar o administrador, retirar a licença, desbloquear o relógio). O código é igual em todos os clientes: quem chama tem
/// de garantir que o pedido vem do próprio servidor. 5 códigos errados, em qualquer das operações, bloqueiam-nas 15 minutos.
/// </summary>
public interface IVerificacaoCodigoInstalacao
{
    /// <summary>Recusa (403) com o código errado ou durante o bloqueio; o erro fica na auditoria com <paramref name="accaoErrado"/>.</summary>
    Task ConfirmarAsync(string codigo, string accaoErrado, CancellationToken ct = default);
}
