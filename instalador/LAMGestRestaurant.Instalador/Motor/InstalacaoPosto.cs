using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LAMGestRestaurant.Instalador.Motor;

public sealed record PostoServidor(int Numero, int TerminalId, string Nome);

public sealed record PaginaInicial(string Rotulo, string Caminho)
{
    public static readonly IReadOnlyList<PaginaInicial> Todas =
    [
        new("Início (painel)", ""),
        new("POS — vendas e caixa", "pos"),
        new("Cozinha (ecrã de preparação)", "cozinha"),
        new("Mesas", "mesas"),
        new("Delivery", "delivery"),
    ];

    public override string ToString() => Rotulo;
}

public sealed record OpcoesPosto(
    string Servidor,
    int Porta,
    int Numero,
    PaginaInicial Pagina,
    bool AtalhoAmbienteTrabalho,
    bool AbrirAoIniciar,
    bool EcraInteiro,
    /// <summary>Entrada com os botões dos utilizadores e o código (PIN) num teclado no ecrã.</summary>
    bool EntradaTactil = false,
    /// <summary>
    /// Recibos e talões impressos pelo posto saem directamente na impressora predefinida do Windows deste posto, sem a janela
    /// de impressão (o navegador abre com --kiosk-printing e um perfil próprio, para a opção valer mesmo com o navegador já aberto).
    /// </summary>
    bool ImpressaoDirecta = true,
    /// <summary>HTTPS do servidor (null = HTTP): os atalhos usam https://servidor:porta-https e o posto confia na autoridade local.</summary>
    HttpsServidor? Https = null);

/// <summary>Pastas onde os atalhos são criados (configuráveis para testes).</summary>
public sealed record PastasAtalhos(string AmbienteTrabalho, string MenuIniciar, string Arranque, string Dados)
{
    public static PastasAtalhos ParaTodosOsUtilizadores() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
        InstalacaoServidor.PastaDados);
}

/// <summary>
/// Posto de trabalho: não instala programas. Cria atalhos que abrem o servidor numa janela própria do navegador,
/// já com o número do posto (?posto=N) — a aplicação associa o computador ao terminal com esse número.
/// </summary>
public static class InstalacaoPosto
{
    public const string NomeAtalho = "LAMGest Restaurant.lnk";
    public const string NomeIcone = "lam.ico";

    /// <summary>Ícone com o logótipo LAM, embebido no instalador.</summary>
    public static Stream? AbrirIcone() => typeof(InstalacaoPosto).Assembly.GetManifestResourceStream(NomeIcone);

    /// <summary><paramref name="tactil"/>: com posto, indica sempre ao navegador se usa o ecrã de entrada táctil (1) ou não (0).</summary>
    public static Uri Endereco(string servidor, int porta, string caminho = "", int? posto = null, bool? tactil = null, bool https = false)
    {
        var anfitriao = servidor.Trim();
        if (anfitriao.Contains("://", StringComparison.Ordinal))
            anfitriao = new Uri(anfitriao).Host;
        var b = new UriBuilder(https ? "https" : "http", anfitriao, porta, "/" + caminho);
        if (posto is int n)
            b.Query = $"posto={n}" + (tactil is bool t ? $"&tactil={(t ? 1 : 0)}" : "");
        return b.Uri;
    }

    /// <summary>Endereço que o posto abre: em HTTPS quando o servidor o tem.</summary>
    public static Uri EnderecoPosto(OpcoesPosto o, string? caminho = null, bool comPosto = true) => o.Https is { } h
        ? Endereco(o.Servidor, h.Porta, caminho ?? o.Pagina.Caminho, comPosto ? o.Numero : null, comPosto ? o.EntradaTactil : null, https: true)
        : Endereco(o.Servidor, o.Porta, caminho ?? o.Pagina.Caminho, comPosto ? o.Numero : null, comPosto ? o.EntradaTactil : null);

    public static string? ValidarServidor(string servidor) =>
        string.IsNullOrWhiteSpace(servidor) || Uri.CheckHostName(servidor.Trim()) == UriHostNameType.Unknown
            ? "Indique o IP ou o nome do servidor (ex.: 192.168.1.10)."
            : null;

    /// <summary>Confirma que o servidor LAMGest responde e tem a base de dados ligada.</summary>
    public static async Task<string> TestarServidorAsync(string servidor, int porta, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        JsonElement saude;
        try
        {
            saude = await http.GetFromJsonAsync<JsonElement>(Endereco(servidor, porta, "api/saude"), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            throw new InvalidOperationException($"O servidor {servidor}:{porta} não respondeu. Confirme o IP, a porta, a firewall do servidor e que o serviço LAMGest está a correr.", ex);
        }
        if (!saude.TryGetProperty("api", out _))
            throw new InvalidOperationException("Esse endereço responde, mas não é um servidor LAMGest.");
        return saude.TryGetProperty("baseDados", out var b) && b.GetBoolean()
            ? "Servidor LAMGest a funcionar."
            : "O servidor LAMGest responde, mas está sem ligação à base de dados.";
    }

    /// <summary>
    /// HTTPS do servidor: lê a autoridade local (em HTTP) e confirma que o certificado serve para este endereço. Sem HTTPS (ou com
    /// o certificado sem este endereço) o posto fica em HTTP; se o servidor for «só HTTPS», não há HTTP para onde ir e a
    /// instalação pára com a explicação. Devolve também a linha a mostrar a quem instala.
    /// </summary>
    public static async Task<(HttpsServidor? Https, string Linha)> VerificarHttpsAsync(string servidor, int porta, CancellationToken ct = default)
    {
        HttpsServidor? h;
        try
        {
            h = await Certificados.LerDoServidorAsync(servidor, porta, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            return (null, "⚠ Não foi possível confirmar o HTTPS do servidor: o posto fica em HTTP. " + ex.Message);
        }
        if (h is null)
            return (null, "ℹ O servidor não tem ligação cifrada (HTTPS): o posto fica em HTTP.");
        try
        {
            using var http = Certificados.Cliente(h, TimeSpan.FromSeconds(6));
            using var r = await http.GetAsync(Endereco(servidor, h.Porta, "api/saude", https: true), ct);
            r.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            if (h.SoHttps)
                throw new InvalidOperationException(ErroSoHttps(servidor, h.Porta), ex);
            return (null, $"⚠ O servidor tem HTTPS (porta {h.Porta}), mas o certificado não serve para «{servidor}» ou a porta está fechada. "
                + "Volte a correr o Setup no servidor ou use o IP mostrado no fim dessa instalação. O posto fica em HTTP.");
        }
        return (h, $"✔ Ligação cifrada (HTTPS, porta {h.Porta}). Autoridade local: {Certificados.Legivel(h.ImpressaoDigital)}");
    }

    private static string ErroSoHttps(string servidor, int porta) =>
        $"O servidor só aceita ligações cifradas (HTTPS), mas não foi possível ligar a {servidor} na porta {porta}: o certificado não serve para este endereço ou a porta está fechada. "
        + "Use o IP mostrado no fim da instalação do servidor; se o IP do servidor mudou, volte a correr o Setup no servidor.";

    /// <summary>
    /// Posto registado no servidor com este número, ou null se não existir. Com HTTPS pergunta logo em HTTPS, a confiar na
    /// autoridade local do servidor: um servidor «só HTTPS» reencaminha o HTTP e este computador ainda não confia nela.
    /// </summary>
    public static async Task<PostoServidor?> ObterPostoAsync(string servidor, int porta, int numero, HttpsServidor? https = null, CancellationToken ct = default)
    {
        using var http = Certificados.Cliente(https, TimeSpan.FromSeconds(6));
        var caminho = $"api/postos/{numero}";
        try
        {
            using var resposta = await http.GetAsync(https is null ? Endereco(servidor, porta, caminho) : Endereco(servidor, https.Porta, caminho, https: true), ct);
            if (resposta.StatusCode == HttpStatusCode.NotFound)
                return null;
            resposta.EnsureSuccessStatusCode();
            return await resposta.Content.ReadFromJsonAsync<PostoServidor>(cancellationToken: ct);
        }
        catch (HttpRequestException ex) when (ex.InnerException is System.Security.Authentication.AuthenticationException)
        {
            throw new InvalidOperationException($"O servidor {servidor} pediu uma ligação cifrada (HTTPS), mas não foi possível confirmar o certificado dele. "
                + "Carregue em «Testar ligação e posto» outra vez; se repetir, volte a correr o Setup no servidor.", ex);
        }
    }

    /// <summary>
    /// Google Chrome (navegador dos postos); o Edge só se o Chrome não estiver instalado. Null se não houver nenhum.
    /// </summary>
    public static string? EncontrarNavegador(Func<string, bool>? existe = null)
    {
        string[] candidatos =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
        ];
        return candidatos.FirstOrDefault(existe ?? File.Exists);
    }

    /// <summary>
    /// Microsoft Edge WebView2 Runtime instalado (vem com o Windows 11 e com o Edge actualizado no Windows 10): o posto abre
    /// no programa LAMGest, sem navegador. <paramref name="versoes"/> nos testes.
    /// </summary>
    public static bool TemWebView2(IEnumerable<string?>? versoes = null)
    {
        static IEnumerable<string?> DoRegisto()
        {
            const string cliente = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            foreach (var (raiz, caminho) in new[] { (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\" + cliente),
                         (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\" + cliente), (Microsoft.Win32.Registry.CurrentUser, @"Software\" + cliente) })
            {
                using var chave = raiz.OpenSubKey(caminho);
                yield return chave?.GetValue("pv") as string;
            }
        }
        return (versoes ?? DoRegisto()).Any(v => !string.IsNullOrWhiteSpace(v) && v != "0.0.0.0");
    }

    /// <summary>O atalho abre o programa do posto (LAMGest-Agente.exe) e não um navegador.</summary>
    public static bool EPrograma(string? alvo) =>
        alvo is not null && Path.GetFileName(alvo).Equals(AgentePosto.NomeExecutavel, StringComparison.OrdinalIgnoreCase);

    /// <summary>Dados do programa do posto (sessão e preferências), comuns aos utilizadores do Windows deste posto.</summary>
    public const string PastaJanela = "janela";

    public static bool EChrome(string? navegador) =>
        navegador is not null && Path.GetFileName(navegador).Equals("chrome.exe", StringComparison.OrdinalIgnoreCase);

    /// <summary>Perfil próprio do navegador do LAMGest neste posto (sessão e opções separadas do navegador do dia-a-dia).</summary>
    public static string PastaPerfil(PastasAtalhos pastas) => Path.Combine(pastas.Dados, "navegador");

    public static string ArgumentosNavegador(OpcoesPosto o, PastasAtalhos pastas)
    {
        var url = EnderecoPosto(o);
        return $"--app={url}" + (o.EcraInteiro ? " --start-fullscreen" : "")
               + (o.ImpressaoDirecta ? $" --kiosk-printing --user-data-dir=\"{PastaPerfil(pastas)}\"" : "");
    }

    public static IReadOnlyList<string> Instalar(OpcoesPosto o, PastasAtalhos pastas, string navegador, IProgress<string> progresso)
    {
        var argumentos = ArgumentosNavegador(o, pastas);
        if (o.ImpressaoDirecta)
        {
            PrepararPerfil(PastaPerfil(pastas), progresso);
            if (EPrograma(navegador))
                PrepararPerfil(Path.Combine(pastas.Dados, PastaJanela), null); // ao lado do perfil (OpcoesJanela.PastaDados)
        }
        progresso.Report(EPrograma(navegador)
            ? "• Abre no programa LAMGest (motor do Edge, WebView2), sem navegador: " + navegador
            : "• Abre no navegador: " + navegador);
        if (o.Https is { } https)
        {
            Certificados.ConfiarNaAutoridade(https.Ca);
            progresso.Report("• Ligação cifrada (HTTPS): este posto confia na autoridade local do servidor (" + Certificados.Legivel(https.ImpressaoDigital) + ")");
        }
        var descricao = $"LAMGest Restaurant — posto {o.Numero} ({o.Servidor}:{o.Https?.Porta ?? o.Porta})";
        List<string> criados = [];

        // Os atalhos mostram o logótipo LAM em vez do ícone do navegador.
        Directory.CreateDirectory(pastas.Dados);
        string? icone = null;
        if (AbrirIcone() is { } origem)
        {
            icone = Path.Combine(pastas.Dados, NomeIcone);
            using (origem)
            using (var destino = File.Create(icone))
                origem.CopyTo(destino);
        }

        void Criar(string pasta)
        {
            Directory.CreateDirectory(pasta);
            var caminho = Path.Combine(pasta, NomeAtalho);
            CriarAtalho(caminho, navegador, argumentos, descricao, icone);
            criados.Add(caminho);
            progresso.Report("• Atalho: " + caminho);
        }

        Criar(pastas.MenuIniciar);
        if (o.AtalhoAmbienteTrabalho)
            Criar(pastas.AmbienteTrabalho);
        var arranque = Path.Combine(pastas.Arranque, NomeAtalho);
        if (o.AbrirAoIniciar)
            Criar(pastas.Arranque);
        else if (File.Exists(arranque))
            File.Delete(arranque); // reinstalação sem arranque automático

        var registo =Path.Combine(pastas.Dados, "posto.json");
        File.WriteAllText(registo, JsonSerializer.Serialize(new
        {
            o.Servidor, o.Porta, PortaHttps = o.Https?.Porta, o.Numero, Pagina = o.Pagina.Caminho, Navegador = navegador, o.EntradaTactil, o.ImpressaoDirecta,
            Endereco = EnderecoPosto(o).ToString(),
            InstaladoEm = DateTime.Now,
        }, new JsonSerializerOptions { WriteIndented = true }));
        progresso.Report("• Registo do posto: " + registo);
        return criados;
    }

    /// <summary>Pasta do perfil do navegador, em que qualquer utilizador do Windows deste posto pode escrever (o atalho é comum a todos).</summary>
    private static void PrepararPerfil(string pasta, IProgress<string>? progresso)
    {
        var info = Directory.CreateDirectory(pasta);
        if (OperatingSystem.IsWindows())
        {
            var acl = info.GetAccessControl();
            acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null),
                System.Security.AccessControl.FileSystemRights.Modify,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            info.SetAccessControl(acl);
        }
        progresso?.Report("• Impressão directa na impressora predefinida deste posto (perfil: " + pasta + ")");
    }

    internal static void CriarAtalho(string caminho, string alvo, string argumentos, string descricao, string? icone)
    {
        var tipo = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell indisponível.");
        dynamic shell = Activator.CreateInstance(tipo)!;
        try
        {
            dynamic atalho = shell.CreateShortcut(caminho);
            atalho.TargetPath = alvo;
            atalho.Arguments = argumentos;
            atalho.Description = descricao;
            atalho.WorkingDirectory = Path.GetDirectoryName(alvo);
            atalho.IconLocation = (icone ?? alvo) + ",0";
            atalho.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }
}
