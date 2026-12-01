using System.Net;
using System.Net.Sockets;
using LAMGestRestaurant.Instalador.Motor;

namespace LAMGestRestaurant.Instalador.Tests;

/// <summary>Pré-requisitos do servidor: o assistente avisa antes de instalar, em vez de falhar a meio.</summary>
public class RequisitosTests
{
    [Fact]
    public void Sem_SQL_Server_explica_como_instalar_e_com_o_servico_parado_diz_como_o_iniciar()
    {
        var semSql = Requisitos.AvisoSql([], @".\SQLEXPRESS");
        Assert.Contains("Não encontrei o SQL Server", semSql);
        Assert.Contains(Requisitos.EnderecoSqlExpress, semSql);

        IReadOnlyList<InstanciaSql> instancias = [new(@".\SQLEXPRESS", false), new(".", true)];
        Assert.Contains("SQL Server (SQLEXPRESS)", Requisitos.AvisoSql(instancias, @".\sqlexpress"));
        Assert.Contains("SQL Server (MSSQLSERVER)", Requisitos.AvisoSql([new(".", false)], "."));
        Assert.Null(Requisitos.AvisoSql(instancias, "."));                      // em execução
        Assert.Null(Requisitos.AvisoSql(instancias, @"OUTRO\SQLEXPRESS"));     // noutro computador: decide o teste de ligação
        Assert.Null(Requisitos.AvisoSql([new(@".\X", null)], @".\X"));           // estado desconhecido: não bloqueia
    }

    [Fact]
    public void Sqlcmd_e_procurado_no_PATH_do_sistema_e_nas_pastas_conhecidas()
    {
        var pf = @"C:\Program Files";
        var odbc = Path.Combine(pf, @"Microsoft SQL Server\Client SDK\ODBC\170\Tools\Binn\SQLCMD.EXE");
        var noPath = Path.Combine(@"D:\Ferramentas", "sqlcmd.exe");
        Assert.Equal(noPath, Requisitos.ProcurarSqlcmd(f => f == noPath || f == odbc, @"C:\Windows;D:\Ferramentas", pf)); // o PATH primeiro
        Assert.Equal(odbc, Requisitos.ProcurarSqlcmd(f => f == odbc, @"C:\Windows", pf));
        Assert.Equal(Path.Combine(pf, @"SqlCmd\sqlcmd.exe"), Requisitos.ProcurarSqlcmd(f => f.EndsWith(@"SqlCmd\sqlcmd.exe"), "", pf)); // winget
        Assert.Null(Requisitos.ProcurarSqlcmd(_ => false, @"C:\Windows", pf));

        Assert.Contains(Requisitos.ComandoSqlcmd, Requisitos.AvisoSqlcmd(backupDiario: true, sqlcmd: null));
        Assert.Null(Requisitos.AvisoSqlcmd(backupDiario: false, sqlcmd: null)); // sem cópia diária não é preciso
        Assert.Null(Requisitos.AvisoSqlcmd(backupDiario: true, sqlcmd: odbc));
    }

    [Fact]
    public void Espaco_em_disco_e_porta_ocupada()
    {
        Assert.NotNull(Requisitos.AvisoEspaco(500L * 1024 * 1024));
        Assert.NotNull(Requisitos.AvisoEspaco(null));
        Assert.Null(Requisitos.AvisoEspaco(5L * 1024 * 1024 * 1024));
        Assert.NotNull(Requisitos.EspacoLivre(Path.GetTempPath()));

        using var ouvinte = new TcpListener(IPAddress.Loopback, 0);
        ouvinte.Start();
        var porta = ((IPEndPoint)ouvinte.LocalEndpoint).Port;
        Assert.True(Requisitos.PortaOcupada(porta));
        // O dono da porta é identificado: aqui é o próprio processo dos testes.
        Assert.Equal(System.Diagnostics.Process.GetCurrentProcess().ProcessName, Requisitos.DonoPorta(porta));
        Assert.Contains($"porta {porta}", Requisitos.AvisoPorta(porta, Requisitos.DonoPorta(porta)));
        // Outro programa (ex.: o Apache do XAMPP na 8443) é recusado mesmo numa actualização, com o nome dele.
        Assert.Contains("«httpd»", Requisitos.AvisoPorta(8443, "httpd"));
        Assert.Contains("outro programa", Requisitos.AvisoPorta(8443, ""));
        Assert.Null(Requisitos.AvisoPorta(porta, Requisitos.ProcessoLamgest)); // é a instalação anterior a actualizar
        Assert.Null(Requisitos.AvisoPorta(porta, null));
        ouvinte.Stop();
        Assert.Null(Requisitos.DonoPorta(porta));

        // IPv6: a tabela do Windows também traz as portas só em IPv6.
        using var ouvinte6 = new TcpListener(IPAddress.IPv6Loopback, 0);
        ouvinte6.Start();
        var porta6 = ((IPEndPoint)ouvinte6.LocalEndpoint).Port;
        Assert.Equal(System.Diagnostics.Process.GetCurrentProcess().ProcessName, Requisitos.DonoPorta(porta6));
    }

    [Fact]
    public void Instancias_deste_computador_trazem_o_estado_do_servico()
    {
        var instancias = Requisitos.InstanciasComEstado();
        // Na máquina de desenvolvimento há SQL Server (.\SYSON) em execução. Na verificação automática do GitHub só há
        // LocalDB, que não é um serviço: aí confirma-se apenas que a leitura não falha.
        if (Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") is { } sql && sql.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
            Assert.All(instancias, i => Assert.StartsWith(".", i.Nome));
        else
            Assert.Contains(instancias, i => i.Nome == @".\SYSON" && i.EmExecucao == true);
    }

    [Theory]
    [InlineData("13.0.5026.0", "SQL Server 2016", true)]
    [InlineData("14.0.1000.169", "SQL Server 2017", true)]
    [InlineData("15.0.2000.5", "SQL Server 2019", true)]
    [InlineData("16.0.1000.6", "SQL Server 2022", true)]
    [InlineData("17.0.1000.7", "SQL Server 2025", true)]
    [InlineData("12.0.2000.8", "SQL Server 2014", false)]
    [InlineData("11.0.2100.60", "SQL Server 2012", false)]
    public void Versoes_do_sql_server_a_partir_de_2016(string versao, string nome, bool aceite)
    {
        Assert.Equal(nome, Requisitos.NomeVersaoSql(versao));
        Assert.Equal(aceite, Requisitos.ErroVersaoSql(versao) is null);
        if (!aceite)
            Assert.Contains("2016 ou mais recente", Requisitos.ErroVersaoSql(versao));
    }
}
