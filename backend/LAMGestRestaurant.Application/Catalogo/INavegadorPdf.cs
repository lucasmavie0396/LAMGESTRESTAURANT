namespace LAMGestRestaurant.Application.Catalogo;

/// <summary>
/// Navegador sem janela no servidor que abre uma página do próprio LAMGest e a guarda em PDF (o tamanho da folha vem do
/// <c>@page</c> da página). Falhas que o utilizador deve ver são <see cref="Comum.RegraNegocioException"/>.
/// </summary>
public interface INavegadorPdf
{
    Task<byte[]> ImprimirAsync(Uri endereco, CancellationToken ct);
}
