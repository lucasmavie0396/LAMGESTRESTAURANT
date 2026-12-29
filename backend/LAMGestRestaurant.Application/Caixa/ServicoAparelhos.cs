using System.Collections.Concurrent;
using System.Security.Cryptography;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary>Tablet/telemóvel com a app de venda, para Configurações → Postos.</summary>
public sealed record AparelhoDto(
    int Id, int TerminalId, string Posto, string Nome, string? Modelo, string? VersaoApp, EstadoAparelho Estado,
    DateTime EmparelhadoEmUtc, bool Online, DateTime? VistoEmUtc, string? VistoEndereco, string? VistoPor,
    DateTime? BloqueadoEmUtc, string? BloqueadoPor, string? MotivoBloqueio, IReadOnlyList<int> Zonas,
    bool AppActualizavel = false, DateTime? ActualizarPedidoEmUtc = null, string? ActualizarErro = null);

public sealed record GuardarAparelho(string Nome, IReadOnlyList<int>? Zonas);

public sealed record DefinirMaximoTablets(int Maximo);

/// <summary>Dados que a app de venda envia ao emparelhar (versões antigas só enviam o código).</summary>
public sealed record Emparelhar(string? Codigo, string? Nome = null, string? Modelo = null, string? Versao = null, string? TokenAnterior = null);

/// <summary>Estado do aparelho para a própria app (token válido).</summary>
public sealed record EstadoAparelhoApp(int Id, string Nome, int TerminalId);

/// <summary>
/// Registo dos aparelhos da app de venda: cada um recebe um token no emparelhamento (guardado só em hash) e envia-o em todos
/// os pedidos. Bloqueado ou removido, o servidor recusa o aparelho (e a sessão aberta nele). Limite opcional por posto.
/// </summary>
public class ServicoAparelhos(IAppDbContext db, IUtilizadorActual actual, IAuditoria auditoria, IConsultaUtilizadores utilizadores, TimeProvider relogio)
{
    /// <summary>Sinais de presença mais próximos do que isto (mesmo utilizador e endereço) não se gravam.</summary>
    private static readonly TimeSpan IntervaloVisto = TimeSpan.FromSeconds(30);
    /// <summary>Verificações em memória: um bloqueio feito noutro servidor (não há) ou por SQL leva no máximo isto a aplicar-se.</summary>
    private static readonly TimeSpan Cache = TimeSpan.FromSeconds(15);
    private static readonly ConcurrentDictionary<string, (Verificacao Resultado, DateTime Expira)> verificacoes = new();

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    /// <summary>Resultado da verificação de um token: o aparelho ligado ou o motivo da recusa.</summary>
    public sealed record Verificacao(AparelhoLigado? Aparelho, string? Erro, DateTime? VistoEmUtc, int? VistoUtilizadorId, string? VistoEndereco);

    public static string NovoToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Esquece as verificações em memória (depois de bloquear, remover ou mudar as zonas).</summary>
    public static void LimparCache() => verificacoes.Clear();

    public static IReadOnlyList<int> LerZonas(string? zonas) =>
        string.IsNullOrWhiteSpace(zonas) ? [] : [.. zonas.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(z => int.TryParse(z, out var i) ? i : 0).Where(i => i > 0)];

    /// <summary>
    /// Verifica o token enviado pela app (cabeçalho ou cookie) e regista o último sinal. Devolve o aparelho, ou o motivo
    /// da recusa (aparelho desconhecido, bloqueado ou removido).
    /// </summary>
    public async Task<Verificacao> VerificarAsync(string token, string? endereco, int? utilizadorId, CancellationToken ct = default)
    {
        var hash = ServicoAgentes.Hash(token);
        var agora = Agora;
        if (!verificacoes.TryGetValue(hash, out var guardada) || guardada.Expira < agora)
        {
            var a = await db.Aparelhos.AsNoTracking().Where(x => x.TokenHash == hash)
                .Select(x => new { x.Id, x.TerminalId, x.Nome, x.Estado, x.MotivoBloqueio, x.Zonas, x.VistoEmUtc, x.VistoUtilizadorId, x.VistoEndereco, PostoActivo = x.Terminal!.Activo })
                .FirstOrDefaultAsync(ct);
            var resultado = a switch
            {
                null => new Verificacao(null, "Este aparelho não está registado neste servidor. Emparelhe-o de novo em «Ligação ao servidor».", null, null, null),
                { Estado: EstadoAparelho.Bloqueado } => new Verificacao(null,
                    $"Este aparelho ({a.Nome}) foi bloqueado{(string.IsNullOrWhiteSpace(a.MotivoBloqueio) ? "" : $": {a.MotivoBloqueio}")}. Fale com o gerente.", null, null, null),
                { Estado: EstadoAparelho.Removido } => new Verificacao(null,
                    $"Este aparelho ({a.Nome}) foi retirado da lista de tablets. Emparelhe-o de novo em «Ligação ao servidor».", null, null, null),
                { PostoActivo: false } => new Verificacao(null, "O posto deste aparelho foi desactivado. Fale com o gerente.", null, null, null),
                _ => new Verificacao(new AparelhoLigado(a.Id, a.TerminalId, a.Nome, LerZonas(a.Zonas)), null, a.VistoEmUtc, a.VistoUtilizadorId, a.VistoEndereco),
            };
            guardada = (resultado, agora + Cache);
            verificacoes[hash] = guardada;
        }
        var v = guardada.Resultado;
        if (v.Aparelho is not { } ligado)
            return v;
        endereco = endereco is { Length: > 64 } ? endereco[..64] : endereco;
        var utilizador = utilizadorId ?? v.VistoUtilizadorId;
        if (v.VistoEmUtc is DateTime visto && agora - visto < IntervaloVisto && utilizador == v.VistoUtilizadorId && endereco == v.VistoEndereco)
            return v;
        await db.Aparelhos.Where(x => x.Id == ligado.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.VistoEmUtc, agora).SetProperty(x => x.VistoEndereco, endereco).SetProperty(x => x.VistoUtilizadorId, utilizador), ct);
        verificacoes[hash] = (v with { VistoEmUtc = agora, VistoUtilizadorId = utilizador, VistoEndereco = endereco }, guardada.Expira);
        return v;
    }

    /// <summary>
    /// Regista o aparelho que acabou de emparelhar com o posto: devolve o token (só desta vez). Com o token anterior do mesmo
    /// aparelho, reaproveita o registo (um aparelho bloqueado continua bloqueado). Respeita o máximo de tablets do posto.
    /// </summary>
    public async Task<(int Id, string Token)> RegistarAsync(int terminalId, Emparelhar dados, string? endereco, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dados.Modelo) && string.IsNullOrWhiteSpace(dados.Nome))
            throw new RegraNegocioException("A app de venda deste aparelho é antiga: instale a versão nova (Configurações → Postos → Instalar a app de venda) e emparelhe de novo.");
        var t = await db.Terminais.FirstAsync(x => x.Id == terminalId, ct);
        Aparelho? anterior = null;
        if (!string.IsNullOrWhiteSpace(dados.TokenAnterior))
        {
            var hashAnterior = ServicoAgentes.Hash(dados.TokenAnterior);
            anterior = await db.Aparelhos.FirstOrDefaultAsync(x => x.TokenHash == hashAnterior, ct);
            if (anterior is { Estado: EstadoAparelho.Bloqueado })
                throw new RegraNegocioException($"Este aparelho ({anterior.Nome}) está bloqueado. Fale com o gerente.");
        }
        var reaproveitar = anterior is { Estado: EstadoAparelho.Activo } && anterior.TerminalId == terminalId;
        var idAnterior = anterior?.Id ?? 0;
        if (!reaproveitar && t.TabletsMaximo > 0
            && await db.Aparelhos.CountAsync(x => x.TerminalId == terminalId && x.Estado == EstadoAparelho.Activo && x.Id != idAnterior, ct) >= t.TabletsMaximo)
            throw new RegraNegocioException($"O posto {t.Nome} já tem o máximo de {t.TabletsMaximo} tablets. Bloqueie ou retire um aparelho em Configurações → Postos.");

        var token = NovoToken();
        var agora = Agora;
        var nome = Limitar(string.IsNullOrWhiteSpace(dados.Nome) ? dados.Modelo! : dados.Nome, 60);
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        if (anterior is { Estado: EstadoAparelho.Activo } && !reaproveitar)
            anterior.Estado = EstadoAparelho.Removido; // mudou de posto: o registo antigo sai da lista
        var a = reaproveitar ? anterior! : new Aparelho { TerminalId = terminalId, EmparelhadoEmUtc = agora };
        if (!reaproveitar)
            db.Aparelhos.Add(a);
        a.Nome = reaproveitar ? a.Nome : nome;
        a.Modelo = Limitar(dados.Modelo, 100);
        a.VersaoApp = Limitar(dados.Versao, 30);
        a.TokenHash = ServicoAgentes.Hash(token);
        a.EmparelhadoEmUtc = agora;
        a.VistoEmUtc = agora;
        a.VistoEndereco = Limitar(endereco, 64);
        await db.SaveChangesAsync(ct);
        auditoria.Registar("aparelho.emparelhar", "Aparelho", a.Id, new { a.Nome, a.Modelo, a.VersaoApp, Posto = t.Nome, Endereco = a.VistoEndereco, Reemparelhado = reaproveitar });
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        LimparCache();
        return (a.Id, token);
    }

    public async Task<IReadOnlyList<AparelhoDto>> ListarAsync(CancellationToken ct = default)
    {
        var lista = await db.Aparelhos.AsNoTracking().Where(a => a.Estado != EstadoAparelho.Removido)
            .OrderBy(a => a.Terminal!.Nome).ThenBy(a => a.Nome)
            .Select(a => new
            {
                a.Id, a.TerminalId, Posto = a.Terminal!.Nome, a.Nome, a.Modelo, a.VersaoApp, a.Estado, a.EmparelhadoEmUtc, a.VistoEmUtc, a.VistoEndereco,
                a.VistoUtilizadorId, a.BloqueadoEmUtc, a.BloqueadoPorId, a.MotivoBloqueio, a.Zonas,
                a.AppActualizavel, a.ActualizarPedidoEmUtc, a.ActualizarErro,
            })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(lista.SelectMany(a => new[] { a.VistoUtilizadorId ?? 0, a.BloqueadoPorId ?? 0 }).Where(i => i > 0).Distinct(), ct);
        var agora = Agora;
        return [.. lista.Select(a => new AparelhoDto(a.Id, a.TerminalId, a.Posto, a.Nome, a.Modelo, a.VersaoApp, a.Estado, a.EmparelhadoEmUtc,
            a.Estado == EstadoAparelho.Activo && a.VistoEmUtc is DateTime v && agora - v <= ServicoPostos.Online, a.VistoEmUtc, a.VistoEndereco,
            a.VistoUtilizadorId is int u ? nomes.GetValueOrDefault(u) : null, a.BloqueadoEmUtc,
            a.BloqueadoPorId is int b ? nomes.GetValueOrDefault(b) : null, a.MotivoBloqueio, LerZonas(a.Zonas),
            a.AppActualizavel, a.ActualizarPedidoEmUtc, a.ActualizarErro))];
    }

    /// <summary>Muda o nome e as zonas de mesas do aparelho (nenhuma = as do posto).</summary>
    public async Task GuardarAsync(int id, GuardarAparelho dados, CancellationToken ct = default)
    {
        var a = await ObterAsync(id, ct);
        var nome = (dados.Nome ?? "").Trim();
        if (nome.Length is < 2 or > 60)
            throw new RegraNegocioException("O nome do aparelho tem de ter entre 2 e 60 caracteres.");
        var zonas = (dados.Zonas ?? []).Distinct().Order().ToList();
        if (zonas.Count > 0 && await db.Zonas.CountAsync(z => zonas.Contains(z.Id), ct) != zonas.Count)
            throw new RegraNegocioException("Zona inexistente.");
        var texto = zonas.Count == 0 ? null : string.Join(',', zonas);
        if (a.Nome == nome && a.Zonas == texto)
            return;
        auditoria.Registar("aparelho.alterar", "Aparelho", a.Id, new { Antes = new { a.Nome, Zonas = LerZonas(a.Zonas) }, Depois = new { Nome = nome, Zonas = zonas } });
        a.Nome = nome;
        a.Zonas = texto;
        await db.SaveChangesAsync(ct);
        LimparCache();
    }

    public async Task BloquearAsync(int id, string? motivo, CancellationToken ct = default)
    {
        var a = await ObterAsync(id, ct);
        if (a.Estado == EstadoAparelho.Bloqueado)
            return;
        Bloquear(a, motivo);
        auditoria.Registar("aparelho.bloquear", "Aparelho", a.Id, new { a.Nome, a.TerminalId, a.MotivoBloqueio });
        await db.SaveChangesAsync(ct);
        LimparCache();
    }

    public async Task DesbloquearAsync(int id, CancellationToken ct = default)
    {
        var a = await ObterAsync(id, ct);
        if (a.Estado != EstadoAparelho.Bloqueado)
            return;
        var t = await db.Terminais.AsNoTracking().FirstAsync(x => x.Id == a.TerminalId, ct);
        if (t.TabletsMaximo > 0 && await db.Aparelhos.CountAsync(x => x.TerminalId == a.TerminalId && x.Estado == EstadoAparelho.Activo, ct) >= t.TabletsMaximo)
            throw new RegraNegocioException($"O posto {t.Nome} já tem o máximo de {t.TabletsMaximo} tablets activos. Bloqueie ou retire outro primeiro.");
        auditoria.Registar("aparelho.desbloquear", "Aparelho", a.Id, new { a.Nome, a.TerminalId, MotivoAnterior = a.MotivoBloqueio });
        a.Estado = EstadoAparelho.Activo;
        a.BloqueadoEmUtc = null;
        a.BloqueadoPorId = null;
        a.MotivoBloqueio = null;
        await db.SaveChangesAsync(ct);
        LimparCache();
    }

    /// <summary>Retira o aparelho da lista: deixa de entrar (para voltar, emparelha-se de novo). O registo fica para a auditoria.</summary>
    public async Task RemoverAsync(int id, CancellationToken ct = default)
    {
        var a = await ObterAsync(id, ct);
        auditoria.Registar("aparelho.remover", "Aparelho", a.Id, new { a.Nome, a.TerminalId, EstadoAnterior = a.Estado });
        a.Estado = EstadoAparelho.Removido;
        await db.SaveChangesAsync(ct);
        LimparCache();
    }

    /// <summary>Bloqueia de uma vez todos os aparelhos activos do posto (ex.: suspeita de uso indevido).</summary>
    public async Task<int> BloquearTodosAsync(int terminalId, string? motivo, CancellationToken ct = default)
    {
        var t = await db.Terminais.AsNoTracking().FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        var activos = await db.Aparelhos.Where(a => a.TerminalId == terminalId && a.Estado == EstadoAparelho.Activo).ToListAsync(ct);
        foreach (var a in activos)
            Bloquear(a, motivo);
        if (activos.Count == 0)
            return 0;
        auditoria.Registar("aparelho.bloquear-todos", "Terminal", t.Id, new { Posto = t.Nome, Aparelhos = activos.Select(a => a.Nome).ToList(), Motivo = motivo });
        await db.SaveChangesAsync(ct);
        LimparCache();
        return activos.Count;
    }

    /// <summary>Máximo de tablets activos no posto (0 = sem limite). Não bloqueia os que já estão acima: só impede novos.</summary>
    public async Task DefinirMaximoAsync(int terminalId, int maximo, CancellationToken ct = default)
    {
        if (maximo is < 0 or > 500)
            throw new RegraNegocioException("O máximo de tablets tem de estar entre 0 (sem limite) e 500.");
        var t = await db.Terminais.FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        if (t.TabletsMaximo == maximo)
            return;
        auditoria.Registar("posto.tablets-maximo", "Terminal", t.Id, new { t.Nome, Antes = t.TabletsMaximo, Depois = maximo });
        t.TabletsMaximo = maximo;
        await db.SaveChangesAsync(ct);
    }

    private void Bloquear(Aparelho a, string? motivo)
    {
        a.Estado = EstadoAparelho.Bloqueado;
        a.BloqueadoEmUtc = Agora;
        a.BloqueadoPorId = actual.Id;
        a.MotivoBloqueio = Limitar(motivo?.Trim(), 200) is { Length: > 0 } m ? m : null;
    }

    private async Task<Aparelho> ObterAsync(int id, CancellationToken ct) =>
        await db.Aparelhos.FirstOrDefaultAsync(a => a.Id == id && a.Estado != EstadoAparelho.Removido, ct)
            ?? throw new NaoEncontradoException("Aparelho não encontrado.");

    private static string? Limitar(string? texto, int maximo) =>
        texto is null ? null : (texto = texto.Trim()).Length > maximo ? texto[..maximo] : texto;
}
