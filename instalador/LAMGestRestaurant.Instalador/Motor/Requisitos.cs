using System.Net.NetworkInformation;
using System.ServiceProcess;

namespace LAMGestRestaurant.Instalador.Motor;

/// <summary>Instância do SQL Server deste computador e o estado do seu serviço do Windows (null = não foi possível saber).</summary>
public sealed record InstanciaSql(string Nome, bool? EmExecucao);

/// <summary>
/// Pré-requisitos do modo Servidor, verificados antes de instalar para nunca falhar a meio:
/// SQL Server instalado e em execução, sqlcmd (cópias de segurança), espaço em disco e porta de rede livre.
/// As funções de avaliação são puras (recebem o que foi detectado) para poderem ser testadas.
/// </summary>
public static class Requisitos
{
    public const string EnderecoSqlExpress = "https://www.microsoft.com/pt-pt/sql-server/sql-server-downloads";
    public const string ComandoSqlcmd = "winget install Microsoft.Sqlcmd";
    public const long EspacoMinimoBytes = 1L * 1024 * 1024 * 1024;
    /// <summary>Versão interna mínima do SQL Server: 13 = SQL Server 2016.</summary>
    public const int VersaoMinimaSql = 13;

    private static int VersaoPrincipal(string versao) =>
        int.TryParse(versao.Split('.')[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    public static string NomeVersaoSql(string versao) => VersaoPrincipal(versao) switch
    {
        11 => "SQL Server 2012",
        12 => "SQL Server 2014",
        13 => "SQL Server 2016",
        14 => "SQL Server 2017",
        15 => "SQL Server 2019",
        16 => "SQL Server 2022",
        17 => "SQL Server 2025",
        _ => $"SQL Server {versao}",
    };

    /// <summary>Mensagem se esta versão do SQL Server não for suportada; null se servir.</summary>
    public static string? ErroVersaoSql(string versao) =>
        VersaoPrincipal(versao) is var v && v >= VersaoMinimaSql ? null
            : $"Esta instância é {NomeVersaoSql(versao)}. O LAMGest precisa do SQL Server 2016 ou mais recente (o Express gratuito serve).";

    /// <summary>Instâncias locais com o estado do serviço (MSSQLSERVER para a instância por omissão, MSSQL$NOME para as outras).</summary>
    public static IReadOnlyList<InstanciaSql> InstanciasComEstado() =>
        [.. ServicoSql.InstanciasLocais().Select(i => new InstanciaSql(i, EstadoServico(i == "." ? "MSSQLSERVER" : "MSSQL$" + i[2..])))];

    private static bool? EstadoServico(string nome)
    {
        try
        {
            using var s = new ServiceController(nome);
            return s.Status == ServiceControllerStatus.Running;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Aviso sobre o SQL Server a mostrar na página da base de dados, ou null se está tudo bem.</summary>
    public static string? AvisoSql(IReadOnlyList<InstanciaSql> instancias, string instanciaEscolhida)
    {
        if (instancias.Count == 0)
            return "Não encontrei o SQL Server neste computador. Instale o SQL Server Express (gratuito) a partir de "
                   + EnderecoSqlExpress + " — escolha a instalação «Básica» — e carregue em «Procurar de novo». "
                   + "Se a base de dados ficar noutro computador, escreva aqui essa instância (ex.: SERVIDOR\\SQLEXPRESS).";
        var escolhida = instancias.FirstOrDefault(i => string.Equals(i.Nome, instanciaEscolhida.Trim(), StringComparison.OrdinalIgnoreCase));
        return escolhida is { EmExecucao: false }
            ? $"O serviço do SQL Server da instância {escolhida.Nome} está parado. Inicie-o em Serviços (services.msc → «SQL Server ({ServicoDe(escolhida.Nome)})» → Iniciar) e teste a ligação."
            : null;
    }

    private static string ServicoDe(string instancia) => instancia == "." ? "MSSQLSERVER" : instancia[2..];

    /// <summary>
    /// Caminho do sqlcmd: no PATH do sistema (o da tarefa agendada, que corre como SYSTEM) ou nas pastas onde é instalado
    /// (SQL Server, ODBC tools, winget). Null se não existir.
    /// </summary>
    public static string? ProcurarSqlcmd(Func<string, bool>? existe = null, string? pathSistema = null, string? programFiles = null)
    {
        existe ??= File.Exists;
        pathSistema ??= Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
        programFiles ??= Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var candidatos = pathSistema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Path.Combine(Environment.ExpandEnvironmentVariables(p), "sqlcmd.exe"))
            .Concat(PastasConhecidas(programFiles, existe));
        return candidatos.FirstOrDefault(existe);
    }

    private static IEnumerable<string> PastasConhecidas(string programFiles, Func<string, bool> existe)
    {
        yield return Path.Combine(programFiles, "SqlCmd", "sqlcmd.exe"); // winget install Microsoft.Sqlcmd
        foreach (var versao in new[] { "180", "170", "160", "150", "130" })
        {
            yield return Path.Combine(programFiles, "Microsoft SQL Server", "Client SDK", "ODBC", versao, "Tools", "Binn", "SQLCMD.EXE");
            yield return Path.Combine(programFiles, "Microsoft SQL Server", versao, "Tools", "Binn", "SQLCMD.EXE");
        }
    }

    /// <summary>Mensagem sobre o sqlcmd quando a cópia de segurança diária está escolhida e ele não existe.</summary>
    public static string? AvisoSqlcmd(bool backupDiario, string? sqlcmd) =>
        backupDiario && sqlcmd is null
            ? "A cópia de segurança diária precisa do sqlcmd, que não está instalado neste computador. Instale-o (numa consola: "
              + ComandoSqlcmd + ", ou o «Microsoft Command Line Utilities for SQL Server») e carregue em Seguinte, ou desligue a cópia diária."
            : null;

    /// <summary>Espaço livre no disco da pasta de instalação (null se a unidade não existir).</summary>
    public static long? EspacoLivre(string pasta)
    {
        try
        {
            var raiz = Path.GetPathRoot(Path.GetFullPath(pasta));
            return raiz is null ? null : new DriveInfo(raiz).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? AvisoEspaco(long? livre) => livre switch
    {
        null => "A unidade da pasta de instalação não existe.",
        < EspacoMinimoBytes => $"Espaço livre insuficiente no disco da instalação ({livre.Value / 1024d / 1024 / 1024:0.0} GB). São precisos pelo menos 1 GB.",
        _ => null,
    };

    /// <summary>Nome do processo do LAMGest (o serviço): numa actualização, a porta ocupada por ele não é um problema.</summary>
    public const string ProcessoLamgest = "LAMGestRestaurant.Api";

    public static bool PortaOcupada(int porta) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == porta);

    /// <summary>
    /// Programa que está à escuta na porta: null = porta livre; "" = ocupada por um programa que não se consegue identificar.
    /// Antes só se via se o serviço do LAMGest existia, e outro programa na mesma porta (ex.: o Apache do XAMPP na 8443)
    /// passava sem aviso e o serviço deixava de arrancar depois da instalação.
    /// </summary>
    public static string? DonoPorta(int porta)
    {
        if (!PortaOcupada(porta)) return null;
        foreach (var pid in TabelaTcp.ProcessosAEscutar(porta))
        {
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(pid);
                return p.ProcessName;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // terminou entretanto ou sem acesso: tenta o seguinte
            }
        }
        return "";
    }

    /// <summary>A porta serve se estiver livre ou se for do próprio LAMGest (actualização: o serviço é parado e substituído).</summary>
    public static string? AvisoPorta(int porta, string? dono) => dono switch
    {
        null => null,
        _ when string.Equals(dono, ProcessoLamgest, StringComparison.OrdinalIgnoreCase) => null,
        "" => $"A porta {porta} já está a ser usada por outro programa neste computador. Escolha outra porta (ex.: 8090) ou feche esse programa.",
        _ => $"A porta {porta} já está a ser usada pelo programa «{dono}» neste computador. Escolha outra porta (ex.: 8090) ou mude a porta desse programa: "
             + "se o LAMGest for instalado nesta porta, o serviço não consegue arrancar.",
    };
}

/// <summary>Tabela de ligações TCP do Windows com o processo dono de cada uma (GetExtendedTcpTable, IPv4 e IPv6).</summary>
internal static class TabelaTcp
{
    private const int AfInet = 2, AfInet6 = 23, TcpTableOwnerPidListener = 3;

    [System.Runtime.InteropServices.DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr tabela, ref int tamanho, bool ordenar, int familia, int classe, int reservado);

    public static IEnumerable<int> ProcessosAEscutar(int porta) =>
        Ler(AfInet, 24, 8, 20).Concat(Ler(AfInet6, 56, 20, 52)).Where(l => l.Porta == porta).Select(l => l.Pid).Distinct().ToList();

    /// <summary>Linhas da tabela: tamanho de cada linha, posição da porta local e posição do PID (MIB_TCPROW_OWNER_PID / MIB_TCP6ROW_OWNER_PID).</summary>
    private static List<(int Porta, int Pid)> Ler(int familia, int tamanhoLinha, int posPorta, int posPid)
    {
        var linhas = new List<(int, int)>();
        var tamanho = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref tamanho, false, familia, TcpTableOwnerPidListener, 0);
        if (tamanho <= 0) return linhas;
        var memoria = System.Runtime.InteropServices.Marshal.AllocHGlobal(tamanho);
        try
        {
            if (GetExtendedTcpTable(memoria, ref tamanho, false, familia, TcpTableOwnerPidListener, 0) != 0) return linhas;
            var n = System.Runtime.InteropServices.Marshal.ReadInt32(memoria);
            for (var i = 0; i < n; i++)
            {
                var linha = memoria + 4 + i * tamanhoLinha;
                var bruto = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(linha + posPorta);
                var porta = (int)(((bruto & 0xFF) << 8) | ((bruto >> 8) & 0xFF)); // ordem de rede nos 2 primeiros bytes
                linhas.Add((porta, System.Runtime.InteropServices.Marshal.ReadInt32(linha + posPid)));
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(memoria);
        }
        return linhas;
    }
}
