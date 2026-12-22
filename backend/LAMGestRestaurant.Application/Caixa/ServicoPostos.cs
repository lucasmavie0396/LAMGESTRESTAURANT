using System.Security.Cryptography;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary>Estado de um posto: online (sinal do navegador), caixa aberto, agente de impressão e impressoras, ligação dos tablets.</summary>
public sealed record PostoEstadoDto(
    int Id, int? Numero, string Nome, string? Descricao, bool Activo,
    bool Online, DateTime? VistoEmUtc, string? VistoPor, string? VistoEndereco,
    IReadOnlyList<string> CaixasAbertos,
    bool AgenteRegistado, bool AgenteLigado, DateTime? AgenteVistoEmUtc, string? AgenteVersao, IReadOnlyList<string> ImpressorasWindows,
    IReadOnlyList<string> ImpressorasConfiguradas,
    bool LigacaoTablets, DateTime? TabletsCodigoGeradoEmUtc,
    VisorPostoDto? Visor = null,
    EcraPostoDto? Ecra = null,
    BalancaPostoDto? Balanca = null,
    /// <summary>Posto do próprio servidor (abre por localhost), criado pelo instalador.</summary>
    bool DoServidor = false,
    /// <summary>Máximo de tablets activos (0 = sem limite) e quantos estão activos.</summary>
    int TabletsMaximo = 0,
    int TabletsActivos = 0);

/// <summary>Ecrã do posto: modo táctil e tamanho do sistema em % (o navegador do posto recebe-o no sinal de presença).</summary>
public sealed record EcraPostoDto(bool Tactil, int Escala)
{
    public static readonly int[] Escalas = [75, 80, 90, 100, 110, 125];
}

/// <summary>Código de emparelhamento dos tablets: só é mostrado quando é gerado.</summary>
public sealed record CodigoTablets(int TerminalId, string Codigo, DateTime GeradoEmUtc);

public sealed record DefinirTablets(bool Activo);

/// <summary>Posto a que a app de venda ficou ligada; <see cref="Token"/> é o token do aparelho (só desta vez).</summary>
public sealed record PostoEmparelhado(int TerminalId, int? Numero, string Nome, string? Endereco = null, int? AparelhoId = null, string? Token = null);

/// <summary>
/// Postos (computadores) registados: o navegador de cada posto envia um sinal a cada minuto (online = sinal há menos de
/// <see cref="Online"/>); o caixa aberto e o agente de impressão completam o estado.
/// Um posto pode ser escolhido para a ligação dos tablets (app Android, mais tarde): fica com um código de emparelhamento
/// (guardado só em hash) que os tablets usarão, juntamente com o endereço do servidor na rede.
/// </summary>
public class ServicoPostos(IAppDbContext db, IUtilizadorActual actual, IAuditoria auditoria, IConsultaUtilizadores utilizadores, TimeProvider relogio,
    ServicoAparelhos aparelhos, ConfiguracoesSistema config)
{
    public static readonly TimeSpan Online = TimeSpan.FromMinutes(2);
    /// <summary>Sinais mais próximos do que isto (do mesmo utilizador e endereço) não se gravam.</summary>
    private static readonly TimeSpan IntervaloMinimo = TimeSpan.FromSeconds(20);
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    /// <summary>Sinal do navegador do posto (o sistema está aberto neste posto).</summary>
    /// <returns>O ecrã configurado para o posto (modo táctil e tamanho), que o navegador aplica.</returns>
    public async Task<EcraPostoDto> PresencaAsync(int terminalId, string? endereco, CancellationToken ct = default)
    {
        var t = await db.Terminais.FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        if (!t.Activo)
            throw new RegraNegocioException($"O posto {t.Nome} está desactivado.");
        var ecra = new EcraPostoDto(t.EcraTactil, t.EcraEscala);
        var agora = Agora;
        endereco = endereco is { Length: > 64 } ? endereco[..64] : endereco;
        if (t.VistoEmUtc is DateTime visto && agora - visto < IntervaloMinimo && t.VistoUtilizadorId == actual.Id && t.VistoEndereco == endereco)
            return ecra;
        t.VistoEmUtc = agora;
        t.VistoUtilizadorId = actual.Id;
        t.VistoEndereco = endereco;
        await db.SaveChangesAsync(ct);
        return ecra;
    }

    /// <summary>Ecrã do posto: modo táctil e tamanho do sistema (ex.: monitores tácteis de 15" a 1024x768).</summary>
    public async Task ConfigurarEcraAsync(int terminalId, EcraPostoDto dados, CancellationToken ct = default)
    {
        var t = await db.Terminais.FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        if (!EcraPostoDto.Escalas.Contains(dados.Escala))
            throw new RegraNegocioException("Tamanho inválido: escolha 75%, 80%, 90%, 100%, 110% ou 125%.");
        if (t.EcraTactil == dados.Tactil && t.EcraEscala == dados.Escala)
            return;
        auditoria.Registar("posto.ecra", "Terminal", t.Id, new { t.Nome, t.Numero, Antes = new { Tactil = t.EcraTactil, Escala = t.EcraEscala }, Depois = dados });
        t.EcraTactil = dados.Tactil;
        t.EcraEscala = dados.Escala;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PostoEstadoDto>> ListarAsync(CancellationToken ct = default)
    {
        var postos = await db.Terminais.AsNoTracking()
            .OrderBy(t => t.Numero == null).ThenBy(t => t.Numero).ThenBy(t => t.Nome)
            .Select(t => new
            {
                t.Id, t.Numero, t.Nome, t.Descricao, t.Activo, t.VistoEmUtc, t.VistoUtilizadorId, t.VistoEndereco,
                AgenteRegistado = t.AgenteTokenHash != null, t.AgenteVistoEmUtc, t.AgenteVersao, t.AgenteImpressoras,
                t.LigacaoTablets, t.TabletsCodigoGeradoEmUtc, t.TabletsMaximo,
                TabletsActivos = db.Aparelhos.Count(a => a.TerminalId == t.Id && a.Estado == EstadoAparelho.Activo),
                t.EcraTactil, t.EcraEscala,
                t.BalancaModo, t.BalancaPorta, t.BalancaVelocidade, t.BalancaFormato,
                t.VisorTipo, t.VisorPorta, t.VisorProtocolo, t.VisorVelocidade, t.VisorColunas, t.VisorEcra, t.VisorChave, t.AgentePortas, t.AgenteEcras,
                Caixas = db.SessoesCaixa.Where(s => s.TerminalId == t.Id && s.Estado == EstadoSessaoCaixa.Aberta).Select(s => s.UtilizadorAberturaId).ToList(),
                Impressoras = db.Impressoras.Where(i => i.Activo && i.PostoId == t.Id).OrderBy(i => i.Nome).Select(i => i.Nome).ToList(),
            })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(postos.SelectMany(p => p.Caixas.Append(p.VistoUtilizadorId ?? 0)).Where(i => i > 0).Distinct(), ct);
        var doServidor = await ServicoPostoServidor.TerminalAsync(db, ct);
        var agora = Agora;
        return [.. postos.Select(p => new PostoEstadoDto(
            p.Id, p.Numero, p.Nome, p.Descricao, p.Activo,
            p.Activo && p.VistoEmUtc is DateTime v && agora - v <= Online, p.VistoEmUtc,
            p.VistoUtilizadorId is int u ? nomes.GetValueOrDefault(u) : null, p.VistoEndereco,
            [.. p.Caixas.Select(c => nomes.GetValueOrDefault(c) ?? "?")],
            p.AgenteRegistado, p.AgenteRegistado && p.AgenteVistoEmUtc is DateTime a && agora - a <= ServicoAgentes.Ligado, p.AgenteVistoEmUtc, p.AgenteVersao,
            p.AgenteRegistado ? ServicoAgentes.Impressoras(p.AgenteImpressoras) : [],
            p.Impressoras, p.LigacaoTablets, p.TabletsCodigoGeradoEmUtc,
            new VisorPostoDto(p.VisorTipo, p.VisorPorta, p.VisorProtocolo, p.VisorVelocidade, p.VisorColunas, p.VisorEcra, ServicoVisor.Endereco(p.Id, p.VisorChave),
                p.AgenteRegistado ? ServicoVisor.Lista<PortaSerie>(p.AgentePortas) : [], p.AgenteRegistado ? ServicoVisor.Lista<EcraPosto>(p.AgenteEcras) : []),
            new EcraPostoDto(p.EcraTactil, p.EcraEscala),
            new BalancaPostoDto(p.BalancaModo, p.BalancaPorta, p.BalancaVelocidade, p.BalancaFormato),
            p.Id == doServidor, p.TabletsMaximo, p.TabletsActivos))];
    }

    /// <summary>
    /// Liga (ou desliga) os tablets a este posto. Vários postos podem ligar tablets ao mesmo tempo, cada um com o seu código
    /// (gerado aqui e devolvido só desta vez): o tablet fica no posto cujo código leu.
    /// </summary>
    public async Task<CodigoTablets?> DefinirTabletsAsync(int terminalId, bool activo, CancellationToken ct = default)
    {
        var t = await db.Terminais.FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        if (!activo)
        {
            if (!t.LigacaoTablets) return null;
            t.LigacaoTablets = false;
            t.TabletsCodigoHash = null;
            t.TabletsCodigoGeradoEmUtc = null;
            auditoria.Registar("posto.tablets-retirar", "Terminal", t.Id, new { t.Nome, t.Numero });
            await db.SaveChangesAsync(ct);
            return null;
        }
        if (!t.Activo)
            throw new RegraNegocioException($"O posto {t.Nome} está desactivado.");

        t.LigacaoTablets = true;
        var codigo = await NovoCodigoUnicoAsync(t, ct);
        auditoria.Registar("posto.tablets-escolher", "Terminal", t.Id, new { t.Nome, t.Numero });
        await db.SaveChangesAsync(ct);
        return codigo;
    }

    /// <summary>Gera um código de emparelhamento novo para o posto dos tablets (o anterior deixa de valer).</summary>
    public async Task<CodigoTablets> NovoCodigoTabletsAsync(int terminalId, CancellationToken ct = default)
    {
        var t = await db.Terminais.FirstOrDefaultAsync(x => x.Id == terminalId, ct) ?? throw new NaoEncontradoException("Posto não encontrado.");
        if (!t.LigacaoTablets)
            throw new RegraNegocioException("Este posto não é o da ligação dos tablets.");
        var codigo = await NovoCodigoUnicoAsync(t, ct);
        auditoria.Registar("posto.tablets-codigo", "Terminal", t.Id, new { t.Nome, t.Numero });
        await db.SaveChangesAsync(ct);
        return codigo;
    }

    /// <summary>Verifica um código de emparelhamento.</summary>
    public async Task<bool> CodigoValidoAsync(string? codigo, CancellationToken ct = default) =>
        await PostoDoCodigoAsync(codigo, ct) is not null;

    /// <summary>Emparelhamento da app de venda: o código indica o posto a que o dispositivo fica ligado (caixa e impressoras desse posto).</summary>
    public async Task<PostoEmparelhado> EmparelharAsync(Emparelhar dados, System.Net.IPAddress? tablet, IReadOnlyList<Subrede> subredes, CancellationToken ct = default)
    {
        var posto = await PostoDoCodigoAsync(dados.Codigo, ct)
            ?? throw new RegraNegocioException("Código de emparelhamento inválido. Gere um código novo em Configurações → Postos.");
        var rede = await config.TextoAsync(Domain.Sistema.ChavesConfiguracao.RedeTablets);
        var porRouter = await config.TextoAsync(Domain.Sistema.ChavesConfiguracao.RedeTabletsPorRouter) == "true";
        if (RedeLocal.ErroEmparelhamento(tablet, subredes, rede, porRouter) is { } erro)
            throw new RegraNegocioException(erro);
        var (id, token) = await aparelhos.RegistarAsync(posto.TerminalId, dados, tablet?.ToString(), ct);
        return posto with { AparelhoId = id, Token = token };
    }

    private async Task<PostoEmparelhado?> PostoDoCodigoAsync(string? codigo, CancellationToken ct)
    {
        var normalizado = (codigo ?? "").Replace("-", "").Trim().ToUpperInvariant();
        if (normalizado.Length != 8)
            return null;
        var hash = ServicoAgentes.Hash(normalizado);
        return await db.Terminais.AsNoTracking().Where(t => t.Activo && t.LigacaoTablets && t.TabletsCodigoHash == hash)
            .Select(t => new PostoEmparelhado(t.Id, t.Numero, t.Nome, t.VistoEndereco, null, null)).FirstOrDefaultAsync(ct);
    }

    /// <summary>Código novo que não coincide com o de outro posto (vários postos ligam tablets ao mesmo tempo).</summary>
    private async Task<CodigoTablets> NovoCodigoUnicoAsync(Domain.Caixa.Terminal t, CancellationToken ct)
    {
        while (true)
        {
            var codigo = NovoCodigo(t);
            if (!await db.Terminais.AnyAsync(x => x.Id != t.Id && x.TabletsCodigoHash == t.TabletsCodigoHash, ct))
                return codigo;
        }
    }

    private CodigoTablets NovoCodigo(Domain.Caixa.Terminal t)
    {
        var codigo = string.Concat(Enumerable.Range(0, 8).Select(_ => Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)]));
        t.TabletsCodigoHash = ServicoAgentes.Hash(codigo);
        t.TabletsCodigoGeradoEmUtc = Agora;
        return new CodigoTablets(t.Id, $"{codigo[..4]}-{codigo[4..]}", t.TabletsCodigoGeradoEmUtc.Value);
    }
}
