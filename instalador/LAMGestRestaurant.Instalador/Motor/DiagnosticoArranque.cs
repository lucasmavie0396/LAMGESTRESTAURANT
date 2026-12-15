using System.Globalization;

namespace LAMGestRestaurant.Instalador.Motor;

public enum TipoCorreccao { ArrancarSql, DarAcessoBase, MudarPorta, EsperarMais }

/// <summary>Correcção proposta ao utilizador (Descricao) e os dados para a fazer.</summary>
public sealed record Correccao(TipoCorreccao Tipo, string Descricao, int? NovaPorta = null, bool Https = false, string? ServicoSql = null);

/// <summary>O serviço não confirmou o arranque: a mensagem diz a causa e, se houver, a correcção que o instalador pode fazer.</summary>
public sealed class ArranqueFalhouException(string mensagem, Correccao? correccao) : InvalidOperationException(mensagem)
{
    public Correccao? Correccao { get; } = correccao;
}

/// <summary>
/// Quando o serviço arranca mas /api/saude não confirma a base de dados, diz porquê em vez de só «veja os logs»:
/// sem ligação à base, porta ocupada por outro programa, serviço que parou, ou o último erro que o próprio serviço registou.
/// </summary>
internal static class DiagnosticoArranque
{
    // Como no outputTemplate do Serilog da API: «2026-12-15 18:34:28.351 +02:00 [ERR] …» (zzz escreve +hh:mm).
    private const string FormatoHora = "yyyy-MM-dd HH:mm:ss.fff zzz";
    private const int TamanhoHora = 30;
    private const int TamanhoMaximoErro = 400;

    /// <summary>O que se observou durante a espera.</summary>
    /// <param name="Respondeu">/api/saude respondeu pelo menos uma vez (mas com a base desligada).</param>
    /// <param name="ServicoParado">No fim da espera o serviço já não está em execução.</param>
    /// <param name="DonoPorta">Programa que escuta na porta HTTP (null = ninguém; "" = não identificado).</param>
    /// <param name="ErroLog">Último erro do log escrito desde o arranque (null = nenhum).</param>
    /// <param name="HaLogRecente">Algum log foi escrito desde o arranque.</param>
    /// <param name="SqlEmExecucao">Serviço do SQL Server desta instância em execução (null = instância de outro computador ou desconhecido).</param>
    /// <param name="DonoPortaHttps">Programa que escuta na porta HTTPS (como DonoPorta).</param>
    public sealed record Observacao(bool Respondeu, bool ServicoParado, string? DonoPorta, string? ErroLog, bool HaLogRecente,
        bool? SqlEmExecucao = null, string? DonoPortaHttps = null);

    public static string Mensagem(Observacao ob, int porta, string instancia, string baseDados, string pastaLogs, int? portaHttps = null)
    {
        var partes = new List<string>();

        if (ob.Respondeu || ErroDeBaseDados(ob.ErroLog))
            partes.Add(ob.SqlEmExecucao == false
                ? $"O serviço do SQL Server da instância «{instancia}» está parado: o LAMGest não consegue ligar à base de dados «{baseDados}»."
                : $"O LAMGest não consegue ligar à base de dados «{baseDados}» na instância «{instancia}». "
                  + "Confirme que o SQL Server está em execução e que o nome da instância está certo.");
        else if (DeOutroPrograma(ob.DonoPorta))
            partes.Add(Ocupada(porta, ob.DonoPorta!));
        else if (portaHttps is int ph && DeOutroPrograma(ob.DonoPortaHttps))
            partes.Add(Ocupada(ph, ob.DonoPortaHttps!));
        else if (ob.ServicoParado)
            partes.Add($"O serviço arrancou mas parou logo a seguir e não respondeu em http://localhost:{porta}/api/saude.");
        else
            partes.Add($"O serviço está em execução mas não respondeu em http://localhost:{porta}/api/saude. O computador pode estar lento a arrancar.");

        if (ob.ErroLog is not null)
            partes.Add("Último erro registado pelo serviço: " + ob.ErroLog);
        else if (!ob.HaLogRecente && !ob.Respondeu)
            partes.Add("O serviço não escreveu nenhum registo: o erro está no Visualizador de Eventos do Windows (Registos do Windows → Aplicação).");

        partes.Add($"Logs em {pastaLogs}.");
        return string.Join(Environment.NewLine + Environment.NewLine, partes);
    }

    private static string Ocupada(int porta, string dono) => dono == ""
        ? $"A porta {porta} está ocupada por outro programa e o LAMGest não consegue usá-la."
        : $"A porta {porta} está ocupada pelo programa «{dono}» e o LAMGest não consegue usá-la.";

    /// <summary>
    /// Correcção que o instalador sabe fazer sozinho, mostrada antes e feita só com o botão «Resolver e continuar».
    /// Nunca fecha programas de terceiros nem mexe nos dados da base.
    /// </summary>
    public static Correccao? Propor(Observacao ob, string? servicoSql, int porta, int? portaHttps, Func<int, bool> ocupada)
    {
        if (ob.Respondeu || ErroDeBaseDados(ob.ErroLog))
            return ob.SqlEmExecucao == false && servicoSql is not null
                ? new Correccao(TipoCorreccao.ArrancarSql, $"Arrancar o SQL Server (serviço {servicoSql}), pô-lo a arrancar automaticamente com o Windows e voltar a dar ao LAMGest acesso à base de dados.", ServicoSql: servicoSql)
                : new Correccao(TipoCorreccao.DarAcessoBase, "Voltar a dar ao serviço do LAMGest acesso à base de dados e reescrever a configuração do serviço.");

        if (DeOutroPrograma(ob.DonoPorta))
            return PropostaPorta(false, porta, ocupada, portaHttps, ob.DonoPorta!);
        if (portaHttps is int ph && DeOutroPrograma(ob.DonoPortaHttps))
            return PropostaPorta(true, ph, ocupada, porta, ob.DonoPortaHttps!);

        return ob.ServicoParado ? null
            : new Correccao(TipoCorreccao.EsperarMais, "Esperar mais tempo pelo arranque (até 5 minutos) e verificar de novo.");
    }

    private static Correccao? PropostaPorta(bool https, int de, Func<int, bool> ocupada, int? outra, string dono) =>
        PrimeiraLivre(de, ocupada, outra) is int para
            ? new Correccao(TipoCorreccao.MudarPorta,
                $"Passar o LAMGest da porta {de} para a porta {para}{(https ? " (HTTPS)" : "")}, livre neste computador, e abrir essa porta na firewall. "
                + (dono == "" ? "O outro programa não é alterado." : $"O programa «{dono}» não é alterado.")
                + " Os postos e tablets passam a usar a porta nova (volte a correr o Setup nos postos ou emparelhe os tablets).",
                NovaPorta: para, Https: https)
            : null;

    private static bool DeOutroPrograma(string? dono) =>
        dono is not null && !string.Equals(dono, Requisitos.ProcessoLamgest, StringComparison.OrdinalIgnoreCase);

    /// <summary>Erro do log que aponta para o SQL Server (o serviço pode ter parado antes de responder).</summary>
    internal static bool ErroDeBaseDados(string? erro) =>
        erro is not null && (erro.Contains("SqlException", StringComparison.OrdinalIgnoreCase)
                             || erro.Contains("Login failed", StringComparison.OrdinalIgnoreCase)
                             || erro.Contains("Cannot open database", StringComparison.OrdinalIgnoreCase)
                             || erro.Contains("network-related", StringComparison.OrdinalIgnoreCase));

    /// <summary>Primeira porta livre a partir de porta+10 (8080 → 8090, 8443 → 8453), nas 100 seguintes; null se nenhuma.</summary>
    public static int? PrimeiraLivre(int porta, Func<int, bool> ocupada, int? evitar = null)
    {
        for (var p = porta + 10; p < porta + 110 && p <= 65535; p++)
            if (p != evitar && !ocupada(p))
                return p;
        return null;
    }

    /// <summary>
    /// Serviço Windows do SQL Server de uma instância deste computador (MSSQLSERVER ou MSSQL$NOME); null se a instância
    /// for de outro computador (não se arranca nada à distância).
    /// </summary>
    public static string? ServicoSqlLocal(string instancia, string nomeComputador)
    {
        var partes = instancia.Trim().Split('\\', 2);
        var anfitriao = partes[0].Split(',')[0];
        var local = anfitriao is "." or "(local)" or "localhost" or "127.0.0.1"
                    || string.Equals(anfitriao, nomeComputador, StringComparison.OrdinalIgnoreCase);
        if (!local) return null;
        return partes.Length == 1 || partes[1].Length == 0 || string.Equals(partes[1], "MSSQLSERVER", StringComparison.OrdinalIgnoreCase)
            ? "MSSQLSERVER" : "MSSQL$" + partes[1].ToUpperInvariant();
    }

    /// <summary>Último erro (ERR/FTL) escrito a partir de <paramref name="desde"/>, com a primeira linha da excepção.</summary>
    public static string? UltimoErro(IEnumerable<string> linhas, DateTimeOffset desde)
    {
        string? erro = null;
        var aSeguir = false;
        foreach (var linha in linhas)
        {
            if (Hora(linha) is { } hora)
            {
                aSeguir = false;
                if (hora < desde || linha.Length < TamanhoHora + 7) continue;
                var nivel = linha.Substring(TamanhoHora, 7);
                if (nivel is not (" [ERR] " or " [FTL] ")) continue;
                erro = linha[(TamanhoHora + 7)..].Trim();
                aSeguir = true;
            }
            else if (aSeguir && !string.IsNullOrWhiteSpace(linha))
            {
                // Primeira linha da excepção: é ela que traz a causa (ex.: «address already in use», «Login failed»).
                erro += " — " + linha.Trim();
                aSeguir = false;
            }
        }
        return erro is null ? null : erro.Length <= TamanhoMaximoErro ? erro : erro[..TamanhoMaximoErro] + "…";
    }

    /// <summary>Lê os logs do serviço alterados desde o arranque (partilhados: o serviço pode tê-los abertos).</summary>
    public static (string? Erro, bool HaLogRecente) LerLogs(string pastaLogs, DateTimeOffset desde)
    {
        if (!Directory.Exists(pastaLogs)) return (null, false);
        var ficheiros = new DirectoryInfo(pastaLogs).GetFiles("lamgest-*.log")
            .Where(f => f.LastWriteTimeUtc >= desde.UtcDateTime.AddSeconds(-5))
            .OrderBy(f => f.LastWriteTimeUtc)
            .ToList();
        string? erro = null;
        foreach (var f in ficheiros)
        {
            try
            {
                using var fluxo = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var leitor = new StreamReader(fluxo);
                var linhas = new List<string>();
                while (leitor.ReadLine() is { } l) linhas.Add(l);
                erro = UltimoErro(linhas, desde) ?? erro;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return (erro, ficheiros.Count > 0);
    }

    private static DateTimeOffset? Hora(string linha) =>
        linha.Length >= TamanhoHora
        && DateTimeOffset.TryParseExact(linha[..TamanhoHora], FormatoHora, CultureInfo.InvariantCulture, DateTimeStyles.None, out var h)
            ? h : null;
}
