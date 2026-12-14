using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Infrastructure.Dados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LAMGestRestaurant.Infrastructure.Sistema;

/// <summary>Dados técnicos que se podem limpar (nunca registos de negócio nem auditoria).</summary>
public enum TipoLimpeza { TrabalhosImpressao, Logs, Copias, RegistoTransaccoes, ImagensSemUso }

/// <summary>Tabela da base com as linhas e o espaço ocupado.</summary>
public sealed record TabelaEspaco(string Nome, long Linhas, decimal Mb);

/// <summary>
/// Uma limpeza possível: quanto apagaria (com as regras pedidas ou as mínimas), o espaço que liberta e se está disponível.
/// <see cref="Motivo"/>: porque não está disponível, ou nota.
/// </summary>
public sealed record ItemLimpeza(TipoLimpeza Tipo, string Titulo, string Descricao, int Quantidade, decimal Mb, bool Disponivel, string? Motivo,
    int Minimo, int Valor, string? Local);

public sealed record EstadoLimpeza(decimal BaseMb, decimal? LimiteMb, decimal? RegistoTransaccoesMb, IReadOnlyList<TabelaEspaco> Tabelas, IReadOnlyList<ItemLimpeza> Itens);

/// <summary><see cref="Valor"/>: dias (trabalhos, logs e fotos sem uso: apaga os mais antigos que isto) ou cópias a manter (as mais recentes).</summary>
public sealed record PedidoLimpeza(TipoLimpeza Tipo, int Valor);

public sealed record ResultadoLimpeza(TipoLimpeza Tipo, int Apagados, decimal MbLibertados, string Mensagem);

/// <summary>
/// Limpeza de dados técnicos que enchem o disco ou a base sem servirem o negócio: trabalhos de impressão já concluídos,
/// ficheiros de log antigos, cópias de segurança antigas (ficam sempre as 7 mais recentes) e o ficheiro de registo de
/// transacções do SQL Server (só depois de uma cópia bem feita há menos de 24 h) e fotos guardadas que já nada usa (trocadas
/// ou retiradas de produtos, logótipo, fundo, planta). Pedidos, pagamentos, documentos,
/// movimentos e auditoria nunca se apagam por aqui. Cada limpeza fica na auditoria.
/// </summary>
public sealed partial class ServicoLimpeza(AppDbContext db, IConfiguration configuracao, ServicoEstadoSistema estado, IAuditoria auditoria, TimeProvider relogio)
{
    public const int MinimoDiasTrabalhos = 7;
    public const int MinimoDiasLogs = 7;
    public const int MinimoCopias = 7;
    public const int MinimoDiasImagens = 7;

    /// <summary>Tabelas que não contam como uso de uma foto: a própria tabela das fotos e o histórico da auditoria.</summary>
    private static readonly string[] TabelasSemUsoDeImagens = ["ImagensProduto", "RegistosAuditoria", "__EFMigrationsHistory"];

    [GeneratedRegex(@"^lamgest-\d{8}(_\d+)?\.log$", RegexOptions.IgnoreCase)] private static partial Regex PadraoLog();
    [GeneratedRegex("/api/imagens/([0-9a-fA-F]{32})")] private static partial Regex ReferenciaImagem();

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    public async Task<EstadoLimpeza> EstadoAsync(int diasTrabalhos = 30, int diasLogs = 30, int manterCopias = 14, int diasImagens = 30, CancellationToken ct = default)
    {
        var sistema = await estado.EstadoAsync(ct);
        var tabelas = await TabelasAsync(ct);
        var (registoMb, simples) = await RegistoTransaccoesAsync(ct);

        diasTrabalhos = Math.Max(MinimoDiasTrabalhos, diasTrabalhos);
        var (nTrab, mbTrab) = await TrabalhosAntigosAsync(diasTrabalhos, ct);
        diasLogs = Math.Max(MinimoDiasLogs, diasLogs);
        var (pastaLogs, logs) = LogsAntigos(diasLogs);
        manterCopias = Math.Max(MinimoCopias, manterCopias);
        var (pastaCopias, copias, motivoCopias) = CopiasAntigas(sistema.BaseDados, sistema.Copias.Ficheiro, manterCopias);
        var motivoRegisto = MotivoRegisto(sistema.Copias, registoMb, simples);
        diasImagens = Math.Max(MinimoDiasImagens, diasImagens);
        var (imagens, mbImagens) = await ImagensSemUsoAsync(diasImagens, ct);

        return new EstadoLimpeza(sistema.Espaco.BaseMb, sistema.Espaco.LimiteMb, registoMb, tabelas,
        [
            new(TipoLimpeza.TrabalhosImpressao, "Trabalhos de impressão já impressos",
                "Cópia de cada talão enviado aos postos (agente de impressão). Depois de impresso já não serve para nada.",
                nTrab, mbTrab, true, null, MinimoDiasTrabalhos, diasTrabalhos, null),
            new(TipoLimpeza.Logs, "Ficheiros de log do servidor",
                "Registo técnico do servidor, um ficheiro por dia (serve para diagnosticar erros recentes). O de hoje nunca se apaga.",
                logs.Count, Mb(logs.Sum(f => f.Length)), pastaLogs is not null, pastaLogs is null ? "Pasta dos logs não encontrada." : null, MinimoDiasLogs, diasLogs, pastaLogs),
            new(TipoLimpeza.Copias, "Cópias de segurança antigas",
                "Ficheiros .bak das cópias diárias. Ficam sempre as mais recentes (no mínimo 7).",
                copias.Count, Mb(copias.Sum(f => f.Length)), pastaCopias is not null, motivoCopias, MinimoCopias, manterCopias, pastaCopias),
            new(TipoLimpeza.RegistoTransaccoes, "Ficheiro de registo de transacções (SQL Server)",
                "O ficheiro .ldf cresce com o uso e não volta a encolher sozinho. Reduz-se para 64 MB; nenhum dado se perde.",
                registoMb is > 64 ? 1 : 0, registoMb is decimal r && r > 64 ? r - 64 : 0, motivoRegisto is null, motivoRegisto, 0, 0, null),
            new(TipoLimpeza.ImagensSemUso, "Fotos que já não são usadas",
                "Fotos guardadas na base que nenhum produto, logótipo, fundo do ecrã de entrada, planta ou menu usa (foram trocadas ou retiradas). As usadas nunca se apagam.",
                imagens.Count, mbImagens, true, null, MinimoDiasImagens, diasImagens, null),
        ]);
    }

    public async Task<ResultadoLimpeza> LimparAsync(PedidoLimpeza pedido, CancellationToken ct = default)
    {
        ResultadoLimpeza r;
        switch (pedido.Tipo)
        {
            case TipoLimpeza.TrabalhosImpressao:
            {
                var dias = ValidarMinimo(pedido.Valor, MinimoDiasTrabalhos, "dias");
                var limite = Agora.AddDays(-dias);
                var (_, mb) = await TrabalhosAntigosAsync(dias, ct);
                var n = await db.TrabalhosImpressaoPosto.Where(t => t.ConcluidoEmUtc != null && t.ConcluidoEmUtc < limite).ExecuteDeleteAsync(ct);
                r = new(pedido.Tipo, n, mb, $"{n} trabalhos de impressão concluídos há mais de {dias} dias apagados.");
                break;
            }
            case TipoLimpeza.Logs:
            {
                var dias = ValidarMinimo(pedido.Valor, MinimoDiasLogs, "dias");
                var (_, ficheiros) = LogsAntigos(dias);
                var (n, bytes) = Apagar(ficheiros);
                r = new(pedido.Tipo, n, Mb(bytes), $"{n} ficheiros de log com mais de {dias} dias apagados.");
                break;
            }
            case TipoLimpeza.Copias:
            {
                var manter = ValidarMinimo(pedido.Valor, MinimoCopias, "cópias");
                var sistema = await estado.EstadoAsync(ct);
                var (_, ficheiros, motivo) = CopiasAntigas(sistema.BaseDados, sistema.Copias.Ficheiro, manter);
                if (motivo is not null && ficheiros.Count == 0)
                    throw new RegraNegocioException(motivo);
                var (n, bytes) = Apagar(ficheiros);
                r = new(pedido.Tipo, n, Mb(bytes), $"{n} cópias antigas apagadas; ficaram as {manter} mais recentes.");
                break;
            }
            case TipoLimpeza.ImagensSemUso:
            {
                var dias = ValidarMinimo(pedido.Valor, MinimoDiasImagens, "dias");
                var (ids, mb) = await ImagensSemUsoAsync(dias, ct);
                var n = 0;
                foreach (var lote in ids.Chunk(500))
                    n += await db.ImagensProduto.Where(i => lote.Contains(i.Id)).ExecuteDeleteAsync(ct);
                r = new(pedido.Tipo, n, mb, $"{n} fotos sem uso guardadas há mais de {dias} dias apagadas.");
                break;
            }
            default:
            {
                var sistema = await estado.EstadoAsync(ct);
                var (antes, simples) = await RegistoTransaccoesAsync(ct);
                if (MotivoRegisto(sistema.Copias, antes, simples) is { } motivo)
                    throw new RegraNegocioException(motivo);
                await ReduzirRegistoAsync(ct);
                var (depois, _) = await RegistoTransaccoesAsync(ct);
                r = new(pedido.Tipo, 1, Math.Max(0, (antes ?? 0) - (depois ?? 0)), $"Registo de transacções reduzido de {antes:N0} MB para {depois:N0} MB.");
                break;
            }
        }
        auditoria.Registar("sistema.limpeza", "Sistema", null, new { r.Tipo, pedido.Valor, r.Apagados, r.MbLibertados });
        await db.SaveChangesAsync(ct);
        return r;
    }

    private static int ValidarMinimo(int valor, int minimo, string unidade) =>
        valor >= minimo ? valor : throw new RegraNegocioException($"O mínimo é {minimo} {unidade}.");

    private static decimal Mb(long bytes) => Math.Round(bytes / 1024m / 1024m, 2);

    // ---------- Trabalhos de impressão ----------

    private async Task<(int N, decimal Mb)> TrabalhosAntigosAsync(int dias, CancellationToken ct)
    {
        var limite = Agora.AddDays(-dias);
        var q = db.TrabalhosImpressaoPosto.AsNoTracking().Where(t => t.ConcluidoEmUtc != null && t.ConcluidoEmUtc < limite);
        var n = await q.CountAsync(ct);
        var bytes = n == 0 ? 0 : await q.SumAsync(t => (long)(EF.Functions.DataLength(t.Documento) ?? 0), ct);
        return (n, Mb(bytes));
    }

    // ---------- Fotos sem uso ----------

    /// <summary>
    /// Fotos guardadas há mais de <paramref name="dias"/> dias que nenhum registo usa. Procura «/api/imagens/{id}» em todas
    /// as colunas de texto de todas as tabelas (produtos, configurações, zonas, menus… e o que vier a usar fotos), excepto a
    /// das fotos e a auditoria; os dias de margem protegem uma foto acabada de carregar num formulário ainda por gravar.
    /// </summary>
    private async Task<(List<Guid> Ids, decimal Mb)> ImagensSemUsoAsync(int dias, CancellationToken ct)
    {
        var limite = Agora.AddDays(-dias);
        var candidatas = await db.ImagensProduto.AsNoTracking().Where(i => i.CriadoEmUtc < limite)
            .Select(i => new { i.Id, Bytes = (long)(EF.Functions.DataLength(i.Dados) ?? 0) }).ToListAsync(ct);
        if (candidatas.Count == 0) return ([], 0);
        var usadas = await ImagensUsadasAsync(ct);
        var semUso = candidatas.Where(c => !usadas.Contains(c.Id)).ToList();
        return ([.. semUso.Select(c => c.Id)], Mb(semUso.Sum(c => c.Bytes)));
    }

    private async Task<HashSet<Guid>> ImagensUsadasAsync(CancellationToken ct)
    {
        var usadas = new HashSet<Guid>();
        var ligacao = db.Database.GetDbConnection();
        var abriu = ligacao.State != ConnectionState.Open;
        if (abriu) await ligacao.OpenAsync(ct);
        try
        {
            var colunas = new List<(string Esquema, string Tabela, string Coluna)>();
            await using (var cmd = ligacao.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT c.TABLE_SCHEMA, c.TABLE_NAME, c.COLUMN_NAME
                    FROM INFORMATION_SCHEMA.COLUMNS c JOIN INFORMATION_SCHEMA.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
                    WHERE t.TABLE_TYPE = 'BASE TABLE' AND c.DATA_TYPE IN ('char', 'varchar', 'nchar', 'nvarchar', 'text', 'ntext')
                      AND (c.CHARACTER_MAXIMUM_LENGTH = -1 OR c.CHARACTER_MAXIMUM_LENGTH >= 45)
                    """;
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    colunas.Add((r.GetString(0), r.GetString(1), r.GetString(2)));
            }
            foreach (var tabela in colunas.Where(c => !TabelasSemUsoDeImagens.Contains(c.Tabela, StringComparer.OrdinalIgnoreCase))
                         .GroupBy(c => (c.Esquema, c.Tabela)))
            {
                // Nomes vindos do próprio SQL Server e escapados com ] duplicado: não há texto do utilizador nesta consulta.
                static string Nome(string n) => "[" + n.Replace("]", "]]") + "]";
                var valores = tabela.Select(c => $"CAST({Nome(c.Coluna)} AS nvarchar(max))").ToList();
                await using var cmd = ligacao.CreateCommand();
                cmd.CommandText = $"SELECT CONCAT_WS(N' ', {string.Join(", ", valores.Append("N''"))}) FROM {Nome(tabela.Key.Esquema)}.{Nome(tabela.Key.Tabela)} " +
                                  $"WHERE {string.Join(" OR ", valores.Select(v => v + " LIKE N'%/api/imagens/%'"))}";
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    foreach (Match m in ReferenciaImagem().Matches(r.GetString(0)))
                        if (Guid.TryParseExact(m.Groups[1].Value, "N", out var id))
                            usadas.Add(id);
            }
        }
        finally
        {
            if (abriu) await ligacao.CloseAsync();
        }
        return usadas;
    }

    // ---------- Ficheiros ----------

    /// <summary>Pasta dos logs do servidor (Serilog, ficheiro «lamgest-.log»; relativa à pasta da aplicação).</summary>
    private string? PastaLogs()
    {
        var caminho = configuracao.GetSection("Serilog:WriteTo").GetChildren()
            .Select(s => s["Args:path"]).FirstOrDefault(p => p is { Length: > 0 } && p.Contains("lamgest-", StringComparison.OrdinalIgnoreCase));
        if (caminho is null) return null;
        var pasta = Path.GetDirectoryName(Path.IsPathRooted(caminho) ? caminho : Path.Combine(AppContext.BaseDirectory, caminho));
        return pasta is not null && Directory.Exists(pasta) ? pasta : null;
    }

    private (string? Pasta, List<FileInfo> Ficheiros) LogsAntigos(int dias)
    {
        var pasta = PastaLogs();
        if (pasta is null) return (null, []);
        var limite = Agora.AddDays(-dias);
        var hoje = Agora.Date;
        var ficheiros = new DirectoryInfo(pasta).EnumerateFiles("lamgest-*.log")
            .Where(f => PadraoLog().IsMatch(f.Name) && f.LastWriteTimeUtc < limite && f.LastWriteTimeUtc.Date < hoje)
            .ToList();
        return (pasta, ficheiros);
    }

    /// <summary>
    /// Cópias do script diário (<c>Base_AAAAMMDD_HHMMSS.bak</c>) na pasta da última cópia, excepto as <paramref name="manter"/>
    /// mais recentes. Só quando o SQL Server grava as cópias neste computador.
    /// </summary>
    private static (string? Pasta, List<FileInfo> Ficheiros, string? Motivo) CopiasAntigas(string baseDados, string? ultima, int manter)
    {
        var pasta = ultima is { Length: > 0 } ? Path.GetDirectoryName(ultima) : null;
        if (pasta is null || !Directory.Exists(pasta))
            return (null, [], "Pasta das cópias não encontrada neste computador (as cópias são feitas pelo SQL Server noutro sítio).");
        var padrao = new Regex("^" + Regex.Escape(baseDados) + @"_\d{8}_\d{6}\.bak$", RegexOptions.IgnoreCase);
        var copias = new DirectoryInfo(pasta).EnumerateFiles(baseDados + "_*.bak").Where(f => padrao.IsMatch(f.Name))
            .OrderByDescending(f => f.Name).ToList();
        return (pasta, [.. copias.Skip(manter)], null);
    }

    private static (int N, long Bytes) Apagar(IEnumerable<FileInfo> ficheiros)
    {
        int n = 0;
        long bytes = 0;
        foreach (var f in ficheiros)
        {
            try
            {
                var tamanho = f.Length;
                f.Delete();
                n++;
                bytes += tamanho;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Em uso ou sem permissão: fica para a próxima.
            }
        }
        return (n, bytes);
    }

    // ---------- SQL Server ----------

    private string? MotivoRegisto(EstadoCopias copias, decimal? registoMb, bool simples)
    {
        if (registoMb is null) return "Não foi possível ler o ficheiro de registo de transacções.";
        if (!simples) return "A base está em modo de recuperação completo: o registo só encolhe depois de uma cópia do registo.";
        if (registoMb <= 64) return "O ficheiro já é pequeno.";
        if (copias.UltimaComSucesso == false || copias.UltimaCopiaUtc is not DateTime u || Agora - u > TimeSpan.FromHours(24))
            return "Precisa de uma cópia de segurança bem feita nas últimas 24 horas.";
        return null;
    }

    private async Task<(decimal? Mb, bool Simples)> RegistoTransaccoesAsync(CancellationToken ct)
    {
        try
        {
            var mb = await EscalarAsync("SELECT CAST(SUM(CAST(size AS bigint)) * 8 / 1024.0 AS decimal(18,2)) FROM sys.database_files WHERE type = 1", ct);
            var modelo = await EscalarAsync("SELECT recovery_model_desc FROM sys.databases WHERE name = DB_NAME()", ct);
            return (mb is decimal d ? d : null, string.Equals(modelo as string, "SIMPLE", StringComparison.OrdinalIgnoreCase));
        }
        catch (DbException)
        {
            return (null, false);
        }
    }

    private async Task ReduzirRegistoAsync(CancellationToken ct)
    {
        var nome = await EscalarAsync("SELECT TOP 1 name FROM sys.database_files WHERE type = 1", ct) as string
                   ?? throw new RegraNegocioException("Ficheiro de registo não encontrado.");
        await db.Database.ExecuteSqlRawAsync("CHECKPOINT", ct);
        // O nome lógico vem do próprio SQL Server; QUOTENAME evita qualquer injecção.
        await db.Database.ExecuteSqlRawAsync("DECLARE @f nvarchar(300) = {0}; DECLARE @sql nvarchar(400) = N'DBCC SHRINKFILE (' + QUOTENAME(@f) + N', 64) WITH NO_INFOMSGS'; EXEC (@sql);",
            [nome], ct);
    }

    private async Task<IReadOnlyList<TabelaEspaco>> TabelasAsync(CancellationToken ct)
    {
        try
        {
            var ligacao = db.Database.GetDbConnection();
            var abriu = ligacao.State != ConnectionState.Open;
            if (abriu) await ligacao.OpenAsync(ct);
            try
            {
                await using var cmd = ligacao.CreateCommand();
                cmd.CommandText = """
                    SELECT TOP 12 OBJECT_NAME(s.object_id), SUM(CASE WHEN s.index_id IN (0, 1) THEN s.row_count ELSE 0 END),
                           CAST(SUM(s.reserved_page_count) * 8 / 1024.0 AS decimal(18,2))
                    FROM sys.dm_db_partition_stats s JOIN sys.tables t ON t.object_id = s.object_id
                    GROUP BY s.object_id ORDER BY SUM(s.reserved_page_count) DESC
                    """;
                var lista = new List<TabelaEspaco>();
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    lista.Add(new TabelaEspaco(r.GetString(0), r.GetInt64(1), r.GetDecimal(2)));
                return lista;
            }
            finally
            {
                if (abriu) await ligacao.CloseAsync();
            }
        }
        catch (DbException)
        {
            return []; // sem permissão para ver o espaço das tabelas
        }
    }

    private async Task<object?> EscalarAsync(string sql, CancellationToken ct)
    {
        var ligacao = db.Database.GetDbConnection();
        var abriu = ligacao.State != ConnectionState.Open;
        if (abriu) await ligacao.OpenAsync(ct);
        try
        {
            await using var cmd = ligacao.CreateCommand();
            cmd.CommandText = sql;
            var v = await cmd.ExecuteScalarAsync(ct);
            return v is DBNull ? null : v;
        }
        finally
        {
            if (abriu) await ligacao.CloseAsync();
        }
    }
}
