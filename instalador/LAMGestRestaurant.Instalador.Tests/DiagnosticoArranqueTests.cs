using LAMGestRestaurant.Instalador.Motor;

namespace LAMGestRestaurant.Instalador.Tests;

/// <summary>A mensagem do instalador quando o serviço arranca mas /api/saude não confirma a base de dados.</summary>
public class DiagnosticoArranqueTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 15, 18, 30, 0, TimeSpan.FromHours(2));
    private const string Logs = @"C:\ProgramData\LAMGestRestaurant\logs";

    private static string Mensagem(bool respondeu = false, bool parado = false, string? dono = null, string? erro = null, bool haLog = true) =>
        DiagnosticoArranque.Mensagem(new DiagnosticoArranque.Observacao(respondeu, parado, dono, erro, haLog), 8080, @".\SQLEXPRESS", "LAMGestRestaurantDB", Logs);

    [Fact]
    public void Ultimo_erro_e_o_mais_recente_desde_o_arranque_com_a_primeira_linha_da_excepcao()
    {
        string[] linhas =
        [
            "2026-12-15 18:20:00.000 +02:00 [ERR] Antigo Erro de outra execução",
            "System.Exception: antigo",
            "2026-12-15 18:30:05.100 +02:00 [INF] Microsoft.Hosting.Lifetime A arrancar",
            "2026-12-15 18:30:06.200 +02:00 [WRN] Aviso que não interessa",
            "2026-12-15 18:30:07.300 +02:00 [FTL]  A aplicação terminou devido a um erro fatal",
            "System.IO.IOException: Failed to bind to address http://0.0.0.0:8080: address already in use.",
            "   at Microsoft.AspNetCore.Server.Kestrel...",
        ];
        Assert.Equal("A aplicação terminou devido a um erro fatal — System.IO.IOException: Failed to bind to address http://0.0.0.0:8080: address already in use.",
            DiagnosticoArranque.UltimoErro(linhas, Inicio));

        // Só erros antigos (de antes do arranque) ou nenhum: nada a mostrar.
        Assert.Null(DiagnosticoArranque.UltimoErro(linhas.Take(4), Inicio));
        Assert.Null(DiagnosticoArranque.UltimoErro([], Inicio));

        // Mensagens enormes são cortadas.
        var longo = DiagnosticoArranque.UltimoErro(["2026-12-15 18:31:00.000 +02:00 [ERR] X " + new string('a', 1000)], Inicio)!;
        Assert.Equal(401, longo.Length);
        Assert.EndsWith("…", longo);
    }

    [Fact]
    public void Logs_le_ficheiros_abertos_pelo_servico_e_ignora_os_antigos()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "lamgest-diag-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            Assert.Equal((null, false), DiagnosticoArranque.LerLogs(Path.Combine(pasta, "nao-existe"), DateTimeOffset.Now));
            Assert.Equal((null, false), DiagnosticoArranque.LerLogs(pasta, DateTimeOffset.Now));

            var antigo = Path.Combine(pasta, "lamgest-20261201.log");
            File.WriteAllText(antigo, "2026-12-01 10:00:00.000 +02:00 [ERR] X Antigo\n");
            File.SetLastWriteTimeUtc(antigo, DateTime.UtcNow.AddDays(-14));

            var agora = DateTimeOffset.Now;
            var hoje = Path.Combine(pasta, "lamgest-hoje.log");
            // Aberto para escrita, como pelo serviço em execução.
            using (var escrita = new FileStream(hoje, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            using (var w = new StreamWriter(escrita) { AutoFlush = true })
            {
                w.WriteLine($"{agora.AddSeconds(1):yyyy-MM-dd HH:mm:ss.fff zzz} [ERR] Microsoft.EntityFrameworkCore.Database.Connection Falhou a ligação");
                w.WriteLine("Microsoft.Data.SqlClient.SqlException (0x80131904): Login failed for user 'NT SERVICE\\LAMGestRestaurant'.");
                var (erro, haLog) = DiagnosticoArranque.LerLogs(pasta, agora);
                Assert.True(haLog);
                Assert.Contains("Login failed", erro);
                Assert.DoesNotContain("Antigo", erro);
            }
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void Mensagem_diz_a_causa()
    {
        var semBase = Mensagem(respondeu: true, erro: "Falhou a ligação — Login failed");
        Assert.Contains("não consegue ligar à base de dados «LAMGestRestaurantDB» na instância «.\\SQLEXPRESS»", semBase);
        Assert.Contains("Último erro registado pelo serviço: Falhou a ligação — Login failed", semBase);
        Assert.EndsWith($"Logs em {Logs}.", semBase);

        Assert.Contains("ocupada pelo programa «httpd»", Mensagem(parado: true, dono: "httpd"));
        Assert.Contains("ocupada por outro programa", Mensagem(parado: true, dono: ""));

        // A porta do próprio LAMGest não é «outro programa».
        var proprio = Mensagem(dono: Requisitos.ProcessoLamgest);
        Assert.DoesNotContain("ocupada", proprio);
        Assert.Contains("lento a arrancar", proprio);

        // SQL Server parado e erro de SQL no log (o serviço caiu antes de responder): causa na base de dados.
        Assert.Contains("SQL Server da instância «.\\SQLEXPRESS» está parado",
            DiagnosticoArranque.Mensagem(new(false, true, null, "x — SqlException: Login failed", true, SqlEmExecucao: false), 8080, @".\SQLEXPRESS", "B", Logs));
        // Porta HTTPS ocupada.
        Assert.Contains("porta 8443 está ocupada pelo programa «httpd»",
            DiagnosticoArranque.Mensagem(new(false, true, null, null, true, DonoPortaHttps: "httpd"), 8080, "i", "B", Logs, 8443));

        var parou = Mensagem(parado: true, haLog: false);
        Assert.Contains("parou logo a seguir", parou);
        Assert.Contains("Visualizador de Eventos", parou);
        Assert.DoesNotContain("Visualizador de Eventos", Mensagem(parado: true, haLog: true));
    }

    private static Correccao? Propor(DiagnosticoArranque.Observacao ob, string? servicoSql = "MSSQL$SQLEXPRESS", int? portaHttps = 8443, params int[] ocupadas) =>
        DiagnosticoArranque.Propor(ob, servicoSql, 8080, portaHttps, p => ocupadas.Contains(p));

    [Fact]
    public void Correccao_proposta_conforme_a_causa()
    {
        // Base de dados com o SQL Server parado: arrancá-lo (e voltar a dar acesso).
        var sql = Propor(new(true, false, Requisitos.ProcessoLamgest, null, true, SqlEmExecucao: false));
        Assert.Equal(TipoCorreccao.ArrancarSql, sql!.Tipo);
        Assert.Equal("MSSQL$SQLEXPRESS", sql.ServicoSql);

        // SQL Server em execução, de outro computador (sem serviço local) ou só o erro no log: voltar a dar acesso.
        Assert.Equal(TipoCorreccao.DarAcessoBase, Propor(new(true, false, null, null, true, SqlEmExecucao: true))!.Tipo);
        Assert.Equal(TipoCorreccao.DarAcessoBase, Propor(new(true, false, null, null, true, SqlEmExecucao: false), servicoSql: null)!.Tipo);
        Assert.Equal(TipoCorreccao.DarAcessoBase, Propor(new(false, true, null, "Falhou — Microsoft.Data.SqlClient.SqlException: Cannot open database", true))!.Tipo);

        // Porta HTTP de outro programa: a primeira livre a partir de 8090, nunca a do HTTPS; o outro programa não é tocado.
        var http = Propor(new(false, true, "httpd", null, true), ocupadas: [8090, 8091]);
        Assert.Equal((TipoCorreccao.MudarPorta, 8092, false), (http!.Tipo, http.NovaPorta, http.Https));
        Assert.Contains("O programa «httpd» não é alterado", http.Descricao);
        Assert.Contains("porta 8080 para a porta 8092", http.Descricao);

        // Porta HTTPS de outro programa (não identificado).
        var https = Propor(new(false, true, Requisitos.ProcessoLamgest, null, true, DonoPortaHttps: ""));
        Assert.Equal((TipoCorreccao.MudarPorta, 8453, true), (https!.Tipo, https.NovaPorta, https.Https));
        Assert.Contains("O outro programa não é alterado", https.Descricao);
        // Sem HTTPS configurado, o dono dessa porta não interessa.
        Assert.Equal(TipoCorreccao.EsperarMais, Propor(new(false, false, null, null, true, DonoPortaHttps: "httpd"), portaHttps: null)!.Tipo);

        // Nenhuma porta livre: nada a propor (fica «Tentar de novo»).
        Assert.Null(Propor(new(false, true, "httpd", null, true), ocupadas: [.. Enumerable.Range(8090, 100)]));

        // Em execução sem responder: esperar mais. Parado sem causa conhecida: nada automático.
        Assert.Equal(TipoCorreccao.EsperarMais, Propor(new(false, false, Requisitos.ProcessoLamgest, null, true))!.Tipo);
        Assert.Null(Propor(new(false, true, null, "System.Exception: outra coisa", true)));
    }

    [Fact]
    public void Porta_livre_e_servico_do_sql_server_local()
    {
        Assert.Equal(8090, DiagnosticoArranque.PrimeiraLivre(8080, _ => false));
        Assert.Equal(8091, DiagnosticoArranque.PrimeiraLivre(8080, _ => false, evitar: 8090));
        Assert.Equal(8453, DiagnosticoArranque.PrimeiraLivre(8443, p => p == 8080));
        Assert.Null(DiagnosticoArranque.PrimeiraLivre(65530, _ => false)); // começaria em 65540: acima da última porta (65535)
        Assert.Null(DiagnosticoArranque.PrimeiraLivre(8080, _ => true));

        Assert.Equal("MSSQL$SQLEXPRESS", DiagnosticoArranque.ServicoSqlLocal(@".\SQLEXPRESS", "SRV"));
        Assert.Equal("MSSQL$SQLEXPRESS", DiagnosticoArranque.ServicoSqlLocal(@"localhost\sqlexpress", "SRV"));
        Assert.Equal("MSSQL$SYSON", DiagnosticoArranque.ServicoSqlLocal(@"srv\SYSON", "SRV"));
        Assert.Equal("MSSQLSERVER", DiagnosticoArranque.ServicoSqlLocal(".", "SRV"));
        Assert.Equal("MSSQLSERVER", DiagnosticoArranque.ServicoSqlLocal("(local)", "SRV"));
        Assert.Equal("MSSQLSERVER", DiagnosticoArranque.ServicoSqlLocal(@"127.0.0.1,1433", "SRV"));
        Assert.Null(DiagnosticoArranque.ServicoSqlLocal(@"OUTRO\SQLEXPRESS", "SRV"));
        Assert.Null(DiagnosticoArranque.ServicoSqlLocal("192.168.1.20", "SRV"));
    }

    [Fact]
    public void Servico_depende_do_sql_server_local_que_existe()
    {
        Assert.Equal("MSSQL$SQLEXPRESS", InstalacaoServidor.DependenciaSql(@".\SQLEXPRESS", "SRV", s => s == "MSSQL$SQLEXPRESS"));
        Assert.Null(InstalacaoServidor.DependenciaSql(@".\SQLEXPRESS", "SRV", _ => false)); // serviço inexistente: o LAMGest não arrancaria
        Assert.Null(InstalacaoServidor.DependenciaSql(@"OUTRO\SQLEXPRESS", "SRV", _ => true)); // SQL Server noutro computador
    }
}
