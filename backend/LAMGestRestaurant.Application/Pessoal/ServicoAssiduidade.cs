using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Pessoal;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Pessoal;

public record LeitorAssiduidadeDto(int Id, string NumeroSerie, string Nome, bool Activo, DateTime CriadoEmUtc, DateTime? UltimoContactoUtc, string? EnderecoIp, int Marcacoes);
public record AlterarLeitor([Required, StringLength(100)] string Nome, bool Activo);

public record MarcacaoDto(int Id, int? FuncionarioId, string? Funcionario, string NumeroLeitor, DateTime DataUtc, string? Leitor, OrigemMarcacao Origem,
    string? Motivo, string? Utilizador, bool Anulada, string? MotivoAnulacao);

/// <summary>Marcação manual (ex.: esqueceu-se de marcar): data e hora locais «AAAA-MM-DDTHH:mm».</summary>
public record NovaMarcacao([Range(1, int.MaxValue, ErrorMessage = "Escolha o funcionário.")] int FuncionarioId, DateTime DataHora,
    [Required(ErrorMessage = "Indique o motivo.")][StringLength(300, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 300 caracteres.")] string Motivo);

public record AnularMarcacao([Required(ErrorMessage = "Indique o motivo.")][StringLength(300, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 300 caracteres.")] string Motivo);

/// <summary>Dia da semana 0 = segunda … 6 = domingo; horas «HH:mm» (saída menor que a entrada = passa a meia-noite).</summary>
public record HorarioDia([Range(0, 6)] int DiaSemana,
    [Required, RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Hora inválida (HH:mm).")] string Entrada,
    [Required, RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Hora inválida (HH:mm).")] string Saida,
    [Range(0, 600, ErrorMessage = "Intervalo de 0 a 600 minutos.")] int IntervaloMinutos);

public record HorarioDto(int FuncionarioId, string Nome, string? NumeroLeitor, int ToleranciaMinutos, IReadOnlyList<HorarioDia> Dias);

public record GuardarHorario(
    [StringLength(20, ErrorMessage = "O número no leitor tem no máximo 20 caracteres.")][RegularExpression("^[0-9A-Za-z]*$", ErrorMessage = "O número no leitor só tem letras e algarismos.")] string? NumeroLeitor,
    [Range(0, 120, ErrorMessage = "Tolerância de 0 a 120 minutos.")] int ToleranciaMinutos,
    IReadOnlyList<HorarioDia> Dias);

public record NovaJustificacao([Range(1, int.MaxValue, ErrorMessage = "Escolha o funcionário.")] int FuncionarioId, DateOnly DataInicio, DateOnly DataFim, TipoJustificacao Tipo,
    [StringLength(300)] string? Motivo);

public enum SituacaoDia { Normal, Atraso, Incompleta, Falta, Justificada, Folga, SemHorario, Futuro, Presente }

/// <summary>Um dia da folha de ponto (minutos). <see cref="Esperado"/>: «08:00–17:00» do horário, se houver.</summary>
public record DiaPonto(DateOnly Data, string? Esperado, DateTime? EntradaUtc, DateTime? SaidaUtc, int Marcacoes, int MinutosTrabalhados, int MinutosAtraso,
    int MinutosSaidaAntecipada, int MinutosExtra, SituacaoDia Situacao, string? Justificacao);

public record TotaisPonto(int DiasTrabalhados, int MinutosTrabalhados, int Atrasos, int MinutosAtraso, int Faltas, int Justificadas, int MinutosExtra);
public record FolhaFuncionario(int FuncionarioId, string Nome, string Funcao, string? NumeroLeitor, IReadOnlyList<DiaPonto> Dias, TotaisPonto Totais);
public record FolhaPonto(DateOnly Desde, DateOnly Ate, IReadOnlyList<FolhaFuncionario> Funcionarios);

public record EstadoHoje(int FuncionarioId, string Nome, string Funcao, string? Esperado, DateTime? EntradaUtc, DateTime? SaidaUtc, SituacaoDia Situacao, int MinutosAtraso);

public record ResultadoImportacaoMarcacoes(int Linhas, int Novas, int Repetidas, int SemFuncionario, IReadOnlyList<string> Invalidas);

/// <summary>
/// Assiduidade por impressão digital. Os leitores (ZKTeco ADMS/Push) enviam as marcações para /iclock; os de outros modelos
/// importam-se por ficheiro. A primeira marcação do dia é a entrada e a última a saída; cada dia vai de 4 horas antes da
/// entrada do horário até 24 horas depois (os turnos que passam a meia-noite ficam no dia em que começaram). Marcações e
/// justificações nunca se apagam: anulam-se com motivo. Só contam as marcações de leitores activos (ou importadas/manuais).
/// </summary>
public partial class ServicoAssiduidade(IAppDbContext db, IUtilizadorActual actual, IAuditoria auditoria, ConfiguracoesSistema config,
    IConsultaUtilizadores utilizadores, TimeProvider relogio)
{
    public const int MaximoDias = 92;

    [GeneratedRegex(@"^\s*""?([0-9A-Za-z]{1,20})""?\s*[\t,; ]\s*""?(\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(?::\d{2})?|\d{2}/\d{2}/\d{4} \d{2}:\d{2}(?::\d{2})?)")]
    private static partial Regex LinhaMarcacao();

    private static readonly string[] FormatosData = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm"];

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    // ---------------- Leitores ----------------

    /// <summary>
    /// Marcações enviadas pelo leitor (tabela ATTLOG do protocolo ADMS: «número\tAAAA-MM-DD HH:mm:ss\t…» por linha, em hora local).
    /// Um leitor desconhecido fica registado inactivo; as suas marcações guardam-se e passam a contar quando for activado.
    /// </summary>
    public async Task<int> RegistarDoLeitorAsync(string numeroSerie, string? ip, string corpo)
    {
        var leitor = await LeitorAsync(numeroSerie, ip);
        var fuso = await config.FusoAsync();
        var lidas = new List<(string Numero, DateTime Utc)>();
        foreach (var linha in corpo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var campos = linha.Split('\t');
            if (campos.Length < 2 || campos[0].Length is 0 or > 20) continue;
            if (!DateTime.TryParseExact(campos[1].Trim(), FormatosData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) continue;
            lidas.Add((campos[0].Trim(), TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso)));
        }
        await GravarAsync(lidas, OrigemMarcacao.Leitor, leitor.Id);
        await db.SaveChangesAsync();
        return lidas.Count; // o leitor só precisa de saber quantas recebeu (as repetidas não entram outra vez)
    }

    /// <summary>Contacto do leitor (pedido de opções ou de comandos): regista-o e actualiza o último contacto.</summary>
    public async Task ContactoAsync(string numeroSerie, string? ip)
    {
        await LeitorAsync(numeroSerie, ip);
        await db.SaveChangesAsync();
    }

    private async Task<LeitorAssiduidade> LeitorAsync(string numeroSerie, string? ip)
    {
        var sn = numeroSerie.Trim();
        if (sn.Length is 0 or > 50 || !sn.All(char.IsAsciiLetterOrDigit))
            throw new RegraNegocioException("Número de série inválido.");
        var leitor = await db.LeitoresAssiduidade.FirstOrDefaultAsync(l => l.NumeroSerie == sn);
        if (leitor is null)
        {
            leitor = new LeitorAssiduidade { NumeroSerie = sn, Nome = $"Leitor {sn}", Activo = false, CriadoEmUtc = Agora };
            db.LeitoresAssiduidade.Add(leitor);
            auditoria.Registar("assiduidade.leitor-novo", "LeitorAssiduidade", null, new { NumeroSerie = sn, Ip = ip });
        }
        leitor.UltimoContactoUtc = Agora;
        leitor.EnderecoIp = ip;
        await db.SaveChangesAsync();
        return leitor;
    }

    public async Task<IReadOnlyList<LeitorAssiduidadeDto>> LeitoresAsync(CancellationToken ct) =>
        await db.LeitoresAssiduidade.AsNoTracking().OrderByDescending(l => l.Activo).ThenBy(l => l.Nome)
            .Select(l => new LeitorAssiduidadeDto(l.Id, l.NumeroSerie, l.Nome, l.Activo, l.CriadoEmUtc, l.UltimoContactoUtc, l.EnderecoIp,
                db.MarcacoesAssiduidade.Count(m => m.LeitorAssiduidadeId == l.Id)))
            .ToListAsync(ct);

    public async Task<LeitorAssiduidadeDto> AlterarLeitorAsync(int id, AlterarLeitor dados)
    {
        var l = await db.LeitoresAssiduidade.FindAsync(id) ?? throw new NaoEncontradoException("Leitor não encontrado.");
        auditoria.Registar(dados.Activo == l.Activo ? "assiduidade.leitor-editar" : dados.Activo ? "assiduidade.leitor-activar" : "assiduidade.leitor-desactivar",
            "LeitorAssiduidade", id, new { l.NumeroSerie, dados.Nome });
        l.Nome = dados.Nome.Trim();
        l.Activo = dados.Activo;
        await db.SaveChangesAsync();
        return (await LeitoresAsync(default)).Single(x => x.Id == id);
    }

    // ---------------- Marcações ----------------

    /// <summary>Ficheiro exportado do leitor (USB): «número;data hora» por linha (CSV, TXT ou attlog.dat). Repetidas não entram.</summary>
    public async Task<ResultadoImportacaoMarcacoes> ImportarAsync(Stream ficheiro, CancellationToken ct)
    {
        ExigirCorrigir();
        using var leitor = new StreamReader(ficheiro);
        var texto = await leitor.ReadToEndAsync(ct);
        var fuso = await config.FusoAsync();
        var lidas = new List<(string Numero, DateTime Utc)>();
        var invalidas = new List<string>();
        var n = 0;
        foreach (var linha in texto.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(linha)) continue;
            n++;
            var m = LinhaMarcacao().Match(linha);
            if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value.Replace('T', ' '), FormatosData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            {
                if (invalidas.Count < 20 && n > 1) invalidas.Add($"Linha {n}: {linha.Trim()[..Math.Min(60, linha.Trim().Length)]}"); // a 1.ª pode ser o cabeçalho
                continue;
            }
            lidas.Add((m.Groups[1].Value, TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso)));
        }
        if (lidas.Count > 50_000)
            throw new RegraNegocioException("O ficheiro tem mais de 50 000 marcações. Divida-o por períodos.");
        var novas = await GravarAsync(lidas, OrigemMarcacao.Importacao, null);
        var numeros = lidas.Select(l => l.Numero).Distinct().ToList();
        var conhecidos = await db.Funcionarios.Where(f => f.NumeroLeitor != null && numeros.Contains(f.NumeroLeitor)).Select(f => f.NumeroLeitor!).ToListAsync(ct);
        auditoria.Registar("assiduidade.importar", "MarcacaoAssiduidade", null, new { Linhas = n, Novas = novas });
        await db.SaveChangesAsync(ct);
        return new ResultadoImportacaoMarcacoes(n, novas, lidas.Count - novas, lidas.Count(l => !conhecidos.Contains(l.Numero)), invalidas);
    }

    /// <summary>Grava as marcações novas (a mesma pessoa no mesmo segundo só entra uma vez) ligadas ao funcionário com esse número.</summary>
    private async Task<int> GravarAsync(IReadOnlyList<(string Numero, DateTime Utc)> lidas, OrigemMarcacao origem, int? leitorId)
    {
        if (lidas.Count == 0) return 0;
        var numeros = lidas.Select(l => l.Numero).Distinct().ToList();
        var funcionarios = await db.Funcionarios.Where(f => f.NumeroLeitor != null && numeros.Contains(f.NumeroLeitor))
            .ToDictionaryAsync(f => f.NumeroLeitor!, f => f.Id);
        var de = lidas.Min(l => l.Utc);
        var ate = lidas.Max(l => l.Utc);
        var existentes = (await db.MarcacoesAssiduidade.Where(m => numeros.Contains(m.NumeroLeitor) && m.DataUtc >= de && m.DataUtc <= ate)
            .Select(m => new { m.NumeroLeitor, m.DataUtc }).ToListAsync()).Select(m => (m.NumeroLeitor, m.DataUtc)).ToHashSet();
        var novas = 0;
        foreach (var (numero, utc) in lidas.Distinct())
        {
            if (!existentes.Add((numero, utc))) continue;
            db.MarcacoesAssiduidade.Add(new MarcacaoAssiduidade
            {
                NumeroLeitor = numero, FuncionarioId = funcionarios.TryGetValue(numero, out var f) ? f : null, DataUtc = utc,
                LeitorAssiduidadeId = leitorId, Origem = origem, CriadoEmUtc = Agora,
            });
            novas++;
        }
        return novas;
    }

    public async Task<IReadOnlyList<MarcacaoDto>> MarcacoesAsync(DateOnly desde, DateOnly ate, int? funcionarioId, CancellationToken ct)
    {
        Validar(desde, ate);
        var (inicio, fim) = await IntervaloAsync(desde, ate);
        var q = db.MarcacoesAssiduidade.AsNoTracking().Where(m => m.DataUtc >= inicio && m.DataUtc < fim);
        if (funcionarioId is int f) q = q.Where(m => m.FuncionarioId == f);
        var linhas = await q.OrderBy(m => m.DataUtc).Take(20_000)
            .Select(m => new { m, Funcionario = m.Funcionario != null ? m.Funcionario.Nome : null, Leitor = m.Leitor != null ? m.Leitor.Nome : null })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(linhas.Where(l => l.m.UtilizadorId != null).Select(l => l.m.UtilizadorId!.Value).Distinct(), ct);
        return [.. linhas.Select(l => new MarcacaoDto(l.m.Id, l.m.FuncionarioId, l.Funcionario, l.m.NumeroLeitor, l.m.DataUtc, l.Leitor, l.m.Origem, l.m.Motivo,
            l.m.UtilizadorId is int u ? nomes.GetValueOrDefault(u) : null, l.m.Anulada, l.m.MotivoAnulacao))];
    }

    public async Task<MarcacaoDto> MarcarManualAsync(NovaMarcacao dados)
    {
        ExigirCorrigir();
        var f = await db.Funcionarios.FindAsync(dados.FuncionarioId) ?? throw new NaoEncontradoException("Funcionário não encontrado.");
        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dados.DataHora, DateTimeKind.Unspecified), await config.FusoAsync());
        if (utc > Agora.AddMinutes(5))
            throw new RegraNegocioException("A marcação não pode ser no futuro.");
        var m = new MarcacaoAssiduidade
        {
            NumeroLeitor = f.NumeroLeitor ?? $"F{f.Id}", FuncionarioId = f.Id, DataUtc = utc, Origem = OrigemMarcacao.Manual,
            Motivo = dados.Motivo.Trim(), UtilizadorId = actual.Id, CriadoEmUtc = Agora,
        };
        db.MarcacoesAssiduidade.Add(m);
        await db.SaveChangesAsync();
        auditoria.Registar("assiduidade.marcar", "MarcacaoAssiduidade", m.Id, new { Funcionario = f.Nome, dados.DataHora, m.Motivo });
        await db.SaveChangesAsync();
        return (await MarcacoesAsync(DateOnly.FromDateTime(dados.DataHora), DateOnly.FromDateTime(dados.DataHora), f.Id, default)).Single(x => x.Id == m.Id);
    }

    public async Task AnularMarcacaoAsync(int id, AnularMarcacao dados)
    {
        ExigirCorrigir();
        var m = await db.MarcacoesAssiduidade.FindAsync(id) ?? throw new NaoEncontradoException("Marcação não encontrada.");
        if (m.Anulada) throw new RegraNegocioException("A marcação já está anulada.");
        m.Anulada = true;
        m.AnuladaEmUtc = Agora;
        m.AnuladaPorId = actual.Id;
        m.MotivoAnulacao = dados.Motivo.Trim();
        auditoria.Registar("assiduidade.anular-marcacao", "MarcacaoAssiduidade", id, new { m.NumeroLeitor, m.DataUtc, Motivo = m.MotivoAnulacao });
        await db.SaveChangesAsync();
    }

    // ---------------- Horários e justificações ----------------

    public async Task<IReadOnlyList<HorarioDto>> HorariosAsync(CancellationToken ct)
    {
        var funcionarios = await db.Funcionarios.AsNoTracking().Where(f => f.Activo).OrderBy(f => f.Nome)
            .Select(f => new { f.Id, f.Nome, f.NumeroLeitor, f.ToleranciaMinutos }).ToListAsync(ct);
        var horarios = await db.HorariosFuncionarios.AsNoTracking().ToListAsync(ct);
        return [.. funcionarios.Select(f => new HorarioDto(f.Id, f.Nome, f.NumeroLeitor, f.ToleranciaMinutos,
            [.. horarios.Where(h => h.FuncionarioId == f.Id).OrderBy(h => h.DiaSemana)
                .Select(h => new HorarioDia(h.DiaSemana, h.Entrada.ToString("HH:mm"), h.Saida.ToString("HH:mm"), h.IntervaloMinutos))]))];
    }

    /// <summary>Número no leitor, tolerância e horário semanal. As marcações já recebidas com esse número passam a ser do funcionário.</summary>
    public async Task<HorarioDto> GuardarHorarioAsync(int funcionarioId, GuardarHorario dados)
    {
        ExigirCorrigir();
        if (dados.Dias.Select(d => d.DiaSemana).Distinct().Count() != dados.Dias.Count)
            throw new RegraNegocioException("O mesmo dia aparece mais de uma vez.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var f = await db.Funcionarios.FindAsync(funcionarioId) ?? throw new NaoEncontradoException("Funcionário não encontrado.");
        var numero = string.IsNullOrWhiteSpace(dados.NumeroLeitor) ? null : dados.NumeroLeitor.Trim();
        if (numero is not null && await db.Funcionarios.AnyAsync(x => x.Id != funcionarioId && x.NumeroLeitor == numero))
            throw new ConflitoException($"O número {numero} do leitor já é de outro funcionário.");
        if (numero != f.NumeroLeitor)
        {
            if (numero is not null)
                await db.MarcacoesAssiduidade.Where(m => m.NumeroLeitor == numero && m.FuncionarioId == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.FuncionarioId, funcionarioId));
            f.NumeroLeitor = numero;
        }
        f.ToleranciaMinutos = dados.ToleranciaMinutos;
        var actuais = await db.HorariosFuncionarios.Where(h => h.FuncionarioId == funcionarioId).ToListAsync();
        foreach (var h in actuais.Where(h => dados.Dias.All(d => d.DiaSemana != h.DiaSemana)))
            db.HorariosFuncionarios.Remove(h); // horário semanal (configuração, não histórico): o dia deixa de ter turno
        foreach (var d in dados.Dias)
        {
            var h = actuais.FirstOrDefault(x => x.DiaSemana == d.DiaSemana);
            if (h is null) db.HorariosFuncionarios.Add(h = new HorarioFuncionario { FuncionarioId = funcionarioId, DiaSemana = d.DiaSemana });
            h.Entrada = TimeOnly.ParseExact(d.Entrada, "HH:mm");
            h.Saida = TimeOnly.ParseExact(d.Saida, "HH:mm");
            h.IntervaloMinutos = d.IntervaloMinutos;
        }
        auditoria.Registar("assiduidade.horario", "Funcionario", funcionarioId, new { f.Nome, NumeroLeitor = numero, dados.ToleranciaMinutos, Dias = dados.Dias.Count });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await HorariosAsync(default)).Single(x => x.FuncionarioId == funcionarioId);
    }

    public async Task<int> JustificarAsync(NovaJustificacao dados)
    {
        ExigirCorrigir();
        if (dados.DataFim < dados.DataInicio)
            throw new RegraNegocioException("A data final é anterior à inicial.");
        if (dados.DataFim.DayNumber - dados.DataInicio.DayNumber > 366)
            throw new RegraNegocioException("No máximo um ano de cada vez.");
        var f = await db.Funcionarios.FindAsync(dados.FuncionarioId) ?? throw new NaoEncontradoException("Funcionário não encontrado.");
        var dias = 0;
        for (var d = dados.DataInicio; d <= dados.DataFim; d = d.AddDays(1), dias++)
            db.JustificacoesAusencia.Add(new JustificacaoAusencia
            {
                FuncionarioId = f.Id, Data = d, Tipo = dados.Tipo, Motivo = string.IsNullOrWhiteSpace(dados.Motivo) ? null : dados.Motivo.Trim(),
                UtilizadorId = actual.Id ?? 0, CriadoEmUtc = Agora,
            });
        auditoria.Registar("assiduidade.justificar", "Funcionario", f.Id, new { f.Nome, dados.DataInicio, dados.DataFim, dados.Tipo, dados.Motivo });
        await db.SaveChangesAsync();
        return dias;
    }

    public async Task AnularJustificacoesAsync(int funcionarioId, DateOnly data, AnularMarcacao dados)
    {
        ExigirCorrigir();
        var lista = await db.JustificacoesAusencia.Where(j => j.FuncionarioId == funcionarioId && j.Data == data && !j.Anulada).ToListAsync();
        if (lista.Count == 0) throw new NaoEncontradoException("Não há justificação nesse dia.");
        lista.ForEach(j => j.Anulada = true);
        auditoria.Registar("assiduidade.anular-justificacao", "Funcionario", funcionarioId, new { Data = data, Motivo = dados.Motivo.Trim() });
        await db.SaveChangesAsync();
    }

    // ---------------- Folha de ponto ----------------

    public async Task<FolhaPonto> FolhaAsync(DateOnly desde, DateOnly ate, int? funcionarioId, CancellationToken ct)
    {
        Validar(desde, ate);
        var fuso = await config.FusoAsync();
        var agoraLocal = TimeZoneInfo.ConvertTimeFromUtc(Agora, fuso);
        var funcionarios = await db.Funcionarios.AsNoTracking().Where(f => f.Activo && (funcionarioId == null || f.Id == funcionarioId)).OrderBy(f => f.Nome)
            .Select(f => new { f.Id, f.Nome, f.Funcao, f.NumeroLeitor, f.ToleranciaMinutos }).ToListAsync(ct);
        var ids = funcionarios.Select(f => f.Id).ToList();
        var horarios = await db.HorariosFuncionarios.AsNoTracking().Where(h => ids.Contains(h.FuncionarioId)).ToListAsync(ct);
        // Janela larga: os turnos da noite e as 4 horas antes da entrada.
        var (inicio, fim) = await IntervaloAsync(desde.AddDays(-1), ate.AddDays(1));
        var marcacoes = await db.MarcacoesAssiduidade.AsNoTracking()
            .Where(m => m.FuncionarioId != null && ids.Contains(m.FuncionarioId.Value) && !m.Anulada && m.DataUtc >= inicio && m.DataUtc < fim
                        && (m.Leitor == null || m.Leitor.Activo))
            .Select(m => new { FuncionarioId = m.FuncionarioId!.Value, m.DataUtc }).ToListAsync(ct);
        var justificacoes = await db.JustificacoesAusencia.AsNoTracking()
            .Where(j => ids.Contains(j.FuncionarioId) && !j.Anulada && j.Data >= desde && j.Data <= ate).ToListAsync(ct);

        var folha = funcionarios.Select(f =>
        {
            var doFuncionario = marcacoes.Where(m => m.FuncionarioId == f.Id).Select(m => TimeZoneInfo.ConvertTimeFromUtc(m.DataUtc, fuso)).Order().ToList();
            var dias = new List<DiaPonto>();
            for (var d = desde; d <= ate; d = d.AddDays(1))
            {
                var h = horarios.FirstOrDefault(x => x.FuncionarioId == f.Id && x.DiaSemana == DiaSemana(d));
                var (de, a) = Janela(d, h);
                var noDia = doFuncionario.Where(x => x >= de && x < a).ToList();
                var j = justificacoes.FirstOrDefault(x => x.FuncionarioId == f.Id && x.Data == d);
                dias.Add(CalcularDia(d, h, f.ToleranciaMinutos, noDia, j?.Tipo, agoraLocal, fuso));
            }
            var totais = new TotaisPonto(dias.Count(x => x.Marcacoes > 0), dias.Sum(x => x.MinutosTrabalhados), dias.Count(x => x.MinutosAtraso > 0),
                dias.Sum(x => x.MinutosAtraso), dias.Count(x => x.Situacao == SituacaoDia.Falta), dias.Count(x => x.Situacao == SituacaoDia.Justificada), dias.Sum(x => x.MinutosExtra));
            return new FolhaFuncionario(f.Id, f.Nome, f.Funcao.ToString(), f.NumeroLeitor, dias, totais);
        }).ToList();
        return new FolhaPonto(desde, ate, folha);
    }

    /// <summary>Quem já entrou, saiu, está atrasado ou ainda não marcou hoje (dia do horário de cada um).</summary>
    public async Task<IReadOnlyList<EstadoHoje>> HojeAsync(CancellationToken ct)
    {
        var hoje = await config.HojeAsync(relogio);
        var folha = await FolhaAsync(hoje, hoje, null, ct);
        return [.. folha.Funcionarios.Select(f => (f, Dia: f.Dias[0]))
            .Select(x => new EstadoHoje(x.f.FuncionarioId, x.f.Nome, x.f.Funcao, x.Dia.Esperado, x.Dia.EntradaUtc, x.Dia.SaidaUtc, x.Dia.Situacao, x.Dia.MinutosAtraso))
            .OrderBy(e => e.Situacao switch { SituacaoDia.Atraso => 0, SituacaoDia.Falta => 1, SituacaoDia.Presente => 2, _ => 3 }).ThenBy(e => e.Nome)];
    }

    public static int DiaSemana(DateOnly d) => ((int)d.DayOfWeek + 6) % 7;

    /// <summary>Janela local do dia: de 4 h antes da entrada do horário (ou 04:00 sem horário) até 24 h depois.</summary>
    public static (DateTime De, DateTime Ate) Janela(DateOnly d, HorarioFuncionario? h)
    {
        var de = d.ToDateTime(h?.Entrada ?? new TimeOnly(8, 0)).AddHours(-4);
        return (de, de.AddHours(24));
    }

    /// <summary>Cálculo de um dia (horas locais): entrada = 1.ª marcação, saída = última; atraso só acima da tolerância.</summary>
    public static DiaPonto CalcularDia(DateOnly d, HorarioFuncionario? h, int tolerancia, IReadOnlyList<DateTime> marcacoes, TipoJustificacao? justificacao,
        DateTime agoraLocal, TimeZoneInfo fuso)
    {
        DateTime? inicioEsperado = h is null ? null : d.ToDateTime(h.Entrada);
        DateTime? fimEsperado = h is null ? null : d.ToDateTime(h.Saida).AddDays(h.Saida <= h.Entrada ? 1 : 0);
        var esperado = h is null ? null : $"{h.Entrada:HH:mm}–{h.Saida:HH:mm}";
        string? nomeJustificacao = justificacao?.ToString();
        DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso);

        if (marcacoes.Count == 0)
        {
            SituacaoDia situacao;
            if (justificacao is not null) situacao = SituacaoDia.Justificada;
            else if (h is null) situacao = SituacaoDia.Folga;
            else if (agoraLocal < inicioEsperado) situacao = SituacaoDia.Futuro;
            // Turno a decorrer sem marcação: atrasado depois da tolerância.
            else if (agoraLocal < fimEsperado) situacao = agoraLocal > inicioEsperado!.Value.AddMinutes(tolerancia) ? SituacaoDia.Atraso : SituacaoDia.Futuro;
            else situacao = SituacaoDia.Falta;
            var atrasoSemMarcar = situacao == SituacaoDia.Atraso ? (int)(agoraLocal - inicioEsperado!.Value).TotalMinutes : 0;
            return new DiaPonto(d, esperado, null, null, 0, 0, atrasoSemMarcar, 0, 0, situacao, nomeJustificacao);
        }

        var entrada = marcacoes[0];
        DateTime? saida = marcacoes.Count > 1 ? marcacoes[^1] : null;
        var atraso = inicioEsperado is DateTime ie && (entrada - ie).TotalMinutes > tolerancia ? (int)(entrada - ie).TotalMinutes : 0;
        var trabalhados = 0;
        var antecipada = 0;
        var extra = 0;
        if (saida is DateTime s)
        {
            var bruto = (int)(s - entrada).TotalMinutes;
            var intervalo = h?.IntervaloMinutos ?? 0;
            trabalhados = Math.Max(0, bruto > intervalo * 2 ? bruto - intervalo : bruto);
            if (fimEsperado is DateTime fe && s < fe) antecipada = (int)(fe - s).TotalMinutes;
            if (h is not null)
            {
                var previsto = (int)(fimEsperado!.Value - inicioEsperado!.Value).TotalMinutes - intervalo;
                extra = Math.Max(0, trabalhados - previsto);
            }
        }
        // Uma só marcação: dentro do turno ainda está presente; depois dele, falta a saída (incompleta).
        var aDecorrer = fimEsperado is DateTime fe2 ? fe2 > agoraLocal : d == DateOnly.FromDateTime(agoraLocal);
        SituacaoDia sit;
        if (atraso > 0 && (saida is not null || aDecorrer)) sit = SituacaoDia.Atraso;
        else if (saida is not null) sit = SituacaoDia.Normal;
        else sit = aDecorrer ? SituacaoDia.Presente : SituacaoDia.Incompleta;
        return new DiaPonto(d, esperado, Utc(entrada), saida is DateTime sd ? Utc(sd) : null, marcacoes.Count, trabalhados, atraso, antecipada, extra, sit, nomeJustificacao);
    }

    private async Task<(DateTime, DateTime)> IntervaloAsync(DateOnly desde, DateOnly ate)
    {
        var fuso = await config.FusoAsync();
        DateTime Utc(DateOnly d) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), fuso);
        return (Utc(desde), Utc(ate.AddDays(1)));
    }

    private static void Validar(DateOnly desde, DateOnly ate)
    {
        if (ate < desde) throw new RegraNegocioException("A data final é anterior à inicial.");
        if (ate.DayNumber - desde.DayNumber > MaximoDias) throw new RegraNegocioException($"No máximo {MaximoDias} dias de cada vez.");
    }

    private void ExigirCorrigir()
    {
        if (!actual.TemPermissao(Permissoes.AssiduidadeCorrigir))
            throw new AcessoNegadoException("Não tem permissão para corrigir a assiduidade.");
    }
}
