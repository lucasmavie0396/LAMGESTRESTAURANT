using Serilog;

namespace LAMGestRestaurant.Api;

/// <summary>
/// Preparação da base de dados quando a aplicação corre como serviço do Windows. O serviço tem de dizer ao Windows que
/// arrancou em menos de 30 segundos; depois de reiniciar o servidor o SQL Server pode levar minutos a aceitar ligações.
/// Se a preparação esperasse por ele, o Windows parava o serviço por tempo esgotado e não o voltava a arrancar (as acções
/// de recuperação só valem para quedas depois do arranque). Por isso o serviço arranca logo e prepara a base em segundo
/// plano, tentando de novo até o SQL Server responder.
/// </summary>
public static class PreparacaoBaseDados
{
    /// <summary>Intervalo entre tentativas enquanto o SQL Server não responde.</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(10);

    /// <summary>Tenta até a preparação correr bem (ou a aplicação parar). Devolve o número de tentativas feitas.</summary>
    public static async Task<int> TentarAteConseguirAsync(Func<CancellationToken, Task<bool>> preparar, TimeSpan intervalo, CancellationToken ct)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            if (await preparar(ct))
            {
                if (tentativa > 1)
                    Log.Information("Base de dados preparada à {Tentativa}.ª tentativa.", tentativa);
                return tentativa;
            }
            if (tentativa == 1)
                Log.Warning("A base de dados ainda não responde (o SQL Server pode estar a arrancar). Nova tentativa de {Segundos} em {Segundos} segundos.",
                    intervalo.TotalSeconds, intervalo.TotalSeconds);
            try
            {
                await Task.Delay(intervalo, ct);
            }
            catch (OperationCanceledException)
            {
                return tentativa;
            }
        }
    }
}
