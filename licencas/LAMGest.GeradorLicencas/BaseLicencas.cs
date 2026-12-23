using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Licenciamento;
using Microsoft.Data.SqlClient;

namespace LAMGest.GeradorLicencas;

/// <summary><see cref="ValidaAte"/>: fim do período coberto (a última licença ou o último pagamento válido, o que for mais tarde).</summary>
/// <see cref="Tolerancia"/>: a da licença em vigor. <see cref="Limite"/>/<see cref="LimiteOrdem"/>: fim mais cedo, publicado para as licenças
/// emitidas antes de uma mudança de plano a meio do período. <see cref="Bloqueado"/>: contrato cancelado com o sistema bloqueado já.
/// <see cref="ModulosExcluidos"/>: módulos opcionais que o cliente não tem (vão em todas as licenças emitidas para ele); vazio = todos.</summary>
public sealed record ClienteResumo(int Id, string Nome, string Nuit, string? Contacto, Plano Plano, decimal ValorMensal, EstadoCliente Estado,
    string? Observacoes, DateOnly? ValidaAte, DateOnly? UltimoPagamento, IReadOnlyList<string>? ModulosExcluidos = null,
    int Tolerancia = RegrasCobranca.DiasToleranciaSistema, DateTime? ApagadoEmUtc = null, bool Bloqueado = false, DateOnly? Limite = null, long? LimiteOrdem = null)
{
    public bool Apagado => ApagadoEmUtc is not null;

    /// <summary>O sistema do cliente deve estar bloqueado pela internet: suspenso, ou cancelado com bloqueio.</summary>
    public bool DeveBloquear => Estado == EstadoCliente.Suspenso || (Estado == EstadoCliente.Cancelado && Bloqueado);

    /// <summary>Só sai da lista quem já não usa o sistema: contrato cancelado, ou nunca teve licença nem pagamento.</summary>
    public bool PodeApagar => !Apagado && (Estado == EstadoCliente.Cancelado || ValidaAte is null);
}

public sealed record PagamentoRegisto(int Id, DateOnly Data, decimal Valor, int Meses, string? Referencia, DateOnly PeriodoAte,
    bool Anulado, string? MotivoAnulacao, string RegistadoPor, int Quinzenas = 0, bool Substituido = false);

public sealed record LicencaRegisto(int Id, Guid LicencaId, DateOnly EmitidaEm, DateOnly ValidaAte, string Texto, int? PagamentoId,
    string? Observacoes, DateTime EmitidaEmUtc, string EmitidaPor, bool Substituida = false);

/// <summary>Link (acesso remoto) de um cliente: túnel na Cloudflare e endereço. O token não se guarda (pede-se à Cloudflare quando é preciso).</summary>
public sealed record AcessoRemotoRegisto(int Id, string TunelId, string Endereco, DateTime CriadoEmUtc, string CriadoPor);

public sealed record EventoHistorico(DateTime DataUtc, string Accao, string Detalhe, string Utilizador);

/// <summary>
/// Instância do SQL Server e nome da base escolhidos neste computador (ficheiro base.json na pasta de dados).
/// Sem <see cref="Utilizador"/>: autenticação do Windows. Com ele (ex.: sa): a palavra-passe fica guardada cifrada pelo Windows
/// para este utilizador (DPAPI), nunca em claro.
/// </summary>
public sealed record LigacaoBase(string Instancia, string Base, string? Utilizador = null, string? SenhaCifrada = null)
{
    public const string BasePadrao = "LAMGestLicencas";
    private const string Ficheiro = "base.json";
    private static readonly byte[] Entropia = "LAMGest.Licencas.Base"u8.ToArray();

    /// <summary>Ligação com utilizador do SQL Server (a palavra-passe é cifrada já aqui).</summary>
    public static LigacaoBase ComUtilizador(string instancia, string baseDados, string utilizador, string senha) =>
        new(instancia, baseDados, utilizador.Trim(), Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes(senha), Entropia, System.Security.Cryptography.DataProtectionScope.CurrentUser)));

    /// <summary>Palavra-passe do utilizador do SQL Server (null com autenticação do Windows).</summary>
    public string? Senha() => SenhaCifrada is null ? null : System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(
        Convert.FromBase64String(SenhaCifrada), Entropia, System.Security.Cryptography.DataProtectionScope.CurrentUser));

    /// <summary>
    /// Instâncias do SQL Server instaladas neste computador (registo do Windows): «.» para a predefinida, «.\NOME» para as outras.
    /// </summary>
    public static IReadOnlyList<string> InstanciasLocais()
    {
        var lista = new List<string>();
        foreach (var vista in new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
        {
            try
            {
                using var raiz = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, vista);
                using var chave = raiz.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL");
                foreach (var nome in chave?.GetValueNames() ?? [])
                    lista.Add(nome.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase) ? "." : @".\" + nome);
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Sem acesso ao registo: escreve-se a instância à mão.
            }
        }
        return [.. lista.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }

    public static LigacaoBase? Ler(string pasta)
    {
        var f = Path.Combine(pasta, Ficheiro);
        return File.Exists(f) ? JsonSerializer.Deserialize<LigacaoBase>(File.ReadAllText(f)) : null;
    }

    public void Gravar(string pasta)
    {
        Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(pasta, Ficheiro), JsonSerializer.Serialize(this));
    }
}

/// <summary>
/// Base de dados do fabricante (SQL Server, autenticação do Windows): clientes, pagamentos, licenças emitidas e histórico.
/// Nada se apaga: um pagamento errado é anulado; um cliente «apagado» só sai da lista; o histórico só recebe linhas novas.
/// </summary>
public sealed class BaseLicencas
{
    /// <summary>2: plano quinzenal, licenças substituídas e clientes fora da lista (um gerador antigo leria mal estes dados: recusa a base).</summary>
    private const int VersaoEsquema = 2;
    private readonly string ligacao;
    private readonly string ligacaoMaster;
    private readonly string nomeBase;
    private readonly string utilizador;

    public BaseLicencas(LigacaoBase destino, string? utilizador = null)
    {
        nomeBase = ValidarNome(destino.Base);
        if (string.IsNullOrWhiteSpace(destino.Instancia))
            throw new ArgumentException("Indique a instância do SQL Server (ex.: .\\SQLEXPRESS).");
        var b = new SqlConnectionStringBuilder
        {
            DataSource = destino.Instancia.Trim(),
            TrustServerCertificate = true,
            ConnectTimeout = 15,
            ApplicationName = "LAMGest-Licencas",
        };
        if (string.IsNullOrWhiteSpace(destino.Utilizador))
            b.IntegratedSecurity = true;
        else
        {
            b.UserID = destino.Utilizador;
            b.Password = destino.Senha() ?? "";
        }
        Autenticacao = string.IsNullOrWhiteSpace(destino.Utilizador) ? "autenticação do Windows" : $"utilizador {destino.Utilizador}";
        b.InitialCatalog = "master";
        ligacaoMaster = b.ConnectionString;
        b.InitialCatalog = nomeBase;
        ligacao = b.ConnectionString;
        this.utilizador = utilizador ?? Environment.UserDomainName + "\\" + Environment.UserName;
    }

    public string NomeBase => nomeBase;

    /// <summary>Como entra no SQL Server (para as mensagens).</summary>
    public string Autenticacao { get; }

    /// <summary>
    /// Mensagem clara para os erros mais comuns da ligação (sem permissão para criar a base, palavra-passe errada, instância parada).
    /// </summary>
    public static string ExplicarErro(Exception ex) => ex is SqlException sql ? sql.Number switch
    {
        262 or 1801 when sql.Message.Contains("CREATE DATABASE", StringComparison.OrdinalIgnoreCase) =>
            "A sua conta do Windows não tem permissão para criar bases de dados neste SQL Server.\n\n" +
            "Escolha «Utilizador do SQL Server» e entre com o sa (ou outro administrador do SQL Server).",
        262 => "Sem permissão no SQL Server: " + sql.Message,
        18456 => "O SQL Server recusou o utilizador ou a palavra-passe (ou não aceita utilizadores do SQL Server: active a autenticação mista).",
        4060 => "Sem acesso à base de licenças com este utilizador: " + sql.Message,
        -1 or 2 or 53 or 26 => "Não encontrei a instância do SQL Server. Confirme o nome (ex.: .\\SQLEXPRESS) e se o serviço do SQL Server está a correr.",
        _ => sql.Message,
    } : ex.Message;

    /// <summary>Só letras, algarismos e _; nunca a base de outro sistema.</summary>
    public static string ValidarNome(string nome)
    {
        nome = nome.Trim();
        if (!Regex.IsMatch(nome, "^[A-Za-z][A-Za-z0-9_]{0,99}$"))
            throw new ArgumentException("Nome da base inválido (letras, algarismos e _).");
        if (nome.Contains("MZullo", StringComparison.OrdinalIgnoreCase) || nome.Equals("LAMGestRestaurantDB", StringComparison.OrdinalIgnoreCase)
            || nome is "master" or "model" or "msdb" or "tempdb")
            throw new ArgumentException($"A base «{nome}» pertence a outro sistema. Use uma base própria (ex.: {LigacaoBase.BasePadrao}).");
        return nome;
    }

    // ---------------------------------------------------------------- Esquema

    /// <summary>Cria a base e as tabelas (se ainda não existirem). Nunca altera nem apaga dados.</summary>
    public void Preparar()
    {
        using (var c = new SqlConnection(ligacaoMaster))
        {
            c.Open();
            using var cmd = new SqlCommand($"IF DB_ID(@nome) IS NULL CREATE DATABASE [{nomeBase}]", c);
            cmd.Parameters.AddWithValue("@nome", nomeBase);
            cmd.ExecuteNonQuery();
        }
        using var con = Abrir();
        Executar(con, null, """
            IF OBJECT_ID('dbo.Esquema') IS NULL
                CREATE TABLE dbo.Esquema (Versao int NOT NULL);
            IF OBJECT_ID('dbo.Clientes') IS NULL
                CREATE TABLE dbo.Clientes (
                    Id int IDENTITY PRIMARY KEY,
                    Nome nvarchar(150) NOT NULL,
                    Nuit char(9) NOT NULL CONSTRAINT UQ_Clientes_Nuit UNIQUE,
                    Contacto nvarchar(200) NULL,
                    Plano int NOT NULL,
                    ValorMensal decimal(18,2) NOT NULL,
                    Estado int NOT NULL,
                    Observacoes nvarchar(1000) NULL,
                    CriadoEmUtc datetime2 NOT NULL);
            IF OBJECT_ID('dbo.Pagamentos') IS NULL
                CREATE TABLE dbo.Pagamentos (
                    Id int IDENTITY PRIMARY KEY,
                    ClienteId int NOT NULL REFERENCES dbo.Clientes(Id),
                    Data date NOT NULL,
                    Valor decimal(18,2) NOT NULL,
                    Meses int NOT NULL,
                    Referencia nvarchar(100) NULL,
                    PeriodoAte date NOT NULL,
                    Anulado bit NOT NULL DEFAULT 0,
                    MotivoAnulacao nvarchar(500) NULL,
                    RegistadoEmUtc datetime2 NOT NULL,
                    RegistadoPor nvarchar(100) NOT NULL);
            IF OBJECT_ID('dbo.Licencas') IS NULL
                CREATE TABLE dbo.Licencas (
                    Id int IDENTITY PRIMARY KEY,
                    LicencaId uniqueidentifier NOT NULL CONSTRAINT UQ_Licencas_LicencaId UNIQUE,
                    ClienteId int NOT NULL REFERENCES dbo.Clientes(Id),
                    PagamentoId int NULL REFERENCES dbo.Pagamentos(Id),
                    EmitidaEm date NOT NULL,
                    ValidaAte date NOT NULL,
                    Texto nvarchar(max) NOT NULL,
                    Observacoes nvarchar(500) NULL,
                    EmitidaEmUtc datetime2 NOT NULL,
                    EmitidaPor nvarchar(100) NOT NULL);
            IF OBJECT_ID('dbo.Historico') IS NULL
                CREATE TABLE dbo.Historico (
                    Id bigint IDENTITY PRIMARY KEY,
                    ClienteId int NULL REFERENCES dbo.Clientes(Id),
                    Accao nvarchar(50) NOT NULL,
                    Detalhe nvarchar(1000) NOT NULL,
                    DataUtc datetime2 NOT NULL,
                    Utilizador nvarchar(100) NOT NULL);
            IF OBJECT_ID('dbo.TR_Historico_SoInsercao') IS NULL
                EXEC('CREATE TRIGGER dbo.TR_Historico_SoInsercao ON dbo.Historico INSTEAD OF UPDATE, DELETE AS
                      THROW 50001, ''O histórico só recebe linhas novas.'', 1;');
            IF OBJECT_ID('dbo.AcessosRemotos') IS NULL
                CREATE TABLE dbo.AcessosRemotos (
                    Id int IDENTITY PRIMARY KEY,
                    ClienteId int NOT NULL REFERENCES dbo.Clientes(Id),
                    TunelId nvarchar(64) NOT NULL,
                    Endereco nvarchar(253) NOT NULL,
                    CriadoEmUtc datetime2 NOT NULL,
                    CriadoPor nvarchar(100) NOT NULL,
                    ApagadoEmUtc datetime2 NULL);
            IF COL_LENGTH('dbo.Clientes', 'ModulosExcluidos') IS NULL
                ALTER TABLE dbo.Clientes ADD ModulosExcluidos nvarchar(400) NULL;
            IF COL_LENGTH('dbo.Clientes', 'ApagadoEmUtc') IS NULL
                ALTER TABLE dbo.Clientes ADD ApagadoEmUtc datetime2 NULL;
            IF COL_LENGTH('dbo.Clientes', 'CanceladoBloqueado') IS NULL
                ALTER TABLE dbo.Clientes ADD CanceladoBloqueado bit NOT NULL CONSTRAINT DF_Clientes_CanceladoBloqueado DEFAULT 0;
            IF COL_LENGTH('dbo.Clientes', 'LimiteValidade') IS NULL
                ALTER TABLE dbo.Clientes ADD LimiteValidade date NULL, LimiteOrdem bigint NULL;
            IF COL_LENGTH('dbo.Pagamentos', 'Quinzenas') IS NULL
                ALTER TABLE dbo.Pagamentos ADD Quinzenas int NOT NULL CONSTRAINT DF_Pagamentos_Quinzenas DEFAULT 0;
            IF COL_LENGTH('dbo.Pagamentos', 'Substituido') IS NULL
                ALTER TABLE dbo.Pagamentos ADD Substituido bit NOT NULL CONSTRAINT DF_Pagamentos_Substituido DEFAULT 0;
            IF COL_LENGTH('dbo.Licencas', 'Substituida') IS NULL
                ALTER TABLE dbo.Licencas ADD Substituida bit NOT NULL CONSTRAINT DF_Licencas_Substituida DEFAULT 0;
            IF COL_LENGTH('dbo.Licencas', 'Tolerancia') IS NULL
                ALTER TABLE dbo.Licencas ADD Tolerancia int NULL;
            IF ISNULL((SELECT MAX(Versao) FROM dbo.Esquema), 0) < 2 INSERT dbo.Esquema (Versao) VALUES (2);
            """);
        var versao = (int)Escalar(con, null, "SELECT MAX(Versao) FROM dbo.Esquema")!;
        if (versao > VersaoEsquema)
            throw new InvalidOperationException("A base é de uma versão mais recente do gerador. Actualize o LAMGest-Licencas.");
    }

    private SqlConnection Abrir()
    {
        var c = new SqlConnection(ligacao);
        c.Open();
        return c;
    }

    private static void Executar(SqlConnection c, SqlTransaction? t, string sql, params (string Nome, object? Valor)[] p)
    {
        using var cmd = Comando(c, t, sql, p);
        cmd.ExecuteNonQuery();
    }

    private static object? Escalar(SqlConnection c, SqlTransaction? t, string sql, params (string Nome, object? Valor)[] p)
    {
        using var cmd = Comando(c, t, sql, p);
        var r = cmd.ExecuteScalar();
        return r is DBNull ? null : r;
    }

    private static SqlCommand Comando(SqlConnection c, SqlTransaction? t, string sql, (string Nome, object? Valor)[] p)
    {
        var cmd = new SqlCommand(sql, c, t);
        foreach (var (nome, valor) in p)
            cmd.Parameters.Add(Parametro(nome, valor));
        return cmd;
    }

    private static SqlParameter Parametro(string nome, object? valor) => valor switch
    {
        DateOnly d => new SqlParameter(nome, SqlDbType.Date) { Value = d.ToDateTime(TimeOnly.MinValue) },
        decimal m => new SqlParameter(nome, SqlDbType.Decimal) { Precision = 18, Scale = 2, Value = m },
        string s => new SqlParameter(nome, SqlDbType.NVarChar, Math.Max(s.Length, 1)) { Value = s },
        null => new SqlParameter(nome, DBNull.Value),
        _ => new SqlParameter(nome, valor),
    };

    private static List<T> Ler<T>(SqlConnection c, string sql, Func<SqlDataReader, T> linha, params (string Nome, object? Valor)[] p)
    {
        using var cmd = Comando(c, null, sql, p);
        using var r = cmd.ExecuteReader();
        var lista = new List<T>();
        while (r.Read())
            lista.Add(linha(r));
        return lista;
    }

    private static DateOnly Data(SqlDataReader r, int i) => DateOnly.FromDateTime(r.GetDateTime(i));
    private static DateOnly? DataOuNada(SqlDataReader r, int i) => r.IsDBNull(i) ? null : DateOnly.FromDateTime(r.GetDateTime(i));
    private static string? TextoOuNada(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void Registar(SqlConnection c, SqlTransaction? t, int? clienteId, string accao, string detalhe) =>
        Executar(c, t, "INSERT dbo.Historico (ClienteId, Accao, Detalhe, DataUtc, Utilizador) VALUES (@c, @a, @d, SYSUTCDATETIME(), @u)",
            ("@c", clienteId), ("@a", accao), ("@d", detalhe.Length > 1000 ? detalhe[..1000] : detalhe), ("@u", utilizador));

    // ---------------------------------------------------------------- Clientes

    /// <summary>Clientes da lista; com <paramref name="incluirApagados"/>, também os que foram retirados dela.</summary>
    public IReadOnlyList<ClienteResumo> Clientes(bool incluirApagados = false)
    {
        using var c = Abrir();
        return Ler(c, """
            SELECT c.Id, c.Nome, c.Nuit, c.Contacto, c.Plano, c.ValorMensal, c.Estado, c.Observacoes,
                   CASE WHEN x.Licenca IS NULL OR x.Pago > x.Licenca THEN x.Pago ELSE x.Licenca END,
                   (SELECT MAX(p.Data) FROM dbo.Pagamentos p WHERE p.ClienteId = c.Id AND p.Anulado = 0),
                   c.ModulosExcluidos,
                   (SELECT TOP 1 l.Tolerancia FROM dbo.Licencas l WHERE l.ClienteId = c.Id AND l.Substituida = 0 ORDER BY l.ValidaAte DESC, l.Id DESC),
                   c.ApagadoEmUtc, c.CanceladoBloqueado, c.LimiteValidade, c.LimiteOrdem
            FROM dbo.Clientes c
            CROSS APPLY (SELECT (SELECT MAX(l.ValidaAte) FROM dbo.Licencas l WHERE l.ClienteId = c.Id AND l.Substituida = 0) AS Licenca,
                                (SELECT MAX(p.PeriodoAte) FROM dbo.Pagamentos p WHERE p.ClienteId = c.Id AND p.Anulado = 0 AND p.Substituido = 0) AS Pago) x
            WHERE @todos = 1 OR c.ApagadoEmUtc IS NULL
            ORDER BY c.Nome
            """, r => new ClienteResumo(r.GetInt32(0), r.GetString(1), r.GetString(2), TextoOuNada(r, 3), (Plano)r.GetInt32(4), r.GetDecimal(5),
                (EstadoCliente)r.GetInt32(6), TextoOuNada(r, 7), DataOuNada(r, 8), DataOuNada(r, 9), LerModulos(TextoOuNada(r, 10)),
                r.IsDBNull(11) ? RegrasCobranca.DiasToleranciaSistema : r.GetInt32(11), r.IsDBNull(12) ? null : DateTime.SpecifyKind(r.GetDateTime(12), DateTimeKind.Utc),
                r.GetBoolean(13), DataOuNada(r, 14), r.IsDBNull(15) ? null : r.GetInt64(15)), ("@todos", incluirApagados ? 1 : 0));
    }

    public ClienteResumo Cliente(int id) =>
        Clientes(incluirApagados: true).FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("Cliente não encontrado.");

    private static (string Nome, string Nuit) ValidarCliente(string nome, string nuit, decimal valorMensal)
    {
        nome = nome.Trim();
        nuit = nuit.Trim();
        if (nome.Length is < 2 or > 150)
            throw new ArgumentException("Indique o nome comercial (2 a 150 caracteres).");
        if (!FormatoLicenca.NuitValido(nuit))
            throw new ArgumentException("O NUIT tem 9 algarismos.");
        if (valorMensal < 0 || decimal.Round(valorMensal, 2) != valorMensal)
            throw new ArgumentException("Valor por mês inválido.");
        return (nome, nuit);
    }

    /// <summary>Módulos guardados como «cartoes,reservas» (só os códigos conhecidos, ordenados).</summary>
    private static IReadOnlyList<string>? LerModulos(string? texto) =>
        texto?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } m ? m : null;

    private static string? GuardarModulos(IReadOnlyList<string>? modulos)
    {
        if (modulos?.FirstOrDefault(m => ModulosLicenca.Todos.All(t => t.Codigo != m)) is { } desconhecido)
            throw new ArgumentException($"Módulo desconhecido: {desconhecido}.");
        if (modulos is { Count: > 0 } && modulos.Distinct().Count() == ModulosLicenca.Todos.Count)
            throw new ArgumentException("Deixe pelo menos um módulo opcional incluído (ou inclua todos).");
        return modulos is { Count: > 0 } ? string.Join(',', modulos.Distinct().Order(StringComparer.Ordinal)) : null;
    }

    private static string DescreverModulos(string? guardado) =>
        guardado is null ? "todos os módulos" : "sem " + string.Join(", ", guardado.Split(',').Select(ModulosLicenca.Nome));

    public int CriarCliente(string nome, string nuit, string? contacto, Plano plano, decimal valorMensal, string? observacoes,
        IReadOnlyList<string>? modulosExcluidos = null)
    {
        (nome, nuit) = ValidarCliente(nome, nuit, valorMensal);
        var modulos = GuardarModulos(modulosExcluidos);
        using var c = Abrir();
        using var t = c.BeginTransaction();
        if (Escalar(c, t, "SELECT Nome FROM dbo.Clientes WHERE Nuit = @n", ("@n", nuit)) is string existente)
            throw new InvalidOperationException($"O NUIT {nuit} já é do cliente «{existente}»." +
                (ClienteApagado(nuit) is null ? "" : " Está fora da lista: reponha-o no filtro «Apagados»."));
        var id = (int)Escalar(c, t, """
            INSERT dbo.Clientes (Nome, Nuit, Contacto, Plano, ValorMensal, Estado, Observacoes, CriadoEmUtc, ModulosExcluidos)
            OUTPUT INSERTED.Id VALUES (@nome, @nuit, @contacto, @plano, @valor, 0, @obs, SYSUTCDATETIME(), @mod)
            """, ("@nome", nome), ("@nuit", nuit), ("@contacto", Limpo(contacto)), ("@plano", (int)plano), ("@valor", valorMensal), ("@obs", Limpo(observacoes)),
            ("@mod", modulos))!;
        Registar(c, t, id, "cliente.criar", $"{nome} (NUIT {nuit}), {plano}, {RegrasCobranca.Valor(valorMensal)}/mês, {DescreverModulos(modulos)}");
        t.Commit();
        return id;
    }

    /// <summary>Altera os dados do cliente (o NUIT não muda: é o da licença).</summary>
    /// <summary>Os módulos valem para as próximas licenças (emita uma nova para o sistema do cliente mudar já).</summary>
    public void AlterarCliente(int id, string nome, string? contacto, Plano plano, decimal valorMensal, string? observacoes,
        IReadOnlyList<string>? modulosExcluidos = null)
    {
        var actual = Cliente(id);
        (nome, _) = ValidarCliente(nome, actual.Nuit, valorMensal);
        var modulos = GuardarModulos(modulosExcluidos);
        var antes = GuardarModulos(actual.ModulosExcluidos);
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.Clientes SET Nome = @nome, Contacto = @contacto, Plano = @plano, ValorMensal = @valor, Observacoes = @obs, ModulosExcluidos = @mod WHERE Id = @id",
            ("@nome", nome), ("@contacto", Limpo(contacto)), ("@plano", (int)plano), ("@valor", valorMensal), ("@obs", Limpo(observacoes)), ("@mod", modulos), ("@id", id));
        Registar(c, t, id, "cliente.alterar",
            $"{actual.Nome} → {nome}; {actual.Plano} → {plano}; {RegrasCobranca.Valor(actual.ValorMensal)} → {RegrasCobranca.Valor(valorMensal)}/mês" +
            (antes == modulos ? "" : $"; módulos: {DescreverModulos(antes)} → {DescreverModulos(modulos)}"));
        t.Commit();
    }

    /// <summary>
    /// Suspende (ex.: falta de pagamento), reactiva (também um contrato cancelado) ou cancela. Exige o motivo; fica no histórico.
    /// <paramref name="bloquear"/>, ao cancelar: o sistema do cliente fica bloqueado já, em vez de trabalhar até ao fim do período pago.
    /// </summary>
    public void MudarEstado(int id, EstadoCliente novo, string motivo, bool bloquear = false)
    {
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo.");
        var actual = Cliente(id);
        ExigirNaLista(actual);
        if (actual.Estado == novo)
            throw new InvalidOperationException($"O cliente já está {novo.ToString().ToLowerInvariant()}.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.Clientes SET Estado = @e, CanceladoBloqueado = @b WHERE Id = @id", ("@e", (int)novo),
            ("@b", bloquear && novo == EstadoCliente.Cancelado), ("@id", id));
        Registar(c, t, id, novo switch { EstadoCliente.Suspenso => "cliente.suspender", EstadoCliente.Cancelado => "cliente.cancelar", _ => "cliente.reactivar" },
            $"{actual.Estado} → {novo}{(novo != EstadoCliente.Cancelado ? "" : bloquear ? " (sistema bloqueado já)" : " (trabalha até ao fim do período pago)")}: {motivo}");
        t.Commit();
    }

    /// <summary>
    /// Retira o cliente da lista e dos totais (contrato cancelado, ou que nunca teve licença). Os pagamentos, licenças e histórico ficam
    /// na base e <see cref="ReporCliente"/> volta a mostrá-lo.
    /// </summary>
    public void ApagarCliente(int id, string motivo)
    {
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo.");
        var actual = Cliente(id);
        ExigirNaLista(actual);
        if (!actual.PodeApagar)
            throw new InvalidOperationException($"«{actual.Nome}» ainda tem contrato. Cancele o contrato antes de o apagar da lista.");
        if (AcessoRemoto(id) is { } remoto)
            throw new InvalidOperationException($"«{actual.Nome}» ainda tem o link https://{remoto.Endereco}. Apague primeiro o acesso remoto.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.Clientes SET ApagadoEmUtc = SYSUTCDATETIME() WHERE Id = @id", ("@id", id));
        Registar(c, t, id, "cliente.apagar", $"Retirado da lista: {motivo}");
        t.Commit();
    }

    /// <summary>Volta a pôr na lista um cliente apagado, com o estado que tinha.</summary>
    public void ReporCliente(int id)
    {
        var actual = Cliente(id);
        if (!actual.Apagado)
            throw new InvalidOperationException($"«{actual.Nome}» já está na lista.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.Clientes SET ApagadoEmUtc = NULL WHERE Id = @id", ("@id", id));
        Registar(c, t, id, "cliente.repor", "De volta à lista");
        t.Commit();
    }

    /// <summary>Cliente apagado da lista com este NUIT (para propor repô-lo em vez de criar outro), ou null.</summary>
    public ClienteResumo? ClienteApagado(string nuit) => Clientes(incluirApagados: true).FirstOrDefault(x => x.Apagado && x.Nuit == nuit.Trim());

    private static void ExigirNaLista(ClienteResumo cliente)
    {
        if (cliente.Apagado)
            throw new InvalidOperationException($"«{cliente.Nome}» foi apagado da lista: reponha-o primeiro.");
    }

    /// <summary>
    /// Muda o plano (e o valor por mês). Normalmente vale a partir do próximo pagamento. Com <paramref name="ja"/>, emite uma licença mais
    /// curta que substitui a actual: termina no fim do período do plano novo em curso (<see cref="RegrasCobranca.FimEncurtado"/>).
    /// </summary>
    public LicencaEmitida? MudarPlano(ArmazemLicencas armazem, int id, Plano novo, decimal valorMensal, bool ja, DateOnly hoje)
    {
        var cliente = Cliente(id);
        ExigirNaLista(cliente);
        if (cliente.Estado == EstadoCliente.Cancelado)
            throw new InvalidOperationException("O contrato está cancelado: reactive-o antes de mudar o plano.");
        if (cliente.Plano == novo)
            throw new InvalidOperationException("O cliente já tem esse plano.");
        if (valorMensal < 0 || decimal.Round(valorMensal, 2) != valorMensal)
            throw new ArgumentException("Valor por mês inválido.");
        (DateOnly Fim, int Meses, int Quinzenas)? corte = null;
        if (ja)
        {
            ExigirActivo(cliente);
            corte = RegrasCobranca.FimEncurtado(cliente.ValidaAte, novo, hoje)
                ?? throw new InvalidOperationException("Não sobra nenhum período inteiro do plano novo: mude o plano no fim do período pago.");
        }

        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.Clientes SET Plano = @p, ValorMensal = @v WHERE Id = @id", ("@p", (int)novo), ("@v", valorMensal), ("@id", id));
        var detalhe = $"{cliente.Plano} → {novo}; {RegrasCobranca.Valor(cliente.ValorMensal)} → {RegrasCobranca.Valor(valorMensal)}/mês; ";
        LicencaEmitida? licenca = null;
        if (corte is { } k)
        {
            licenca = armazem.Emitir(cliente.Nome, cliente.Nuit, k.Fim, hoje, $"Mudança de plano ({cliente.Plano} → {novo})", cliente.ModulosExcluidos,
                RegrasCobranca.ToleranciaDe(novo), substitui: true);
            GuardarSubstituta(c, t, id, licenca);
            detalhe += $"já: fim {cliente.ValidaAte:dd/MM/yyyy} → {k.Fim:dd/MM/yyyy}; não usado: {RegrasCobranca.DescreverPeriodo(k.Meses, k.Quinzenas)}, " +
                       RegrasCobranca.Valor(RegrasCobranca.ValorSugerido(cliente.ValorMensal, k.Meses, k.Quinzenas));
        }
        else
            detalhe += cliente.ValidaAte is { } v && v > hoje ? $"no fim do período pago ({v:dd/MM/yyyy})" : "a partir do próximo pagamento";
        Registar(c, t, id, "cliente.mudar-plano", detalhe);
        t.Commit();
        return licenca;
    }

    // ---------------------------------------------------------------- Pagamentos e licenças

    private static void ExigirActivo(ClienteResumo cliente)
    {
        ExigirNaLista(cliente);
        if (cliente.Estado != EstadoCliente.Activo)
            throw new InvalidOperationException($"O cliente «{cliente.Nome}» está {cliente.Estado.ToString().ToLowerInvariant()}: reactive-o antes de emitir licenças.");
    }

    /// <summary>
    /// Regista o pagamento e emite logo a licença até ao fim do período pago (tudo ou nada). Um pagamento antigo, cujo período já
    /// terminou, fica só registado (sem licença: já não serviria).
    /// </summary>
    public (PagamentoRegisto Pagamento, LicencaEmitida? Licenca) RegistarPagamento(ArmazemLicencas armazem, int clienteId, DateOnly data, decimal valor,
        int meses, string? referencia, DateOnly hoje, int quinzenas = 0)
    {
        var cliente = Cliente(clienteId);
        ExigirActivo(cliente);
        if (valor <= 0 || decimal.Round(valor, 2) != valor)
            throw new ArgumentException("Indique o valor pago.");
        if (data > hoje)
            throw new ArgumentException("A data do pagamento não pode ser depois de hoje.");
        var periodoAte = RegrasCobranca.NovaValidade(cliente.ValidaAte, data, meses, quinzenas, cliente.Tolerancia);

        using var c = Abrir();
        using var t = c.BeginTransaction();
        var id = (int)Escalar(c, t, """
            INSERT dbo.Pagamentos (ClienteId, Data, Valor, Meses, Quinzenas, Referencia, PeriodoAte, RegistadoEmUtc, RegistadoPor)
            OUTPUT INSERTED.Id VALUES (@c, @d, @v, @m, @q, @r, @ate, SYSUTCDATETIME(), @u)
            """, ("@q", quinzenas), ("@c", clienteId), ("@d", data), ("@v", valor), ("@m", meses), ("@r", Limpo(referencia)), ("@ate", periodoAte), ("@u", utilizador))!;
        Registar(c, t, clienteId, "pagamento.registar",
            $"{RegrasCobranca.Valor(valor)} em {data:dd/MM/yyyy}, {RegrasCobranca.DescreverPeriodo(meses, quinzenas)}{(Limpo(referencia) is { } r ? $", ref. {r}" : "")}; pago até {periodoAte:dd/MM/yyyy}");
        LicencaEmitida? licenca = null;
        if (periodoAte > hoje)
        {
            licenca = armazem.Emitir(cliente.Nome, cliente.Nuit, periodoAte, hoje, $"Pagamento {id}", cliente.ModulosExcluidos, RegrasCobranca.ToleranciaDe(cliente.Plano));
            GuardarLicenca(c, t, clienteId, id, licenca);
        }
        t.Commit();
        return (new PagamentoRegisto(id, data, valor, meses, Limpo(referencia), periodoAte, false, null, utilizador, quinzenas), licenca);
    }

    /// <summary>Guarda uma licença mais curta no lugar das anteriores: deixam de contar e o fim novo passa a ser publicado para elas.</summary>
    private void GuardarSubstituta(SqlConnection c, SqlTransaction t, int clienteId, LicencaEmitida licenca)
    {
        Executar(c, t, """
            UPDATE dbo.Licencas SET Substituida = 1 WHERE ClienteId = @id;
            UPDATE dbo.Pagamentos SET Substituido = 1 WHERE ClienteId = @id AND Anulado = 0;
            UPDATE dbo.Clientes SET LimiteValidade = @fim, LimiteOrdem = @ordem WHERE Id = @id;
            """, ("@id", clienteId), ("@fim", licenca.Dados.ValidaAte), ("@ordem", licenca.Dados.Ordem));
        GuardarLicenca(c, t, clienteId, null, licenca);
    }

    /// <summary>
    /// Licença sem pagamento (teste, oferta, contrato pago por fora). Exige o motivo. Uma que termine antes da que está em uso só serve no
    /// sistema do cliente como substituta: <paramref name="substituir"/> confirma que é essa a intenção.
    /// </summary>
    public LicencaEmitida EmitirSemPagamento(ArmazemLicencas armazem, int clienteId, DateOnly validaAte, string motivo, DateOnly hoje, bool substituir = false)
    {
        var cliente = Cliente(clienteId);
        ExigirActivo(cliente);
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo (ex.: período de teste).");
        var maisCurta = cliente.ValidaAte is { } actual && validaAte < actual;
        if (maisCurta && !substituir)
            throw new InvalidOperationException($"A licença em uso vale até {cliente.ValidaAte:dd/MM/yyyy}: uma que termine antes tem de a substituir.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        var licenca = armazem.Emitir(cliente.Nome, cliente.Nuit, validaAte, hoje, motivo, cliente.ModulosExcluidos, RegrasCobranca.ToleranciaDe(cliente.Plano), substitui: maisCurta);
        if (maisCurta)
        {
            GuardarSubstituta(c, t, clienteId, licenca);
            Registar(c, t, clienteId, "licenca.encurtar", $"Fim {cliente.ValidaAte:dd/MM/yyyy} → {validaAte:dd/MM/yyyy}: {motivo}");
        }
        else
            GuardarLicenca(c, t, clienteId, null, licenca);
        t.Commit();
        return licenca;
    }

    private void GuardarLicenca(SqlConnection c, SqlTransaction t, int clienteId, int? pagamentoId, LicencaEmitida l)
    {
        Executar(c, t, """
            INSERT dbo.Licencas (LicencaId, ClienteId, PagamentoId, EmitidaEm, ValidaAte, Texto, Observacoes, EmitidaEmUtc, EmitidaPor, Tolerancia)
            VALUES (@id, @c, @p, @em, @ate, @texto, @obs, @utc, @u, @tol)
            """, ("@tol", l.Dados.Tolerancia), ("@id", l.Dados.Id), ("@c", clienteId), ("@p", pagamentoId), ("@em", l.Dados.EmitidaEm), ("@ate", l.Dados.ValidaAte),
            ("@texto", l.Texto), ("@obs", l.Observacoes), ("@utc", l.EmitidaEmUtc), ("@u", utilizador));
        Registar(c, t, clienteId, "licenca.emitir", $"Licença {l.Dados.Id} válida até {l.Dados.ValidaAte:dd/MM/yyyy}{(l.Observacoes is { } o ? $" ({o})" : "")}");
    }

    /// <summary>
    /// Código de desbloqueio do relógio para um cliente (pedido mostrado pelo sistema dele). Fica no histórico do cliente com o motivo.
    /// Não exige o cliente activo: um cliente suspenso também pode ter acertado a data.
    /// </summary>
    public string EmitirDesbloqueio(ArmazemLicencas armazem, int clienteId, string pedido, string motivo, DateOnly hoje)
    {
        var cliente = Cliente(clienteId);
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo (ex.: relógio adiantado por engano em 30/11).");
        var codigo = armazem.EmitirDesbloqueio(cliente.Nuit, pedido, hoje);
        using var c = Abrir();
        Registar(c, null, clienteId, "relogio.desbloquear", $"Pedido {pedido.Trim()}: {motivo}");
        return codigo;
    }

    /// <summary>
    /// Anula um pagamento registado por engano (fica na base, marcado). A licença já emitida com ele continua válida no cliente
    /// até à data dela: o sistema não tem forma de a retirar antes.
    /// </summary>
    public void AnularPagamento(int pagamentoId, string motivo)
    {
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo da anulação.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        var clienteId = Escalar(c, t, "SELECT ClienteId FROM dbo.Pagamentos WHERE Id = @id AND Anulado = 0", ("@id", pagamentoId)) as int?
            ?? throw new InvalidOperationException("Pagamento não encontrado ou já anulado.");
        Executar(c, t, "UPDATE dbo.Pagamentos SET Anulado = 1, MotivoAnulacao = @m WHERE Id = @id", ("@m", motivo), ("@id", pagamentoId));
        Registar(c, t, clienteId, "pagamento.anular", $"Pagamento {pagamentoId}: {motivo}");
        t.Commit();
    }

    public IReadOnlyList<PagamentoRegisto> Pagamentos(int clienteId)
    {
        using var c = Abrir();
        return Ler(c, """
            SELECT Id, Data, Valor, Meses, Referencia, PeriodoAte, Anulado, MotivoAnulacao, RegistadoPor, Quinzenas, Substituido
            FROM dbo.Pagamentos WHERE ClienteId = @c ORDER BY Data DESC, Id DESC
            """, r => new PagamentoRegisto(r.GetInt32(0), Data(r, 1), r.GetDecimal(2), r.GetInt32(3), TextoOuNada(r, 4), Data(r, 5), r.GetBoolean(6),
                TextoOuNada(r, 7), r.GetString(8), r.GetInt32(9), r.GetBoolean(10)), ("@c", clienteId));
    }

    public IReadOnlyList<LicencaRegisto> Licencas(int clienteId)
    {
        using var c = Abrir();
        return Ler(c, """
            SELECT Id, LicencaId, EmitidaEm, ValidaAte, Texto, PagamentoId, Observacoes, EmitidaEmUtc, EmitidaPor, Substituida
            FROM dbo.Licencas WHERE ClienteId = @c ORDER BY EmitidaEmUtc DESC, Id DESC
            """, r => new LicencaRegisto(r.GetInt32(0), r.GetGuid(1), Data(r, 2), Data(r, 3), r.GetString(4), r.IsDBNull(5) ? null : r.GetInt32(5),
                TextoOuNada(r, 6), DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc), r.GetString(8), r.GetBoolean(9)), ("@c", clienteId));
    }

    public IReadOnlyList<EventoHistorico> Historico(int clienteId)
    {
        using var c = Abrir();
        return Ler(c, "SELECT DataUtc, Accao, Detalhe, Utilizador FROM dbo.Historico WHERE ClienteId = @c ORDER BY Id DESC",
            r => new EventoHistorico(DateTime.SpecifyKind(r.GetDateTime(0), DateTimeKind.Utc), r.GetString(1), r.GetString(2), r.GetString(3)), ("@c", clienteId));
    }

    // ---------------------------------------------------------------- Acesso remoto (link do restaurante)

    /// <summary>Link actual do cliente (null se não tiver).</summary>
    public AcessoRemotoRegisto? AcessoRemoto(int clienteId)
    {
        using var c = Abrir();
        return Ler(c, """
            SELECT TOP 1 Id, TunelId, Endereco, CriadoEmUtc, CriadoPor FROM dbo.AcessosRemotos
            WHERE ClienteId = @c AND ApagadoEmUtc IS NULL ORDER BY Id DESC
            """, r => new AcessoRemotoRegisto(r.GetInt32(0), r.GetString(1), r.GetString(2), DateTime.SpecifyKind(r.GetDateTime(3), DateTimeKind.Utc), r.GetString(4)),
            ("@c", clienteId)).FirstOrDefault();
    }

    /// <summary>Endereço já usado por outro cliente (para não criar dois links iguais).</summary>
    public string? DonoDoEndereco(string endereco, int clienteId)
    {
        using var c = Abrir();
        return Escalar(c, null, """
            SELECT TOP 1 cl.Nome FROM dbo.AcessosRemotos a JOIN dbo.Clientes cl ON cl.Id = a.ClienteId
            WHERE a.Endereco = @e AND a.ClienteId <> @c AND a.ApagadoEmUtc IS NULL
            """, ("@e", endereco), ("@c", clienteId)) as string;
    }

    /// <summary>Regista o link criado na Cloudflare (substitui o anterior do cliente, se houver).</summary>
    public void RegistarAcessoRemoto(int clienteId, TunelRestaurante tunel)
    {
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.AcessosRemotos SET ApagadoEmUtc = SYSUTCDATETIME() WHERE ClienteId = @c AND ApagadoEmUtc IS NULL", ("@c", clienteId));
        Executar(c, t, """
            INSERT dbo.AcessosRemotos (ClienteId, TunelId, Endereco, CriadoEmUtc, CriadoPor) VALUES (@c, @t, @e, SYSUTCDATETIME(), @u)
            """, ("@c", clienteId), ("@t", tunel.TunelId), ("@e", tunel.Endereco), ("@u", utilizador));
        Registar(c, t, clienteId, "acesso-remoto.criar", $"https://{tunel.Endereco} (túnel {tunel.TunelId})");
        t.Commit();
    }

    /// <summary>Marca o link como apagado (depois de apagado na Cloudflare). Fica na base para o histórico.</summary>
    public void ApagarAcessoRemoto(int clienteId, string motivo)
    {
        motivo = motivo.Trim();
        if (motivo.Length < 3)
            throw new ArgumentException("Indique o motivo.");
        var actual = AcessoRemoto(clienteId) ?? throw new InvalidOperationException("Este cliente não tem acesso remoto.");
        using var c = Abrir();
        using var t = c.BeginTransaction();
        Executar(c, t, "UPDATE dbo.AcessosRemotos SET ApagadoEmUtc = SYSUTCDATETIME() WHERE Id = @id", ("@id", actual.Id));
        Registar(c, t, clienteId, "acesso-remoto.apagar", $"https://{actual.Endereco}: {motivo}");
        t.Commit();
    }

    /// <summary>Fica no histórico sempre que o código (que leva o token do túnel) é copiado para enviar ao cliente.</summary>
    /// <summary>Publicação do estado (suspenso/activo) no DNS para o sistema do cliente: fica no histórico, com o erro se falhou.</summary>
    public void RegistarPublicacaoEstado(int clienteId, bool suspenso, string? erro)
    {
        using var c = Abrir();
        Registar(c, null, clienteId, "cliente.publicar-estado", (suspenso ? "Suspensão publicada para o sistema do cliente" : "Reactivação publicada para o sistema do cliente")
            + (erro is null ? "" : $" — FALHOU: {erro}"));
    }

    public void RegistarCodigoAcessoRemoto(int clienteId, string endereco)
    {
        using var c = Abrir();
        Registar(c, null, clienteId, "acesso-remoto.codigo", $"Código do link https://{endereco} copiado para enviar ao cliente");
    }

    // ---------------------------------------------------------------- Importação e cópia

    /// <summary>
    /// Traz as licenças do registo antigo (registo.json): um cliente por NUIT (nome da última licença, plano anual, valor 0 a
    /// preencher) e as licenças que ainda não estão na base. Pode repetir-se: o que já foi importado não se duplica.
    /// </summary>
    public int Importar(IEnumerable<LicencaEmitida> registo)
    {
        var importadas = 0;
        using var c = Abrir();
        using var t = c.BeginTransaction();
        foreach (var grupo in registo.GroupBy(l => l.Dados.Nuit))
        {
            var ultima = grupo.OrderByDescending(l => l.EmitidaEmUtc).First();
            var clienteId = Escalar(c, t, "SELECT Id FROM dbo.Clientes WHERE Nuit = @n", ("@n", grupo.Key)) as int?;
            if (clienteId is null)
            {
                clienteId = (int)Escalar(c, t, """
                    INSERT dbo.Clientes (Nome, Nuit, Contacto, Plano, ValorMensal, Estado, Observacoes, CriadoEmUtc)
                    OUTPUT INSERTED.Id VALUES (@nome, @nuit, NULL, @plano, 0, 0, 'Importado do registo antigo: preencha o valor por mês.', SYSUTCDATETIME())
                    """, ("@nome", ultima.Dados.Nome), ("@nuit", grupo.Key), ("@plano", (int)Plano.Anual))!;
                Registar(c, t, clienteId, "cliente.importar", $"{ultima.Dados.Nome} (NUIT {grupo.Key}) do registo.json");
            }
            foreach (var l in grupo.OrderBy(l => l.EmitidaEmUtc))
            {
                if (Escalar(c, t, "SELECT 1 FROM dbo.Licencas WHERE LicencaId = @id", ("@id", l.Dados.Id)) is not null)
                    continue;
                GuardarLicenca(c, t, clienteId.Value, null, l with { Observacoes = l.Observacoes ?? "Importada do registo antigo" });
                importadas++;
            }
        }
        t.Commit();
        return importadas;
    }

    public bool TemLicencas()
    {
        using var c = Abrir();
        return Escalar(c, null, "SELECT TOP 1 1 FROM dbo.Licencas") is not null;
    }

    /// <summary>
    /// Cópia de segurança (.bak, COPY_ONLY). Sem pasta, vai para a pasta de cópias do SQL Server (a que o serviço do SQL Server
    /// consegue escrever). Devolve o caminho do ficheiro.
    /// </summary>
    public string Copia(string? pasta = null)
    {
        using var c = Abrir();
        // Sem pasta de cópias (ex.: LocalDB), a pasta de dados da instância (onde o SQL Server também pode escrever).
        pasta ??= Escalar(c, null, "SELECT CAST(COALESCE(SERVERPROPERTY('InstanceDefaultBackupPath'), SERVERPROPERTY('InstanceDefaultDataPath')) AS nvarchar(400))") as string
            ?? throw new InvalidOperationException("Não encontrei a pasta de cópias do SQL Server: escolha uma pasta.");
        var ficheiro = Path.Combine(pasta, $"{nomeBase}-{DateTime.Now:yyyyMMdd-HHmmss}.bak");
        using var cmd = Comando(c, null, $"BACKUP DATABASE [{nomeBase}] TO DISK = @f WITH COPY_ONLY, INIT, CHECKSUM", [("@f", ficheiro)]);
        cmd.CommandTimeout = 600;
        cmd.ExecuteNonQuery();
        Registar(c, null, null, "base.copia", ficheiro);
        return ficheiro;
    }

    /// <summary>Só para os testes: apaga uma base de testes (nome terminado em _Testes).</summary>
    internal void ApagarBaseDeTestes()
    {
        if (!nomeBase.EndsWith("_Testes", StringComparison.Ordinal))
            throw new InvalidOperationException("Só se apagam bases de testes.");
        SqlConnection.ClearAllPools();
        using var c = new SqlConnection(ligacaoMaster);
        c.Open();
        using var cmd = new SqlCommand($"IF DB_ID('{nomeBase}') IS NOT NULL BEGIN ALTER DATABASE [{nomeBase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nomeBase}]; END", c);
        cmd.ExecuteNonQuery();
    }
}
