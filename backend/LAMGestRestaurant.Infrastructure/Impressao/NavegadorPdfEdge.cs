using System.Diagnostics;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Comum;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace LAMGestRestaurant.Infrastructure.Impressao;

/// <summary>
/// PDF pelo Microsoft Edge sem janela (<c>--print-to-pdf</c>): desenha a página como o navegador do utilizador, com cores,
/// fotografias e texto seleccionável, sem depender da impressora predefinida do Windows (que pode ser a XPS). Cada PDF usa um
/// perfil temporário próprio, apagado no fim.
/// </summary>
public sealed class NavegadorPdfEdge(ILogger<NavegadorPdfEdge> log) : INavegadorPdf
{
    private static readonly TimeSpan TempoMaximo = TimeSpan.FromSeconds(90);
    private const string Alternativa = "Use «Imprimir» e escolha «Guardar como PDF» na impressora.";

    public async Task<byte[]> ImprimirAsync(Uri endereco, CancellationToken ct)
    {
        var edge = Localizar() ?? throw new RegraNegocioException($"O Microsoft Edge não está instalado neste servidor, por isso não é possível gerar o PDF. {Alternativa}");
        var pasta = Path.Combine(Path.GetTempPath(), "LAMGest-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var saida = Path.Combine(pasta, "pagina.pdf");
        try
        {
            var inicio = new ProcessStartInfo(edge)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (var a in new[]
            {
                "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
                "--disable-sync", "--no-pdf-header-footer",
                // O endereço é sempre o do próprio servidor (localhost), com o certificado do LAMGest.
                "--ignore-certificate-errors",
                // Dá tempo à página para ir buscar o menu antes de imprimir.
                "--virtual-time-budget=20000",
                $"--user-data-dir={Path.Combine(pasta, "perfil")}", $"--print-to-pdf={saida}", endereco.AbsoluteUri,
            })
                inicio.ArgumentList.Add(a);

            using var processo = Process.Start(inicio) ?? throw new RegraNegocioException($"Não foi possível abrir o Microsoft Edge neste servidor. {Alternativa}");
            var saidaPadrao = processo.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var erros = processo.StandardError.ReadToEndAsync(CancellationToken.None);
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TempoMaximo);
            try
            {
                await processo.WaitForExitAsync(limite.Token);
            }
            catch (OperationCanceledException)
            {
                try { processo.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                ct.ThrowIfCancellationRequested();
                throw new RegraNegocioException($"O PDF demorou demasiado a gerar. Tente outra vez ou {char.ToLowerInvariant(Alternativa[0])}{Alternativa[1..]}");
            }
            await saidaPadrao;
            var textoErros = await erros;
            if (!File.Exists(saida) || new FileInfo(saida).Length == 0)
            {
                log.LogWarning("O Edge não gerou o PDF de {Endereco} (código {Codigo}): {Erros}", endereco.AbsolutePath, processo.ExitCode,
                    textoErros.Length > 2000 ? textoErros[^2000..] : textoErros);
                throw new RegraNegocioException($"Não foi possível gerar o PDF neste servidor. {Alternativa}");
            }
            return await File.ReadAllBytesAsync(saida, ct);
        }
        finally
        {
            await ApagarAsync(pasta);
        }
    }

    /// <summary>O Edge pode demorar um instante a largar o perfil depois de sair.</summary>
    private async Task ApagarAsync(string pasta)
    {
        for (var tentativa = 1; tentativa <= 5; tentativa++)
        {
            try
            {
                if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tentativa == 5) log.LogWarning(e, "Pasta temporária do PDF por apagar: {Pasta}", pasta);
                else await Task.Delay(400);
            }
        }
    }

    private static string? Localizar()
    {
        if (!OperatingSystem.IsWindows()) return null;
        string[] caminhos =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
        ];
        if (caminhos.FirstOrDefault(File.Exists) is { } encontrado) return encontrado;
        return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe", "", null) is string registo && File.Exists(registo)
            ? registo : null;
    }
}
