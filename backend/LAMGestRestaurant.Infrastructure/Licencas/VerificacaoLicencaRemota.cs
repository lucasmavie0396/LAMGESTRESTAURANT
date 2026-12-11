using LAMGestRestaurant.Application.Licencas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LAMGestRestaurant.Infrastructure.Licencas;

/// <summary>
/// De hora a hora (a primeira um minuto depois do arranque), consulta pela internet se a LAM Company suspendeu ou reactivou este cliente.
/// Sem internet não muda nada: fica o último estado recebido.
/// </summary>
public sealed class VerificacaoLicencaRemota(IServiceScopeFactory ambitos, ILogger<VerificacaoLicencaRemota> log) : BackgroundService
{
    public static readonly TimeSpan Primeira = TimeSpan.FromMinutes(1), Intervalo = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(Primeira, ct);
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var ambito = ambitos.CreateScope();
                    var r = await ambito.ServiceProvider.GetRequiredService<ServicoLicenca>().VerificarRemotoAsync(ct);
                    if (r.Estado.Estado == EstadoLicenca.Suspensa)
                        log.LogWarning("Licença suspensa pela LAM Company: {Mensagem}", r.Mensagem);
                    else if (r.Consultado)
                        log.LogDebug("Licença verificada pela internet: {Mensagem}", r.Mensagem);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Não foi possível verificar a licença pela internet");
                }
                await Task.Delay(Intervalo, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
