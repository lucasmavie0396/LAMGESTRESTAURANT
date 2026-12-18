using System.Diagnostics;
using LAMGestRestaurant.Api;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.AspNetCore.Hosting;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Depois de reiniciar o servidor o SQL Server pode levar minutos a responder. O serviço tem de arrancar logo (o Windows só
/// espera 30 segundos) e preparar a base quando ela responder.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ArranqueSemBaseDadosTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Como_servico_arranca_logo_mesmo_com_o_SQL_Server_a_nao_responder()
    {
        // Endereço que não responde: cada tentativa de ligação só desiste ao fim de 20 segundos.
        await using var semBase = app.WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Default", "Server=tcp:10.255.255.1,1433;Database=Nenhuma;Integrated Security=true;Connect Timeout=20;TrustServerCertificate=true")
            .UseSetting("Arranque:BaseDadosEmSegundoPlano", "true"));
        var relogio = Stopwatch.StartNew();
        using var http = semBase.CreateClient();
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(10), $"Arrancou em {relogio.Elapsed.TotalSeconds:0} s");
    }

    [Fact]
    public async Task Tenta_de_novo_ate_a_base_responder_e_para_quando_a_aplicacao_para()
    {
        var respostas = new Queue<bool>([false, false, true]);
        Assert.Equal(3, await PreparacaoBaseDados.TentarAteConseguirAsync(_ => Task.FromResult(respostas.Dequeue()), TimeSpan.FromMilliseconds(10), CancellationToken.None));

        using var parar = new CancellationTokenSource();
        var tentativas = 0;
        var aCorrer = PreparacaoBaseDados.TentarAteConseguirAsync(_ => { if (++tentativas == 2) parar.Cancel(); return Task.FromResult(false); },
            TimeSpan.FromMilliseconds(10), parar.Token);
        Assert.Equal(2, await aCorrer.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
