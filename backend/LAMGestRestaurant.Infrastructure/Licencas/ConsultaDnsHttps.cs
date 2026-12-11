using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Application.Licencas;
using Microsoft.Extensions.Logging;

namespace LAMGestRestaurant.Infrastructure.Licencas;

/// <summary>
/// Registos TXT por DNS sobre HTTPS (Cloudflare e, se falhar, Google): funciona mesmo quando o DNS do router não responde ou bloqueia, e a
/// resposta não pode ser trocada pelo caminho. Sem resposta de nenhum: null (o estado guardado mantém-se).
/// </summary>
public partial class ConsultaDnsHttps(HttpClient http, ILogger<ConsultaDnsHttps> log) : IConsultaDns
{
    private static readonly string[] Servidores = ["https://cloudflare-dns.com/dns-query", "https://dns.google/resolve"];
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);
    private const int Nxdomain = 3, Txt = 16;

    public async Task<IReadOnlyList<string>?> TxtAsync(string nome, CancellationToken ct)
    {
        foreach (var servidor in Servidores)
        {
            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(Espera);
                using var pedido = new HttpRequestMessage(HttpMethod.Get, $"{servidor}?name={Uri.EscapeDataString(nome)}&type=TXT");
                pedido.Headers.Accept.ParseAdd("application/dns-json");
                using var resposta = await http.SendAsync(pedido, limite.Token);
                if (!resposta.IsSuccessStatusCode)
                    continue;
                using var json = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(limite.Token), cancellationToken: limite.Token);
                if (Ler(json.RootElement) is { } registos)
                    return registos;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
            {
                log.LogDebug(ex, "DNS sobre HTTPS: {Servidor} não respondeu", servidor);
            }
        }
        return null;
    }

    /// <summary>Resposta JSON do DNS sobre HTTPS: os TXT (vazio se o nome não existe), ou null se o servidor deu erro.</summary>
    public static IReadOnlyList<string>? Ler(JsonElement raiz)
    {
        var estado = raiz.GetProperty("Status").GetInt32();
        if (estado == Nxdomain)
            return [];
        if (estado != 0)
            return null;
        if (!raiz.TryGetProperty("Answer", out var respostas) || respostas.ValueKind != JsonValueKind.Array)
            return [];
        return [.. respostas.EnumerateArray()
            .Where(r => r.TryGetProperty("type", out var t) && t.GetInt32() == Txt && r.TryGetProperty("data", out _))
            .Select(r => JuntarTxt(r.GetProperty("data").GetString() ?? ""))];
    }

    /// <summary>Um TXT longo vem em várias partes entre aspas («"abc" "def"»): junta-as. Sem aspas, fica como está.</summary>
    public static string JuntarTxt(string data)
    {
        var partes = Partes().Matches(data);
        if (partes.Count == 0)
            return data.Trim();
        var texto = new StringBuilder();
        foreach (Match p in partes)
            texto.Append(Regex.Unescape(p.Groups[1].Value));
        return texto.ToString();
    }

    [GeneratedRegex("\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex Partes();
}
