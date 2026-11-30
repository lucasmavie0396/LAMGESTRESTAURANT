using System.Security.Cryptography;
using LAMGestRestaurant.Application.Pessoal;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LAMGestRestaurant.Infrastructure.Assiduidade;

/// <summary>
/// Lê de x em x minutos as marcações dos leitores activos pela rede (Assiduidade:MinutosLeitura, por omissão 2;
/// Assiduidade:LeituraAutomatica = false desliga). Um leitor desligado fica com o erro no ecrã e não atrasa os outros.
/// </summary>
public sealed class LeituraLeitoresRede(IServiceScopeFactory ambitos, IConfiguration configuracao, ILogger<LeituraLeitoresRede> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!configuracao.GetValue("Assiduidade:LeituraAutomatica", true)) return;
        var intervalo = TimeSpan.FromMinutes(Math.Clamp(configuracao.GetValue("Assiduidade:MinutosLeitura", 2), 1, 60));
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct); // deixa o servidor arrancar
            using var relogio = new PeriodicTimer(intervalo);
            do
            {
                try
                {
                    using var ambito = ambitos.CreateScope();
                    var novas = await ambito.ServiceProvider.GetRequiredService<ServicoAssiduidade>().LerTodosLeitoresRedeAsync(ct);
                    if (novas > 0) log.LogInformation("Assiduidade: {Novas} marcação(ões) nova(s) lida(s) dos leitores pela rede", novas);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Assiduidade: falhou a leitura automática dos leitores pela rede");
                }
            }
            while (await relogio.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // o serviço está a parar
        }
    }
}

/// <summary>Cifra com a protecção de dados do ASP.NET Core (as chaves ficam em DataProtection:Pasta no servidor).</summary>
public sealed class CifraSegredos(IDataProtectionProvider provider) : ICifraSegredos
{
    private readonly IDataProtector protector = provider.CreateProtector("LAMGest.Segredos.v1");

    public string Cifrar(string texto) => protector.Protect(texto);

    public string? Decifrar(string cifrado)
    {
        try { return protector.Unprotect(cifrado); }
        catch (CryptographicException) { return null; }
    }
}
