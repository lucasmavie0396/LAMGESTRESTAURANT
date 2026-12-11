using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Licenciamento;

namespace LAMGest.GeradorLicencas;

/// <summary>
/// Conta Cloudflare da LAM Company onde ficam os links dos restaurantes (ficheiro cloudflare.json na pasta de dados).
/// O token da API fica cifrado pelo Windows para este utilizador (DPAPI), nunca em claro. <see cref="Porta"/>: porta HTTP do
/// LAMGest nos servidores dos restaurantes (para onde o túnel leva os pedidos).
/// </summary>
public sealed record ContaCloudflare(string Dominio, string ContaId, string TokenCifrado, int Porta = ContaCloudflare.PortaPadrao)
{
    public const int PortaPadrao = 8080;
    private const string Ficheiro = "cloudflare.json";
    private static readonly byte[] Entropia = "LAMGest.Licencas.Cloudflare"u8.ToArray();

    public static ContaCloudflare Criar(string dominio, string contaId, string tokenApi, int porta)
    {
        dominio = dominio.Trim().TrimEnd('.').ToLowerInvariant();
        contaId = contaId.Trim().ToLowerInvariant();
        tokenApi = tokenApi.Trim();
        if (!Regex.IsMatch(dominio, @"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$"))
            throw new ArgumentException("Domínio inválido (ex.: lamgest.co.mz).");
        if (!Regex.IsMatch(contaId, "^[0-9a-f]{32}$"))
            throw new ArgumentException("O ID da conta tem 32 caracteres (painel da Cloudflare → a sua conta → «Account ID»).");
        if (tokenApi.Length < 20 || tokenApi.Any(char.IsWhiteSpace))
            throw new ArgumentException("Cole o token da API inteiro (painel da Cloudflare → My Profile → API Tokens).");
        if (porta is < 1 or > 65535)
            throw new ArgumentException("Porta inválida.");
        return new ContaCloudflare(dominio, contaId, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(tokenApi), Entropia,
            DataProtectionScope.CurrentUser)), porta);
    }

    public string TokenApi() => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(TokenCifrado), Entropia, DataProtectionScope.CurrentUser));

    public static ContaCloudflare? Ler(string pasta)
    {
        var f = Path.Combine(pasta, Ficheiro);
        return File.Exists(f) ? JsonSerializer.Deserialize<ContaCloudflare>(File.ReadAllText(f)) : null;
    }

    public void Gravar(string pasta)
    {
        Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(pasta, Ficheiro), JsonSerializer.Serialize(this));
    }

    /// <summary>Subdomínio sugerido a partir do nome comercial (sem acentos; letras, algarismos e hífenes).</summary>
    public static string Sugerir(string nome)
    {
        var semAcentos = string.Concat(nome.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        var s = Regex.Replace(semAcentos.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return s.Length > 63 ? s[..63].TrimEnd('-') : s;
    }

    /// <summary>Só letras minúsculas, algarismos e hífenes (não no início nem no fim), até 63 caracteres.</summary>
    public static string ValidarSubdominio(string subdominio)
    {
        subdominio = subdominio.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(subdominio, "^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$"))
            throw new ArgumentException("Subdomínio inválido: só letras, algarismos e hífenes (ex.: omeurestaurante).");
        return subdominio;
    }
}

/// <summary>Túnel de um restaurante: o Id na Cloudflare, o endereço e o token que o servidor do restaurante usa para se ligar.</summary>
public sealed record TunelRestaurante(string TunelId, string Endereco, string Token);

/// <summary>
/// API da Cloudflare (v4) para os túneis dos restaurantes. O token da API precisa de: Conta → Cloudflare Tunnel (editar) e
/// Zona → DNS (editar) no domínio. Cada restaurante tem um túnel «lamgest-&lt;NUIT&gt;» configurado no painel (sem ficheiros no
/// restaurante) que leva o endereço ao LAMGest em http://localhost:&lt;porta&gt;, e um registo DNS (CNAME) para o túnel.
/// </summary>
public sealed class ApiCloudflare(HttpClient http, ContaCloudflare conta, string tokenApi)
{
    public const string Raiz = "https://api.cloudflare.com/client/v4/";

    public static ApiCloudflare Para(ContaCloudflare conta) =>
        new(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, conta, conta.TokenApi());

    private string Conta => $"accounts/{conta.ContaId}";

    /// <summary>Confirma que o token chega à conta e ao domínio (usado ao guardar a configuração).</summary>
    public async Task VerificarAsync(CancellationToken ct = default)
    {
        await ZonaAsync(ct);
        await PedirAsync(HttpMethod.Get, $"{Conta}/cfd_tunnel?per_page=1", null, ct);
    }

    /// <summary>
    /// Cria (ou reaproveita, se já existir com o mesmo nome) o túnel do restaurante, aponta-o para o LAMGest e cria o endereço no DNS.
    /// Pode repetir-se sem estragar nada (ex.: depois de uma falha de rede a meio).
    /// </summary>
    public async Task<TunelRestaurante> CriarAsync(string nomeTunel, string subdominio, CancellationToken ct = default)
    {
        var endereco = $"{ContaCloudflare.ValidarSubdominio(subdominio)}.{conta.Dominio}";
        var zona = await ZonaAsync(ct);

        var existentes = await PedirAsync(HttpMethod.Get, $"{Conta}/cfd_tunnel?is_deleted=false&name={Uri.EscapeDataString(nomeTunel)}", null, ct);
        var tunelId = existentes.AsArray().Select(t => t?["id"]?.GetValue<string>()).FirstOrDefault(id => id is not null)
            ?? (await PedirAsync(HttpMethod.Post, $"{Conta}/cfd_tunnel", new JsonObject { ["name"] = nomeTunel, ["config_src"] = "cloudflare" }, ct))["id"]!.GetValue<string>();

        await PedirAsync(HttpMethod.Put, $"{Conta}/cfd_tunnel/{tunelId}/configurations", new JsonObject
        {
            ["config"] = new JsonObject
            {
                ["ingress"] = new JsonArray(
                    new JsonObject { ["hostname"] = endereco, ["service"] = $"http://localhost:{conta.Porta}" },
                    new JsonObject { ["service"] = "http_status:404" }),
            },
        }, ct);

        var registo = new JsonObject
        {
            ["type"] = "CNAME", ["name"] = endereco, ["content"] = $"{tunelId}.cfargotunnel.com", ["proxied"] = true,
            ["comment"] = $"LAMGest: túnel {nomeTunel}",
        };
        var dns = await PedirAsync(HttpMethod.Get, $"zones/{zona}/dns_records?name={Uri.EscapeDataString(endereco)}", null, ct);
        if (dns.AsArray().FirstOrDefault() is { } actual)
        {
            var tipo = actual["type"]?.GetValue<string>();
            var conteudo = actual["content"]?.GetValue<string>() ?? "";
            if (tipo != "CNAME" || !conteudo.EndsWith(".cfargotunnel.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"O endereço {endereco} já existe no DNS com outro destino ({tipo} {conteudo}). Escolha outro subdomínio.");
            await PedirAsync(HttpMethod.Put, $"zones/{zona}/dns_records/{actual["id"]!.GetValue<string>()}", registo, ct);
        }
        else
            await PedirAsync(HttpMethod.Post, $"zones/{zona}/dns_records", registo, ct);

        return new TunelRestaurante(tunelId, endereco, await TokenAsync(tunelId, ct));
    }

    /// <summary>Token do túnel (para voltar a enviar o código ao restaurante; não fica guardado no gerador).</summary>
    public async Task<string> TokenAsync(string tunelId, CancellationToken ct = default) =>
        (await PedirAsync(HttpMethod.Get, $"{Conta}/cfd_tunnel/{tunelId}/token", null, ct)).GetValue<string>();

    /// <summary>Apaga o endereço do DNS e o túnel (o link deixa de funcionar e o token antigo deixa de servir).</summary>
    public async Task ApagarAsync(string tunelId, string endereco, CancellationToken ct = default)
    {
        var zona = await ZonaAsync(ct);
        var dns = await PedirAsync(HttpMethod.Get, $"zones/{zona}/dns_records?name={Uri.EscapeDataString(endereco)}", null, ct);
        foreach (var r in dns.AsArray())
            if (r?["content"]?.GetValue<string>() is { } destino && destino.StartsWith(tunelId, StringComparison.OrdinalIgnoreCase))
                await PedirAsync(HttpMethod.Delete, $"zones/{zona}/dns_records/{r["id"]!.GetValue<string>()}", null, ct);
        await PedirAsync(HttpMethod.Delete, $"{Conta}/cfd_tunnel/{tunelId}/connections", null, ct, ignorarNaoEncontrado: true);
        await PedirAsync(HttpMethod.Delete, $"{Conta}/cfd_tunnel/{tunelId}", null, ct, ignorarNaoEncontrado: true);
    }

    /// <summary>
    /// Publica o estado do cliente (texto assinado «LAMGESTS1.…») no registo TXT do nome dele (ver FormatoLicenca.NomeRegistoEstado).
    /// Substitui o anterior; o sistema do cliente lê-o de hora a hora ou com «Verificar agora». Precisa só de «Zone · DNS · Edit».
    /// </summary>
    public async Task PublicarEstadoAsync(string nuit, string texto, CancellationToken ct = default)
    {
        var nome = FormatoLicenca.NomeRegistoEstado(nuit, conta.Dominio);
        var zona = await ZonaAsync(ct);
        var registo = new JsonObject
        {
            ["type"] = "TXT", ["name"] = nome, ["content"] = texto, ["ttl"] = 60, ["comment"] = "LAMGest: estado do cliente (suspensão)",
        };
        var existentes = await PedirAsync(HttpMethod.Get, $"zones/{zona}/dns_records?type=TXT&name={Uri.EscapeDataString(nome)}", null, ct);
        var ids = existentes.AsArray().Select(r => r?["id"]?.GetValue<string>()).OfType<string>().ToList();
        if (ids.Count == 0)
            await PedirAsync(HttpMethod.Post, $"zones/{zona}/dns_records", registo, ct);
        else
        {
            await PedirAsync(HttpMethod.Put, $"zones/{zona}/dns_records/{ids[0]}", registo, ct);
            foreach (var id in ids.Skip(1))
                await PedirAsync(HttpMethod.Delete, $"zones/{zona}/dns_records/{id}", null, ct, ignorarNaoEncontrado: true);
        }
    }

    private async Task<string> ZonaAsync(CancellationToken ct)
    {
        var zonas = await PedirAsync(HttpMethod.Get, $"zones?name={Uri.EscapeDataString(conta.Dominio)}", null, ct);
        return zonas.AsArray().Select(z => z?["id"]?.GetValue<string>()).FirstOrDefault(id => id is not null)
            ?? throw new InvalidOperationException($"O domínio {conta.Dominio} não está nesta conta Cloudflare (ou o token não tem acesso a ele).");
    }

    /// <summary>Pedido à API: devolve o «result» ou lança um erro com a mensagem da Cloudflare.</summary>
    private async Task<JsonNode> PedirAsync(HttpMethod metodo, string caminho, JsonNode? corpo, CancellationToken ct, bool ignorarNaoEncontrado = false)
    {
        using var pedido = new HttpRequestMessage(metodo, Raiz + caminho);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenApi);
        if (corpo is not null)
            pedido.Content = JsonContent.Create(corpo);
        using var resposta = await http.SendAsync(pedido, ct);
        if (ignorarNaoEncontrado && resposta.StatusCode == HttpStatusCode.NotFound)
            return new JsonObject();
        JsonNode? json = null;
        try { json = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct)); }
        catch (JsonException) { }
        if (resposta.IsSuccessStatusCode && json?["success"]?.GetValue<bool>() == true)
            return json["result"] ?? new JsonObject();
        var erros = json?["errors"]?.AsArray().Select(e => $"{e?["message"]} ({e?["code"]})").ToList() ?? [];
        var detalhe = erros.Count > 0 ? string.Join("; ", erros) : $"HTTP {(int)resposta.StatusCode}";
        throw new InvalidOperationException(resposta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            ? $"A Cloudflare recusou o token da API (confirme as permissões: Cloudflare Tunnel e DNS). {detalhe}"
            : $"Cloudflare: {detalhe}");
    }
}
