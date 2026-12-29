using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using LAMGestRestaurant.Application.Caixa;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>
/// APK da app de venda (Android) servida pelo próprio servidor: os telemóveis e tablets no Wi-Fi do restaurante descarregam-na
/// pelo QR de Configurações → Postos, sem WhatsApp nem internet. O Setup põe-na em <c>android\LAMGest-Venda.apk</c> da instalação.
/// </summary>
public static class AppVenda
{
    public const string NomeFicheiro = "LAMGest-Venda.apk";
    public const string Rota = "/api/app-venda/" + NomeFicheiro;
    public const string TipoConteudo = "application/vnd.android.package-archive";

    /// <summary><c>AppVenda:Ficheiro</c> (testes) ou a pasta android junto do programa.</summary>
    public static string Ficheiro(IConfiguration c) =>
        c["AppVenda:Ficheiro"] is { Length: > 0 } f ? f : Path.Combine(AppContext.BaseDirectory, "android", NomeFicheiro);
}

/// <summary>
/// Versão da APK do servidor, lida do ficheiro que a compilação lhe põe dentro (<c>assets/lamgest-app.json</c>), e a impressão SHA-256
/// que o tablet confirma depois de a descarregar. Só se volta a ler quando o ficheiro muda.
/// </summary>
public sealed class LeitorAppVenda(IConfiguration configuracao, ILogger<LeitorAppVenda> registo) : IAppVenda
{
    private sealed record Dados(string? Versao, int Codigo, bool ChaveFixa);

    private readonly Lock tranca = new();
    private (string Caminho, long Tamanho, DateTime Escrita)? lido;
    private VersaoAppVenda? versao;

    public VersaoAppVenda? Actual()
    {
        var ficheiro = new FileInfo(AppVenda.Ficheiro(configuracao));
        if (!ficheiro.Exists)
            return null;
        var marca = (ficheiro.FullName, ficheiro.Length, ficheiro.LastWriteTimeUtc);
        lock (tranca)
        {
            if (lido == marca)
                return versao;
            versao = null;
            try
            {
                versao = Ler(ficheiro);
                lido = marca;
            }
            catch (IOException e)
            {
                registo.LogWarning(e, "Não foi possível ler a app de venda {Ficheiro}", ficheiro.FullName); // em uso (o Setup a copiar): tenta-se na próxima
            }
            return versao;
        }
    }

    private static VersaoAppVenda? Ler(FileInfo ficheiro)
    {
        using var conteudo = ficheiro.OpenRead();
        Dados? dados;
        try
        {
            using var zip = new ZipArchive(conteudo, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.GetEntry("assets/lamgest-app.json") is not { } entrada)
                return null;
            using var json = entrada.Open();
            dados = JsonSerializer.Deserialize<Dados>(json, JsonSerializerOptions.Web);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            return null;
        }
        if (dados?.Versao is not { Length: > 0 and <= 30 } v)
            return null;
        conteudo.Position = 0;
        return new VersaoAppVenda(v, dados.Codigo, dados.ChaveFixa, ficheiro.Length, Convert.ToHexStringLower(SHA256.HashData(conteudo)));
    }
}

/// <summary>Descarga da APK. Sem sessão: o telemóvel ainda não tem utilizador (e a APK não tem segredos).</summary>
[ApiController]
[Route("api/app-venda")]
[AllowAnonymous]
public class AppVendaController(IConfiguration configuracao) : ControllerBase
{
    [HttpGet(AppVenda.NomeFicheiro)]
    [HttpHead(AppVenda.NomeFicheiro)]
    public IActionResult Descarregar()
    {
        var ficheiro = AppVenda.Ficheiro(configuracao);
        if (!System.IO.File.Exists(ficheiro))
            return NotFound();
        Response.Headers.CacheControl = "no-cache";
        return PhysicalFile(Path.GetFullPath(ficheiro), AppVenda.TipoConteudo, AppVenda.NomeFicheiro, enableRangeProcessing: true);
    }
}
