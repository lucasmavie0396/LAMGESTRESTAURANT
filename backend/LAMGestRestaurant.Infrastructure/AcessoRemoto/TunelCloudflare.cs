using System.Diagnostics;
using LAMGestRestaurant.Application.Sistema;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LAMGestRestaurant.Infrastructure.AcessoRemoto;

/// <summary>
/// Mantém o túnel do acesso remoto: com o acesso ligado, corre o cloudflared com o token guardado (e volta a arrancá-lo se parar);
/// desligado, pára-o. O estado (a ligar, ligado, erro) aparece em Configurações → Acesso remoto.
/// </summary>
public sealed class TunelCloudflare(IServiceScopeFactory ambitos, ConfigAcessoRemoto config, IProgramaTunel programa, ILogger<TunelCloudflare> log)
    : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(2), EsperaAposFalha = TimeSpan.FromSeconds(15);

    private IProcessoTunel? processo;
    private int versaoIniciada = -1;
    private DateTime proximaTentativaUtc = DateTime.MinValue;
    private volatile bool ligado;
    private volatile string? ultimoErro;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            using (var ambito = ambitos.CreateScope())
                await ambito.ServiceProvider.GetRequiredService<ServicoAcessoRemoto>().CarregarAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Não foi possível ler a configuração do acesso remoto");
        }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await VerificarAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Falha no túnel do acesso remoto");
                config.DefinirEstado(EstadoTunel.Erro, ex.Message);
            }
            await Task.Delay(Intervalo, ct);
        }
    }

    /// <summary>Uma volta: arranca, mantém ou pára o túnel conforme a configuração (público para os testes).</summary>
    public async Task VerificarAsync(CancellationToken ct)
    {
        if (!config.Activo)
        {
            Parar();
            config.DefinirEstado(EstadoTunel.Desligado, null);
            return;
        }
        if (processo is { Terminou: false } && versaoIniciada == config.Versao)
        {
            config.DefinirEstado(ligado ? EstadoTunel.Ligado : ultimoErro is null ? EstadoTunel.ALigar : EstadoTunel.Erro, ligado ? null : ultimoErro);
            return;
        }
        if (processo is { Terminou: true })
        {
            log.LogWarning("O túnel do acesso remoto parou: {Erro}", ultimoErro);
            Parar();
            config.DefinirEstado(EstadoTunel.Erro, ultimoErro ?? "O túnel parou. Vai tentar de novo.");
            proximaTentativaUtc = DateTime.UtcNow + EsperaAposFalha;
        }
        Parar(); // configuração nova: arranca de novo com o token guardado
        if (DateTime.UtcNow < proximaTentativaUtc)
            return;
        if (programa.Caminho() is not { } caminho)
        {
            config.DefinirEstado(EstadoTunel.SemPrograma, "O programa do túnel (cloudflared) não está instalado neste servidor.");
            return;
        }
        string? token;
        using (var ambito = ambitos.CreateScope())
            token = await ambito.ServiceProvider.GetRequiredService<ServicoAcessoRemoto>().TokenAsync(ct);
        if (token is null)
        {
            config.DefinirEstado(EstadoTunel.SemToken, "Cole de novo o token do túnel (não há token ou não foi possível lê-lo).");
            return;
        }
        ligado = false;
        ultimoErro = null;
        versaoIniciada = config.Versao;
        processo = programa.Iniciar(caminho, token, Linha);
        config.DefinirEstado(EstadoTunel.ALigar, null);
        log.LogInformation("Túnel do acesso remoto a arrancar para {Endereco}", config.Endereco);
    }

    /// <summary>Registo do cloudflared: «Registered tunnel connection» = ligado; linhas «ERR» = último erro.</summary>
    private void Linha(string linha)
    {
        if (linha.Contains("Registered tunnel connection", StringComparison.OrdinalIgnoreCase))
        {
            ligado = true;
            ultimoErro = null;
        }
        else if (linha.Contains(" ERR ", StringComparison.Ordinal))
        {
            var erro = linha[(linha.IndexOf(" ERR ", StringComparison.Ordinal) + 5)..].Trim();
            ultimoErro = erro.Length > 300 ? erro[..300] : erro;
        }
    }

    private void Parar()
    {
        if (processo is null)
            return;
        try
        {
            processo.Parar();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Não foi possível parar o túnel do acesso remoto");
        }
        processo.Dispose();
        processo = null;
        ligado = false;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        Parar();
    }
}

/// <summary>
/// cloudflared que vem com o LAMGest (pasta «cloudflared» da instalação, posto lá pelo Setup), o do instalador oficial da Cloudflare
/// (Program Files) ou o indicado em <c>AcessoRemoto:Cloudflared</c>.
/// Só pastas protegidas (o serviço não consegue escrever nelas): o servidor nunca descarrega nem corre um programa que ele próprio possa trocar.
/// </summary>
public sealed class ProgramaCloudflared(IConfiguration configuracao) : IProgramaTunel
{
    public string? Caminho()
    {
        if (configuracao["AcessoRemoto:Cloudflared"] is { Length: > 0 } indicado)
            return File.Exists(indicado) ? indicado : null;
        if (Path.Combine(AppContext.BaseDirectory, "cloudflared", "cloudflared.exe") is var proprio && File.Exists(proprio))
            return proprio;
        foreach (var pasta in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var raiz = Environment.GetFolderPath(pasta);
            if (raiz.Length > 0 && Path.Combine(raiz, "cloudflared", "cloudflared.exe") is var c && File.Exists(c))
                return c;
        }
        return null;
    }

    public IProcessoTunel Iniciar(string caminho, string token, Action<string> linha)
    {
        var info = new ProcessStartInfo(caminho)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "tunnel", "--no-autoupdate", "run" })
            info.ArgumentList.Add(a);
        info.Environment["TUNNEL_TOKEN"] = token; // fora da linha de comandos (que qualquer utilizador da máquina consegue ver)
        var p = new Process { StartInfo = info, EnableRaisingEvents = true };
        p.ErrorDataReceived += (_, e) => { if (e.Data is { } d) linha(d); };
        p.OutputDataReceived += (_, e) => { if (e.Data is { } d) linha(d); };
        if (!p.Start())
            throw new InvalidOperationException("Não foi possível arrancar o cloudflared.");
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        return new Processo(p);
    }

    private sealed class Processo(Process p) : IProcessoTunel
    {
        public bool Terminou => p.HasExited;

        public void Parar()
        {
            if (!p.HasExited)
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
        }

        public void Dispose() => p.Dispose();
    }
}
