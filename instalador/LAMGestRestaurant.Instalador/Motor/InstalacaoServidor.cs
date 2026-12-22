using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using Microsoft.Win32;

namespace LAMGestRestaurant.Instalador.Motor;

public sealed record NovoAdministrador(string Utilizador, string NomeCompleto, string PalavraPasse);

public sealed record OpcoesServidor(
    ConfigSql Sql,
    string PastaInstalacao,
    int Porta,
    bool AbrirFirewall,
    bool BackupDiario,
    TimeOnly HoraBackup,
    string? CopiaBackupPara,
    NovoAdministrador? Administrador,
    bool MigracoesConfirmadas,
    /// <summary>Porta HTTPS (null = só HTTP). O HTTP continua na porta de sempre.</summary>
    int? PortaHttps = null,
    /// <summary>Depois de todos os postos e tablets em HTTPS: o HTTP só reencaminha e o cookie deixa de passar sem cifra.</summary>
    bool SoHttps = false,
    /// <summary>Este computador também é posto (abre por localhost). Null = só servidor.</summary>
    OpcoesPostoServidor? Posto = null);

/// <summary>Posto do próprio servidor: as opções do modo Posto, sem endereço (é sempre localhost).</summary>
public sealed record OpcoesPostoServidor(
    int Numero,
    PaginaInicial Pagina,
    bool AtalhoAmbienteTrabalho = true,
    bool AbrirAoIniciar = false,
    bool EcraInteiro = false,
    bool EntradaTactil = false,
    bool ImpressaoDirecta = true,
    /// <summary>Agente de impressão (impressoras instaladas neste computador); a chave é gerada pela base, sem login.</summary>
    bool Agente = true);

/// <summary>O que o comando «posto-servidor» da aplicação devolveu.</summary>
public sealed record PostoCriado(int Numero, int TerminalId, bool Criado, string Nome, string? Chave);

/// <summary>
/// Instalação (ou actualização) do servidor: base de dados, aplicação, serviço Windows, firewall e cópias de segurança.
/// Cada passo é idempotente: voltar a correr o instalador actualiza uma instalação existente.
/// </summary>
public sealed class InstalacaoServidor(OpcoesServidor o, IProgress<string> progresso)
{
    // Campo (não só o parâmetro): «Resolver e continuar» pode mudar a porta.
    private OpcoesServidor o = o;

    public const string NomeServico = "LAMGestRestaurant";
    public const string NomeTarefaBackup = "LAMGest Restaurant - Backup SQL";
    public static readonly string PastaDados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LAMGestRestaurant");
    private static readonly string PastaConfig = Path.Combine(PastaDados, "config");
    private static readonly string PastaChaves = Path.Combine(PastaDados, "chaves");
    private static readonly string PastaLogs = Path.Combine(PastaDados, "logs");
    private static readonly string FicheiroConfig = Path.Combine(PastaConfig, "servidor.json");
    private const string Sistema = "*S-1-5-18", Administradores = "*S-1-5-32-544";

    private string Exe => Path.Combine(o.PastaInstalacao, "LAMGestRestaurant.Api.exe");

    /// <summary>Certificado HTTPS emitido nesta instalação (null sem HTTPS).</summary>
    public CertificadoServidor? Certificado { get; private set; }

    public async Task<IReadOnlyList<string>> ExecutarAsync(CancellationToken ct = default)
    {
        Passo("A verificar o SQL Server e a base de dados…");
        var estado = await ServicoSql.AnalisarAsync(o.Sql, Pacote.Migracoes, ct);
        if (estado.Existe && !estado.Vazia && !estado.DoLamgest)
            throw new InvalidOperationException($"A base «{o.Sql.BaseDados}» já existe e não é do LAMGest. Escolha outro nome.");
        if (estado.Desconhecidas.Count > 0)
            throw new InvalidOperationException("A base foi actualizada por uma versão mais recente do LAMGest. Use o instalador dessa versão.");
        if (estado.ActualizacaoComDados && !o.MigracoesConfirmadas)
            throw new InvalidOperationException("A actualização da base de dados não foi confirmada.");
        if (!estado.TemAdministrador && o.Administrador is null)
            throw new InvalidOperationException("Indique o primeiro administrador.");

        if (estado.Existe && estado.DoLamgest)
        {
            Passo("Cópia de segurança da base existente…");
            Info("Cópia criada: " + await ServicoSql.CopiaSegurancaAsync(o.Sql, "antes-instalacao", ct));
        }

        PararServico();
        Passo("A copiar a aplicação…");
        ExtrairAplicacao();

        Passo(estado.Existe ? "A actualizar a base de dados…" : "A criar a base de dados…");
        await ServicoSql.CriarBaseAsync(o.Sql, ct);
        await ComandoAppAsync(o.Sql.LigacaoBase, null, ct, "migrar");

        if (!estado.TemAdministrador)
        {
            Passo("A criar o primeiro administrador…");
            var a = o.Administrador!;
            var saida = await ComandoAppAsync(o.Sql.LigacaoBase, $"{a.Utilizador}\n{a.NomeCompleto}\n{a.PalavraPasse}\n{a.PalavraPasse}\n", ct, "bootstrap-admin");
            Info(saida.Split('\n').LastOrDefault(l => l.Contains("criado", StringComparison.OrdinalIgnoreCase))?.Trim() ?? "Administrador criado.");
        }

        Passo("A configurar o serviço Windows…");
        await ConfigurarServicoAsync();

        await DarAcessoEConfigurarAsync(ct);

        if (o.AbrirFirewall)
        {
            Passo($"A abrir a porta {o.Porta} na firewall (rede local e VPN{(TemRadmin() ? ", incluindo a Radmin VPN" : "")})…");
            await ConfigurarFirewallAsync(o.Porta);
            if (o.PortaHttps is int ph)
            {
                Passo($"A abrir a porta HTTPS {ph} na firewall…");
                await ConfigurarFirewallAsync(ph);
            }
        }

        if (o.BackupDiario)
        {
            Passo($"A agendar a cópia de segurança diária às {o.HoraBackup:HH\\:mm}…");
            await ServicoSql.GarantirPermissoesBackupAsync(o.Sql, ct);
            await AgendarBackupAsync();
        }

        return await ConcluirAsync(Tentativas, ct);
    }

    /// <summary>
    /// Depois de uma falha no arranque: faz a correcção proposta (null = só tentar de novo) e continua a instalação a partir
    /// de «A iniciar o serviço…». Os passos anteriores já ficaram feitos e não se repetem.
    /// </summary>
    public async Task<IReadOnlyList<string>> ResolverEContinuarAsync(Correccao? correccao, CancellationToken ct = default)
    {
        var tentativas = Tentativas;
        switch (correccao?.Tipo)
        {
            case TipoCorreccao.ArrancarSql:
                Passo($"A arrancar o SQL Server (serviço {correccao.ServicoSql})…");
                await Processos.ExigirAsync("sc.exe", "config", correccao.ServicoSql!, "start=", "auto");
                using (var sql = new ServiceController(correccao.ServicoSql!))
                {
                    if (sql.Status != ServiceControllerStatus.Running)
                        sql.Start();
                    sql.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(90));
                }
                Info("SQL Server em execução, com arranque automático.");
                PararServico();
                await DarAcessoEConfigurarAsync(ct);
                break;
            case TipoCorreccao.DarAcessoBase:
                PararServico();
                await DarAcessoEConfigurarAsync(ct);
                break;
            case TipoCorreccao.MudarPorta:
                await MudarPortaAsync(correccao.NovaPorta!.Value, correccao.Https, ct);
                break;
            case TipoCorreccao.EsperarMais:
                Passo("A esperar mais tempo pelo arranque…");
                tentativas = TentativasLongas;
                break;
            default:
                Passo("A tentar de novo…");
                break;
        }
        return await ConcluirAsync(tentativas, ct);
    }

    /// <summary>Opções actuais (a porta pode ter mudado com «Resolver e continuar»).</summary>
    public OpcoesServidor Opcoes => o;

    private const int Tentativas = 30, TentativasLongas = 90;

    private async Task MudarPortaAsync(int nova, bool https, CancellationToken ct)
    {
        var antiga = https ? o.PortaHttps!.Value : o.Porta;
        Passo($"A passar o LAMGest da porta {antiga} para a porta {nova}{(https ? " (HTTPS)" : "")}…");
        PararServico();
        o = https ? o with { PortaHttps = nova } : o with { Porta = nova };
        await ConfigurarServicoAsync();
        if (https)
            await DarAcessoEConfigurarAsync(ct); // a porta HTTPS também está na configuração do serviço
        if (o.AbrirFirewall)
        {
            // A regra da porta antiga deixaria aberta a porta do outro programa.
            await Processos.CorrerAsync("netsh", ["advfirewall", "firewall", "delete", "rule", $"name={PrefixoRegraFirewall}{antiga})"]);
            Passo($"A abrir a porta {nova} na firewall…");
            await ConfigurarFirewallAsync(nova);
        }
        Info($"Porta {nova}: os postos e tablets passam a usar esta porta.");
    }

    private async Task DarAcessoEConfigurarAsync(CancellationToken ct)
    {
        Passo("A dar acesso do serviço à base de dados…");
        string? palavraPasseServico = null;
        if (o.Sql.AutenticacaoWindows)
            await ServicoSql.GarantirLoginWindowsAsync(o.Sql, ServicoSql.ContaServico, ct);
        else
        {
            palavraPasseServico = Segredos.GerarPalavraPasse();
            await ServicoSql.GarantirLoginSqlAsync(o.Sql, ServicoSql.LoginSqlServico, palavraPasseServico, ct);
            Info($"Login SQL «{ServicoSql.LoginSqlServico}» com palavra-passe aleatória (guardada só no ficheiro protegido do serviço).");
        }

        Passo("A preparar as pastas de dados e a configuração…");
        await PrepararPastasAsync(ServicoSql.LigacaoServico(o.Sql, palavraPasseServico));
    }

    private async Task<IReadOnlyList<string>> ConcluirAsync(int tentativas, CancellationToken ct)
    {
        Passo("A iniciar o serviço…");
        await IniciarEVerificarAsync(tentativas, ct);

        Configurador.CriarAtalho(Path.Combine(o.PastaInstalacao, Configurador.NomeExecutavel),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), progresso);

        if (o.Posto is { } posto)
            await PrepararPostoDoServidorAsync(posto, ct);

        var enderecos = EnderecosLocais().Select(ip => o.PortaHttps is int p ? $"https://{ip}:{p}" : $"http://{ip}:{o.Porta}").ToList();
        Passo("Instalação concluída.");
        return enderecos;
    }

    /// <summary>O posto do servidor abre por aqui: não depende do IP (que o router pode mudar) nem da rede.</summary>
    public const string Local = "localhost";

    /// <summary>Opções do posto do servidor no formato do modo Posto, sempre em localhost.</summary>
    public static OpcoesPosto OpcoesPostoLocal(int porta, OpcoesPostoServidor p, HttpsServidor? https) =>
        new(Local, porta, p.Numero, p.Pagina, p.AtalhoAmbienteTrabalho, p.AbrirAoIniciar, p.EcraInteiro, p.EntradaTactil, p.ImpressaoDirecta, https);

    /// <summary>Endereço que o posto do servidor vai abrir (HTTPS se o servidor o tiver): para o resumo antes de instalar.</summary>
    public static Uri EnderecoPostoLocal(OpcoesServidor o, OpcoesPostoServidor p) => o.PortaHttps is int ph
        ? InstalacaoPosto.Endereco(Local, ph, p.Pagina.Caminho, p.Numero, p.EntradaTactil, https: true)
        : InstalacaoPosto.EnderecoPosto(OpcoesPostoLocal(o.Porta, p, null));

    public static string[] ArgumentosPostoServidor(OpcoesPostoServidor p, bool comAgente) =>
        comAgente ? ["posto-servidor", "--numero", p.Numero.ToString(CultureInfo.InvariantCulture), "--agente"]
                  : ["posto-servidor", "--numero", p.Numero.ToString(CultureInfo.InvariantCulture)];

    /// <summary>Lê a saída do comando «posto-servidor»: «POSTO numero id criado|existente nome» e, com o agente, «CHAVE chave».</summary>
    public static PostoCriado LerPostoServidor(string saida)
    {
        string? posto = null, chave = null;
        foreach (var linha in saida.Split('\n').Select(l => l.Trim()))
        {
            if (linha.StartsWith("POSTO ", StringComparison.Ordinal)) posto = linha[6..];
            else if (linha.StartsWith("CHAVE ", StringComparison.Ordinal)) chave = linha[6..].Trim();
        }
        var p = posto?.Split(' ', 4);
        if (p is not { Length: 4 } || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
            || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || p[2] is not ("criado" or "existente"))
            throw new InvalidOperationException("O comando «posto-servidor» não devolveu o posto.");
        return new PostoCriado(numero, id, p[2] == "criado", p[3], string.IsNullOrEmpty(chave) ? null : chave);
    }

    /// <summary>
    /// O servidor é também posto: cria (ou reutiliza) o posto pela base de dados, os atalhos para localhost e, se pedido, o
    /// agente de impressão com uma chave gerada pela base (sem login de administrador). Um problema aqui não desfaz o servidor:
    /// fica o aviso, e o posto pode ser instalado depois (modo Posto, com localhost).
    /// </summary>
    private async Task PrepararPostoDoServidorAsync(OpcoesPostoServidor p, CancellationToken ct)
    {
        Passo($"A preparar o posto {p.Numero} deste computador (abre por {Local}, sem IP)…");
        var comAgente = p.Agente && AgentePosto.Incluido;
        var posto = LerPostoServidor(await ComandoAppAsync(o.Sql.LigacaoBase, null, ct, ArgumentosPostoServidor(p, comAgente)));
        Info(posto.Criado ? $"Posto criado: {posto.Nome}." : $"Posto existente: {posto.Nome}.");

        HttpsServidor? h = null;
        if (o.PortaHttps is not null)
            try
            {
                h = await Certificados.LerDoServidorAsync(Local, o.Porta);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
            {
                Info("⚠ Não consegui ler o HTTPS do servidor: o posto deste computador fica em HTTP (só dentro deste computador). " + ex.Message);
            }
        var opcoes = OpcoesPostoLocal(o.Porta, p, h);

        // Como no modo Posto: o programa LAMGest (WebView2) se existir; senão o Chrome (ou o Edge).
        var usarPrograma = AgentePosto.Incluido && InstalacaoPosto.TemWebView2();
        var alvo = usarPrograma ? AgentePosto.CopiarPrograma(PastasAgente.Padrao(), progresso) : InstalacaoPosto.EncontrarNavegador();
        if (alvo is null)
            Info("⚠ Este Windows não tem o WebView2 nem o Google Chrome: não criei os atalhos do posto. Instale o Chrome e volte a correr o instalador.");
        else
            InstalacaoPosto.Instalar(opcoes, PastasAtalhos.ParaTodosOsUtilizadores(), alvo, progresso);

        if (posto.Chave is { } chave)
        {
            var exe = AgentePosto.Instalar(Local, o.Porta, new RegistoAgente(posto.Numero, posto.Nome, chave), PastasAgente.Padrao(), progresso, https: h);
            AgentePosto.Iniciar(exe, progresso);
            Info($"Impressoras deste computador: Configurações → Impressoras → «Ligada a: {posto.Nome}».");
        }
        Info($"Posto deste computador: {InstalacaoPosto.EnderecoPosto(opcoes)}");
    }

    private void Passo(string texto) => progresso.Report("• " + texto);
    private void Info(string texto) => progresso.Report("   " + texto);

    private static void PararServico()
    {
        using var servico = ServiceController.GetServices().FirstOrDefault(s => s.ServiceName == NomeServico);
        if (servico is null || servico.Status == ServiceControllerStatus.Stopped)
            return;
        servico.Stop();
        servico.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
    }

    private void ExtrairAplicacao()
    {
        var pasta = o.PastaInstalacao;
        if (Directory.Exists(pasta) && Directory.EnumerateFileSystemEntries(pasta).Any())
        {
            // Só se substitui uma pasta vazia ou uma instalação anterior do LAMGest.
            if (!File.Exists(Exe))
                throw new InvalidOperationException($"A pasta {pasta} não está vazia e não é uma instalação do LAMGest. Escolha outra pasta.");
            foreach (var f in Directory.EnumerateFiles(pasta))
                File.Delete(f);
            foreach (var d in Directory.EnumerateDirectories(pasta))
                Directory.Delete(d, recursive: true);
        }
        Directory.CreateDirectory(pasta);
        using var zip = new ZipArchive(Pacote.AbrirAplicacao(), ZipArchiveMode.Read);
        zip.ExtractToDirectory(pasta, overwriteFiles: true);
        Info($"Aplicação em {pasta}");
    }

    /// <summary>Corre a própria aplicação (comandos migrar / bootstrap-admin) com a ligação de administrador, só nesse processo.</summary>
    private async Task<string> ComandoAppAsync(string ligacao, string? entrada, CancellationToken ct, params string[] args)
    {
        var ambiente = new Dictionary<string, string>
        {
            ["ConnectionStrings__Default"] = ligacao,
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["LAMGEST_CONFIG"] = "",
        };
        var r = await Processos.CorrerAsync(Exe, args, o.PastaInstalacao, ambiente, entrada, ct);
        if (r.Codigo != 0)
            throw new InvalidOperationException($"O comando «{args[0]}» falhou: {r.Saida}");
        return r.Saida;
    }

    private async Task ConfigurarServicoAsync()
    {
        var existe = ServiceController.GetServices().Any(s => s.ServiceName == NomeServico);
        var binario = $"\"{Exe}\"";
        if (!existe)
            await Processos.ExigirAsync("sc.exe", "create", NomeServico, "binPath=", binario, "DisplayName=", "LAMGest Restaurant ERP");
        // A conta virtual NT SERVICE\<serviço> só existe depois de o serviço ser criado.
        await Processos.ExigirAsync("sc.exe", "config", NomeServico, "binPath=", binario, "start=", "auto", "obj=", ServicoSql.ContaServico);
        await Processos.ExigirAsync("sc.exe", "description", NomeServico, "Servidor do LAMGest Restaurant (aplicação web, API e tempo real).");
        await Processos.ExigirAsync("sc.exe", "failure", NomeServico, "reset=", "86400", "actions=", "restart/5000/restart/30000/restart/60000");

        // Depois de um corte de energia o SQL Server local recupera a base antes de aceitar ligações: o LAMGest arranca depois
        // dele e o SQL Server arranca sempre com o Windows. Servidor SQL noutro computador: sem dependência («/» retira-a).
        var servicoSql = DependenciaSql(o.Sql.Instancia, Environment.MachineName, nome => ServiceController.GetServices().Any(s => s.ServiceName == nome));
        await Processos.ExigirAsync("sc.exe", "config", NomeServico, "depend=", servicoSql ?? "/");
        if (servicoSql is not null)
        {
            using var sql = new ServiceController(servicoSql);
            if (sql.StartType != ServiceStartMode.Automatic)
                await Processos.ExigirAsync("sc.exe", "config", servicoSql, "start=", "auto");
        }

        // Só valores sem segredos: a connection string fica no ficheiro protegido indicado por LAMGEST_CONFIG.
        using var chave = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{NomeServico}", writable: true)
            ?? throw new InvalidOperationException("Serviço criado mas sem chave no registo.");
        // Arranque logo com o Windows: tira o «Automático (atraso)» das instalações antigas (o sc.exe pode deixar a marca).
        chave.SetValue("DelayedAutostart", 0, RegistryValueKind.DWord);
        chave.SetValue("Environment", new[]
        {
            "ASPNETCORE_ENVIRONMENT=Production",
            "ASPNETCORE_URLS=" + Enderecos(o.Porta, o.PortaHttps),
            $"LAMGEST_CONFIG={FicheiroConfig}",
        }, RegistryValueKind.MultiString);
        Info($"Serviço «{NomeServico}» com a conta {ServicoSql.ContaServico}, arranque automático e reinício em caso de falha.");
    }

    /// <summary>Endereços em que o serviço atende: HTTP sempre (postos antigos e reencaminhamento) e HTTPS se configurado.</summary>
    public static string Enderecos(int porta, int? portaHttps) =>
        $"http://0.0.0.0:{porta}" + (portaHttps is int p ? $";https://0.0.0.0:{p}" : "");

    /// <summary>
    /// Autoridade local (reutilizada se já existir: os postos continuam a confiar nela) e certificado novo do servidor para
    /// os endereços actuais. A chave da autoridade fica numa pasta só de administradores.
    /// </summary>
    private async Task<CertificadoServidor> PrepararCertificadoAsync()
    {
        var pastaCa = Certificados.Pasta(PastaDados);
        Directory.CreateDirectory(pastaCa);
        await Processos.ExigirAsync("icacls", pastaCa, "/inheritance:r", "/grant:r", $"{Sistema}:(OI)(CI)F", $"{Administradores}:(OI)(CI)F");
        using var ca = Certificados.ObterOuCriarCa(pastaCa);
        var cert = Certificados.EmitirServidor(ca, Certificados.NomesDoServidor(EnderecosLocais()), PastaConfig);
        Certificados.ConfiarNaAutoridade(ca);
        Info($"Certificado HTTPS para {string.Join(", ", cert.Nomes)} (válido até {cert.ValidoAte.ToLocalTime():dd/MM/yyyy}).");
        Info("Impressão digital da autoridade local: " + Certificados.Legivel(cert.ImpressaoDigitalCa));
        return cert;
    }

    /// <summary>
    /// Pasta do programa sem a herança da raiz do disco (que deixa qualquer utilizador criar ficheiros: uma DLL que o serviço
    /// carregaria, ou uma página que o sistema serviria). SYSTEM e Administradores alteram; Utilizadores e o serviço só lêem e executam.
    /// A lista de permissões é substituída por inteiro (o icacls /grant:r deixava regras explícitas que já lá estivessem).
    /// </summary>
    internal static void ProtegerPastaPrograma(string pasta)
    {
        const InheritanceFlags tudo = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, tudo, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, tudo, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, tudo, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new NTAccount(ServicoSql.ContaServico), FileSystemRights.ReadAndExecute, tudo, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(pasta).SetAccessControl(acl);
    }

    private async Task PrepararPastasAsync(string ligacaoServico)
    {
        foreach (var p in new[] { PastaConfig, PastaChaves, PastaLogs })
            Directory.CreateDirectory(p);
        // Configuração e chaves: sem herança; SYSTEM e Administradores com controlo total, o serviço só o necessário.
        await Processos.ExigirAsync("icacls", PastaConfig, "/inheritance:r", "/grant:r", $"{Sistema}:(OI)(CI)F", $"{Administradores}:(OI)(CI)F", $"{ServicoSql.ContaServico}:(OI)(CI)R");
        await Processos.ExigirAsync("icacls", PastaChaves, "/inheritance:r", "/grant:r", $"{Sistema}:(OI)(CI)F", $"{Administradores}:(OI)(CI)F", $"{ServicoSql.ContaServico}:(OI)(CI)M");
        // Logs: só administradores lêem (têm nomes de utilizadores e endereços); o serviço escreve.
        await Processos.ExigirAsync("icacls", PastaLogs, "/inheritance:r", "/grant:r", $"{Sistema}:(OI)(CI)F", $"{Administradores}:(OI)(CI)F", $"{ServicoSql.ContaServico}:(OI)(CI)M");
        ProtegerPastaPrograma(o.PastaInstalacao);

        if (o.PortaHttps is not null)
        {
            Passo("A preparar a ligação cifrada (HTTPS)…");
            Certificado = await PrepararCertificadoAsync();
        }
        var config = new Dictionary<string, object>
        {
            ["ConnectionStrings"] = new { Default = ligacaoServico },
            ["DataProtection"] = new { Pasta = PastaChaves },
            ["Serilog"] = new { WriteTo = new Dictionary<string, object> { ["1"] = new { Args = new { path = Path.Combine(PastaLogs, "lamgest-.log") } } } },
        };
        if (Certificado is { } c)
        {
            config["Kestrel"] = new { Certificates = new { Default = new { Path = c.FicheiroPfx, Password = c.Senha } } };
            config["Seguranca"] = new { PortaHttps = o.PortaHttps, CertificadoCa = c.FicheiroCa, SoHttps = o.SoHttps };
        }
        await File.WriteAllTextAsync(FicheiroConfig, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        Info($"Configuração protegida em {FicheiroConfig}; logs em {PastaLogs}");
    }

    public const string PrefixoRegraFirewall = "LAMGest Restaurant (TCP ";

    private static async Task ConfigurarFirewallAsync(int porta)
    {
        var nome = $"{PrefixoRegraFirewall}{porta})";
        await Processos.CorrerAsync("netsh", ["advfirewall", "firewall", "delete", "rule", $"name={nome}"]);
        await Processos.ExigirAsync("netsh", "advfirewall", "firewall", "add", "rule", $"name={nome}", "dir=in", "action=allow",
            "protocol=TCP", $"localport={porta}", "profile=any", $"remoteip={RemotosFirewall(TemRadmin())}");
    }

    /// <summary>Serviço do SQL Server local de que o LAMGest depende (null: instância noutro computador ou serviço inexistente).</summary>
    internal static string? DependenciaSql(string instancia, string nomeComputador, Func<string, bool> existe) =>
        DiagnosticoArranque.ServicoSqlLocal(instancia, nomeComputador) is { } servico && existe(servico) ? servico : null;

    /// <summary>
    /// Sem internet o Windows classifica a rede como «pública»: a regra vale em todos os perfis, mas só para a rede local e para
    /// as VPN dos tablets fora do restaurante: Tailscale (100.64.0.0/10) e, se estiver instalada neste servidor, Radmin VPN
    /// (26.0.0.0/8, endereços que a Radmin usa só dentro da sua rede). Nunca para a internet.
    /// </summary>
    /// <remarks>As gamas privadas deixam entrar os tablets de um Wi-Fi atrás de outro router do estabelecimento, que não é «localsubnet».</remarks>
    internal static string RemotosFirewall(bool radmin) =>
        "localsubnet,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,100.64.0.0/10" + (radmin ? ",26.0.0.0/8" : "");

    /// <summary>Placa «Radmin VPN» neste computador (instalada, ligada ou não).</summary>
    internal static bool TemRadmin() =>
        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Any(n => (n.Name + " " + n.Description).Contains("Radmin", StringComparison.OrdinalIgnoreCase));

    private async Task AgendarBackupAsync()
    {
        var script = Path.Combine(o.PastaInstalacao, "scripts", "backup-sql.ps1");
        if (!File.Exists(script))
            throw new InvalidOperationException("O pacote não inclui scripts\\backup-sql.ps1.");
        var comando = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Servidor \"{o.Sql.Instancia}\" -BaseDados \"{o.Sql.BaseDados}\"";
        if (!string.IsNullOrWhiteSpace(o.CopiaBackupPara))
            comando += $" -CopiaPara \"{o.CopiaBackupPara}\"";
        if (comando.Length > 261)
            throw new InvalidOperationException("Caminhos demasiado longos para a tarefa agendada. Use uma pasta de instalação/cópia mais curta.");
        await Processos.ExigirAsync("schtasks.exe", "/Create", "/F", "/TN", NomeTarefaBackup, "/SC", "DAILY", "/ST", o.HoraBackup.ToString("HH\\:mm"),
            "/RU", "SYSTEM", "/RL", "HIGHEST", "/TR", comando);
        Info($"Tarefa «{NomeTarefaBackup}»; log em {Path.Combine(PastaDados, "logs")}");
    }

    private async Task IniciarEVerificarAsync(int tentativas, CancellationToken ct)
    {
        var inicio = DateTimeOffset.Now;
        using (var servico = new ServiceController(NomeServico))
        {
            if (servico.Status != ServiceControllerStatus.Running)
                servico.Start();
            servico.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
        }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var respondeu = false;
        for (var i = 0; i < tentativas; i++)
        {
            try
            {
                var saude = await http.GetFromJsonAsync<JsonElement>($"http://localhost:{o.Porta}/api/saude", ct);
                respondeu = true;
                if (saude.GetProperty("baseDados").GetBoolean())
                {
                    Info("O servidor responde e está ligado à base de dados.");
                    if (o.PortaHttps is int ph)
                        await VerificarHttpsAsync(ph, ct);
                    return;
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Ainda a arrancar.
            }
            await Task.Delay(2000, ct);
        }
        throw DiagnosticarArranque(inicio, respondeu);
    }

    /// <summary>
    /// Junta o que se sabe (resposta, estado do serviço e do SQL Server, donos das portas, último erro do log) numa mensagem
    /// com a causa e, se houver, a correcção que o instalador pode fazer.
    /// </summary>
    private ArranqueFalhouException DiagnosticarArranque(DateTimeOffset inicio, bool respondeu)
    {
        bool parado;
        try
        {
            using var servico = new ServiceController(NomeServico);
            parado = servico.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            parado = true;
        }
        var dono = DonoPorta(o.Porta);
        var donoHttps = o.PortaHttps is int ph ? DonoPorta(ph) : null;
        var servicoSql = DiagnosticoArranque.ServicoSqlLocal(o.Sql.Instancia, Environment.MachineName);
        bool? sqlEmExecucao = null;
        if (servicoSql is not null)
            try
            {
                using var sql = new ServiceController(servicoSql);
                sqlEmExecucao = sql.Status == ServiceControllerStatus.Running;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                servicoSql = null; // não é um serviço deste computador
            }
        var (erro, haLog) = DiagnosticoArranque.LerLogs(PastaLogs, inicio);
        var ob = new DiagnosticoArranque.Observacao(respondeu, parado, dono, erro, haLog, sqlEmExecucao, donoHttps);
        var correccao = DiagnosticoArranque.Propor(ob, servicoSql, o.Porta, o.PortaHttps, PortaOcupada);
        return new ArranqueFalhouException(DiagnosticoArranque.Mensagem(ob, o.Porta, o.Sql.Instancia, o.Sql.BaseDados, PastaLogs, o.PortaHttps), correccao);
    }

    private static string? DonoPorta(int porta)
    {
        try { return Requisitos.DonoPorta(porta); }
        catch (Exception e) when (e is NetworkInformationException or InvalidOperationException) { return null; }
    }

    private static bool PortaOcupada(int porta)
    {
        try { return Requisitos.PortaOcupada(porta); }
        catch (NetworkInformationException) { return true; }
    }

    /// <summary>HTTPS com a confiança normal do Windows (a autoridade local já está instalada neste computador).</summary>
    private async Task VerificarHttpsAsync(int portaHttps, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var r = await http.GetAsync($"https://localhost:{portaHttps}/api/saude", ct);
            r.EnsureSuccessStatusCode();
            Info($"Ligação cifrada (HTTPS) a funcionar na porta {portaHttps}.");
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"O servidor responde em HTTP mas não em https://localhost:{portaHttps} ({ex.Message}). Veja os logs em {PastaLogs}.", ex);
        }
    }

    public static IReadOnlyList<string> EnderecosLocais() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.ToString().StartsWith("169.254."))
            .Select(a => a.ToString())
            .Distinct()];
}
