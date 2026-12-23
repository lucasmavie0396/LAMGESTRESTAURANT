using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LAMGestRestaurant.Licenciamento;

namespace LAMGest.GeradorLicencas;

/// <summary>Licença emitida (registo local do gerador, para consultar e renovar).</summary>
public sealed record LicencaEmitida(DadosLicenca Dados, string Texto, DateTime EmitidaEmUtc, string? Observacoes);

/// <summary>
/// Pasta de dados do gerador (por omissão %APPDATA%\LAMGest\Licencas):
/// - chave-privada.dat: chave privada ECDSA protegida pelo Windows (DPAPI) para este utilizador;
/// - registo.json: licenças emitidas.
/// A chave privada nunca sai em claro; a cópia de segurança é um PEM cifrado com palavra-passe (PKCS#8, AES-256).
/// Com <paramref name="publicaDoSistema"/> (a chave embutida no sistema), cada licença é verificada com ela antes de ser
/// entregue: uma chave errada neste computador nunca produz licenças que o sistema recusaria.
/// </summary>
public sealed class ArmazemLicencas(string pasta, string? publicaDoSistema = null)
{
    private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("LAMGest.Licencas.v1");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string PastaPadrao => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LAMGest", "Licencas");

    public string Pasta { get; } = pasta;
    private string FicheiroChave => Path.Combine(Pasta, "chave-privada.dat");
    private string FicheiroRegisto => Path.Combine(Pasta, "registo.json");

    public bool TemChave => File.Exists(FicheiroChave);

    public const string MensagemChaveIlegivel =
        "A chave de assinatura deste computador já não abre com esta conta do Windows. Acontece quando a palavra-passe do Windows é " +
        "reposta por um administrador (em vez de alterada pelo próprio), quando o perfil do utilizador é recriado, ou quando a pasta " +
        "de dados veio de outro computador ou de outra conta. Reponha a cópia de segurança da chave (.pem): menu Chave → " +
        "«Importar cópia de segurança…».";

    /// <summary>A chave existe e abre com esta conta do Windows.</summary>
    public bool ChaveLegivel
    {
        get
        {
            if (!TemChave)
                return false;
            try
            {
                using var _ = CarregarChave();
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    public ECDsa CarregarChave()
    {
        byte[] pkcs8;
        try
        {
            pkcs8 = ProtectedData.Unprotect(File.ReadAllBytes(FicheiroChave), Entropia, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(MensagemChaveIlegivel, ex);
        }
        try
        {
            var chave = ECDsa.Create();
            chave.ImportPkcs8PrivateKey(pkcs8, out _);
            return chave;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    /// <summary>Cria a chave (só se ainda não existir) e devolve a chave pública em base64.</summary>
    public string CriarChave()
    {
        if (TemChave)
            throw new InvalidOperationException("Já existe uma chave neste computador. Substituí-la invalidaria todas as licenças emitidas.");
        using var chave = ChavesLicenca.Nova();
        GuardarChave(chave);
        return ChavesLicenca.ExportarPublica(chave);
    }

    private void GuardarChave(ECDsa chave)
    {
        Directory.CreateDirectory(Pasta);
        var pkcs8 = chave.ExportPkcs8PrivateKey();
        try
        {
            File.WriteAllBytes(FicheiroChave, ProtectedData.Protect(pkcs8, Entropia, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    public string ChavePublica()
    {
        using var chave = CarregarChave();
        return ChavesLicenca.ExportarPublica(chave);
    }

    /// <summary>Cópia de segurança da chave privada, cifrada com a palavra-passe (para outro computador ou se este avariar).</summary>
    public void ExportarCopia(string ficheiro, string palavraPasse)
    {
        if (palavraPasse.Length < 10)
            throw new ArgumentException("A palavra-passe da cópia tem de ter pelo menos 10 caracteres.");
        using var chave = CarregarChave();
        var pem = chave.ExportEncryptedPkcs8PrivateKeyPem(palavraPasse, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000));
        File.WriteAllText(ficheiro, pem);
    }

    /// <summary>
    /// Repõe a chave a partir de uma cópia. Recusa substituir uma chave diferente da que já existe e (com a chave do sistema) uma cópia
    /// que não seja a chave embutida no sistema. Se a chave actual já não abre com esta conta do Windows, fica guardada à parte
    /// (chave-privada.ilegivel-AAAAMMDDHHmmss.dat; nunca se apaga) e a cópia passa a ser a chave.
    /// </summary>
    public string ImportarCopia(string ficheiro, string palavraPasse)
    {
        using var chave = ECDsa.Create();
        try
        {
            chave.ImportFromEncryptedPem(File.ReadAllText(ficheiro), palavraPasse);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException("Palavra-passe errada ou ficheiro de cópia inválido.", ex);
        }
        var publica = ChavesLicenca.ExportarPublica(chave);
        if (publicaDoSistema is not null && publica != publicaDoSistema)
            throw new InvalidOperationException("Esta cópia não é a chave embutida no sistema LAMGest: as licenças assinadas com ela seriam recusadas. " +
                "Escolha a cópia da chave verdadeira.");
        if (ChaveLegivel)
        {
            if (ChavePublica() != publica)
                throw new InvalidOperationException("Este computador já tem outra chave. Não é possível substituí-la por esta cópia.");
        }
        else if (TemChave)
            File.Move(FicheiroChave, Path.Combine(Pasta, $"chave-privada.ilegivel-{DateTime.Now:yyyyMMddHHmmss}.dat"));
        GuardarChave(chave);
        return publica;
    }

    public IReadOnlyList<LicencaEmitida> Registo() =>
        File.Exists(FicheiroRegisto) ? JsonSerializer.Deserialize<List<LicencaEmitida>>(File.ReadAllText(FicheiroRegisto), Json) ?? [] : [];

    /// <summary>
    /// Emite uma licença nova (também para renovar: o mesmo NUIT com outra validade). Um NUIT é um estabelecimento:
    /// o nome comercial pode mudar, fica o da última emissão. <paramref name="substitui"/>: licença que termina antes da actual e fica no
    /// lugar dela (mudança de plano); <paramref name="tolerancia"/>: dias de tolerância, se não forem os do sistema.
    /// </summary>
    public LicencaEmitida Emitir(string nome, string nuit, DateOnly validaAte, DateOnly hoje, string? observacoes = null, IReadOnlyList<string>? modulosExcluidos = null,
        int? tolerancia = null, bool substitui = false)
    {
        nome = nome.Trim();
        nuit = nuit.Trim();
        if (nome.Length is < 2 or > 150)
            throw new ArgumentException("Indique o nome comercial (2 a 150 caracteres).");
        if (!FormatoLicenca.NuitValido(nuit))
            throw new ArgumentException("O NUIT tem 9 algarismos.");
        if (validaAte <= hoje)
            throw new ArgumentException("A data de validade tem de ser depois de hoje.");
        using var chave = CarregarChave();
        // Com a conta Cloudflare configurada, a licença leva o domínio onde se publica a suspensão (o sistema do cliente consulta-o).
        // Módulos opcionais que o cliente não tem (escolhidos na ficha do cliente); sem nenhum, a licença inclui todos.
        var dados = new DadosLicenca(Guid.NewGuid(), nome, nuit, hoje, validaAte, Verificacao: ContaCloudflare.Ler(Pasta)?.Dominio,
            ModulosExcluidos: modulosExcluidos is { Count: > 0 } ? modulosExcluidos : null,
            Tolerancia: tolerancia, Ordem: ProximaSequencia(DateTime.UtcNow), Substitui: substitui ? true : null);
        var licenca = new LicencaEmitida(dados, FormatoLicenca.Codificar(dados, chave), DateTime.UtcNow, string.IsNullOrWhiteSpace(observacoes) ? null : observacoes.Trim());
        if (!AceiteNoSistema(licenca))
            throw new InvalidOperationException("A chave deste computador não é a embutida no sistema LAMGest: o sistema recusaria esta licença. " +
                "Reponha a cópia de segurança da chave verdadeira (menu Chave) antes de emitir licenças.");
        var registo = Registo().ToList();
        registo.Add(licenca);
        Directory.CreateDirectory(Pasta);
        File.WriteAllText(FicheiroRegisto, JsonSerializer.Serialize(registo, Json));
        return licenca;
    }

    /// <summary>
    /// Apaga uma licença do registo deste gerador (ex.: emitida por engano ou com outra chave). Não a revoga num sistema onde
    /// já foi activada: só deixa de aparecer aqui.
    /// </summary>
    public void Apagar(Guid id)
    {
        var registo = Registo().ToList();
        if (registo.RemoveAll(l => l.Dados.Id == id) == 0)
            throw new InvalidOperationException("A licença já não está no registo.");
        File.WriteAllText(FicheiroRegisto, JsonSerializer.Serialize(registo, Json));
    }

    /// <summary>A licença verifica com a chave do sistema (sempre true sem chave do sistema, ex.: nos testes).</summary>
    public bool AceiteNoSistema(LicencaEmitida licenca)
    {
        if (publicaDoSistema is null)
            return true;
        using var sistema = ChavesLicenca.Publica(publicaDoSistema);
        return FormatoLicenca.Ler(licenca.Texto, sistema, out _) is not null;
    }

    /// <summary>Dias de validade do código de desbloqueio do relógio (o cliente introduz-o logo).</summary>
    public const int DiasDesbloqueio = 3;

    /// <summary>
    /// Código de desbloqueio do relógio para o <paramref name="pedido"/> que o sistema do cliente mostra («NUIT-AAAAMMDDHHmm»).
    /// Só para clientes que se enganaram na data: retira o bloqueio «relógio atrasado» uma única vez.
    /// </summary>
    public string EmitirDesbloqueio(string nuit, string pedido, DateOnly hoje)
    {
        nuit = nuit.Trim();
        pedido = pedido.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(pedido, @"^\d{9}-\d{12}$"))
            throw new ArgumentException("O pedido tem a forma NUIT-AAAAMMDDHHmm (ex.: 400123456-202611301015), como aparece no sistema do cliente.");
        if (!pedido.StartsWith(nuit + "-", StringComparison.Ordinal))
            throw new ArgumentException($"O pedido {pedido} não é do NUIT {nuit}.");
        using var chave = CarregarChave();
        var texto = FormatoLicenca.CodificarDesbloqueio(new DadosDesbloqueio(Guid.NewGuid(), nuit, pedido, hoje, hoje.AddDays(DiasDesbloqueio)), chave);
        if (publicaDoSistema is not null)
        {
            using var sistema = ChavesLicenca.Publica(publicaDoSistema);
            if (FormatoLicenca.LerDesbloqueio(texto, sistema, out _) is null)
                throw new InvalidOperationException("A chave deste computador não é a embutida no sistema LAMGest: o sistema recusaria este código.");
        }
        return texto;
    }

    private string FicheiroSequencia => Path.Combine(Pasta, "estado-sequencia.txt");

    /// <summary>
    /// Estado do cliente assinado (suspenso ou activo), para publicar no DNS. A sequência cresce sempre (milissegundos UTC, ou a última + 1
    /// se o relógio deste computador recuar): o sistema do cliente recusa publicações mais antigas do que a última que recebeu.
    /// Com <paramref name="limite"/>, as licenças emitidas antes de <paramref name="limiteOrdem"/> terminam nessa data (mudança de plano).
    /// </summary>
    public string EstadoCliente(string nuit, bool suspenso, DateOnly? limite = null, long? limiteOrdem = null)
    {
        nuit = nuit.Trim();
        if (!FormatoLicenca.NuitValido(nuit))
            throw new ArgumentException("O NUIT tem 9 algarismos.");
        var agora = DateTime.UtcNow;
        var sequencia = ProximaSequencia(agora);
        using var chave = CarregarChave();
        var texto = FormatoLicenca.CodificarEstado(new DadosEstadoCliente(nuit, suspenso, sequencia,
            new DateTime(agora.Ticks - agora.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc), Limite: limite, LimiteOrdem: limiteOrdem), chave);
        if (publicaDoSistema is not null)
        {
            using var sistema = ChavesLicenca.Publica(publicaDoSistema);
            if (FormatoLicenca.LerEstado(texto, sistema, out _) is null)
                throw new InvalidOperationException("A chave deste computador não é a embutida no sistema LAMGest: o sistema recusaria este estado.");
        }
        return texto;
    }

    /// <summary>Número que só sobe (publicações do estado e ordem das licenças), guardado na pasta de dados.</summary>
    private long ProximaSequencia(DateTime agoraUtc)
    {
        var anterior = File.Exists(FicheiroSequencia) && long.TryParse(File.ReadAllText(FicheiroSequencia).Trim(), out var a) ? a : 0;
        var sequencia = Math.Max(new DateTimeOffset(agoraUtc).ToUnixTimeMilliseconds(), anterior + 1);
        Directory.CreateDirectory(Pasta);
        File.WriteAllText(FicheiroSequencia, sequencia.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return sequencia;
    }

    /// <summary>Um estabelecimento por NUIT, com a última licença emitida.</summary>
    public IReadOnlyList<LicencaEmitida> Estabelecimentos() =>
        [.. Registo().GroupBy(l => l.Dados.Nuit).Select(g => g.OrderBy(l => l.EmitidaEmUtc).Last()).OrderBy(l => l.Dados.Nome, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Validade sugerida para renovar: mais um ano a partir do fim da licença actual (ou de hoje, se já expirou).</summary>
    public static DateOnly ValidadeRenovacao(DateOnly validaAteActual, DateOnly hoje) =>
        (validaAteActual > hoje ? validaAteActual : hoje).AddYears(1);
}
