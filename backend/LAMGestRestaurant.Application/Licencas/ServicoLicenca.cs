using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Licenciamento;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Licencas;

/// <summary>
/// Valida: tudo normal. AExpirar: faltam 15 dias ou menos (aviso). Tolerancia: expirou há 7 dias ou menos (aviso, ainda trabalha).
/// Expirada, Inexistente, Invalida: vendas e gravações bloqueadas (a consulta e os relatórios continuam).
/// Suspensa: a LAM Company suspendeu o cliente (publicado pela internet); bloqueia como a expirada até à reactivação.
/// </summary>
public enum EstadoLicenca { Valida, AExpirar, Tolerancia, Expirada, Inexistente, Invalida, Suspensa }

public record LicencaDto(Guid LicencaId, string NomeComercial, string Nuit, DateOnly EmitidaEm, DateOnly ValidaAte, DateTime ActivadaEmUtc, string? ActivadaPor,
    DateTime? RetiradaEmUtc = null, string? RetiradaPor = null, string? MotivoRetirada = null);

/// <summary>Estado actual. Público (também no ecrã de entrada): não inclui o texto da licença.</summary>
/// <summary><see cref="PedidoDesbloqueio"/>: só com o bloqueio «relógio atrasado»; o pedido a dar à LAM Company para o código de desbloqueio.</summary>
/// <summary><see cref="VerificacaoRemota"/>: a licença tem o domínio onde a LAM Company publica o estado do cliente (suspensão pela internet);
/// <see cref="VerificadaEmUtc"/>: a última consulta bem-sucedida.</summary>
public record EstadoLicencaDto(EstadoLicenca Estado, bool Bloqueada, string Mensagem, string? NomeComercial, string? Nuit, DateOnly? ValidaAte, int? DiasRestantes,
    string? PedidoDesbloqueio = null, bool VerificacaoRemota = false, DateTime? VerificadaEmUtc = null,
    /// <summary>Módulos opcionais que a licença não inclui (códigos de <see cref="ModulosLicenca"/>): menus escondidos e permissões desligadas.</summary>
    IReadOnlyList<string>? ModulosExcluidos = null);

/// <summary>Resultado de «Verificar agora»: <see cref="Consultado"/> = houve resposta da internet.</summary>
public record VerificacaoRemotaDto(bool Consultado, string Mensagem, EstadoLicencaDto Estado);

/// <summary>
/// Registos TXT de um nome no DNS, pela internet (DNS sobre HTTPS, sem depender do DNS do router). Null = sem resposta (sem internet);
/// lista vazia = o nome não tem registos.
/// </summary>
public interface IConsultaDns
{
    Task<IReadOnlyList<string>?> TxtAsync(string nome, CancellationToken ct);
}

public record DesbloquearRelogio(string Codigo);

/// <summary>Desbloqueio do relógio no próprio servidor, com o código de instalação em vez do código da LAM Company.</summary>
public sealed record DesbloquearRelogioInstalacao(
    [Required(ErrorMessage = "Escreva o código de instalação."), StringLength(100)] string Codigo,
    [Required(ErrorMessage = "Escreva o motivo."), StringLength(200, MinimumLength = 3, ErrorMessage = "Escreva o motivo (3 a 200 letras).")] string Motivo);

public record ActivarLicenca(string Texto);

/// <summary>Licença a pôr no lugar da actual: o texto de uma nova, ou o id de uma que está no histórico.</summary>
public record LicencaParaTroca(string? Texto, Guid? LicencaId);

/// <summary>O que a licença diz, para comparar com a actual antes de trocar. <see cref="ValidaAte"/> já conta com um fim publicado pela internet.</summary>
public record LicencaLidaDto(string NomeComercial, string Nuit, DateOnly EmitidaEm, DateOnly ValidaAte, IReadOnlyList<string>? ModulosExcluidos);

public sealed record RetirarLicenca(
    [Required(ErrorMessage = "Escreva o código de instalação."), StringLength(100)] string Codigo,
    [Required(ErrorMessage = "Escreva o motivo."), StringLength(200, MinimumLength = 3, ErrorMessage = "Escreva o motivo (3 a 200 letras).")] string Motivo);

public sealed record TrocarLicenca(
    [Required(ErrorMessage = "Escreva o código de instalação."), StringLength(100)] string Codigo,
    [Required(ErrorMessage = "Escreva o motivo."), StringLength(200, MinimumLength = 3, ErrorMessage = "Escreva o motivo (3 a 200 letras).")] string Motivo,
    string? Texto, Guid? LicencaId);

/// <summary>Chave pública que verifica as licenças (a do fabricante; nos testes, uma chave de teste).</summary>
public sealed class ChaveLicencas(ECDsa chave)
{
    public ECDsa Chave { get; } = chave;
}

/// <summary>Último estado calculado (em memória), para o bloqueio não ir à base de dados em cada pedido.</summary>
public sealed class CacheEstadoLicenca
{
    public static readonly TimeSpan Validade = TimeSpan.FromMinutes(5);
    private volatile Tuple<EstadoLicencaDto, DateTime>? actual;

    public EstadoLicencaDto? Obter(DateTime agoraUtc) =>
        actual is { } a && agoraUtc - a.Item2 < Validade && agoraUtc >= a.Item2 ? a.Item1 : null;

    public void Guardar(EstadoLicencaDto estado, DateTime agoraUtc) => actual = Tuple.Create(estado, agoraUtc);

    public void Invalidar() => actual = null;
}

/// <summary>
/// Licença do sistema. A licença é assinada pelo gerador do fabricante (chave privada) e verificada aqui com a chave pública;
/// fica ligada ao NUIT do estabelecimento (Configurações). Verificada no arranque e, depois, de 5 em 5 minutos.
/// </summary>
public class ServicoLicenca(IAppDbContext db, ChaveLicencas chave, CacheEstadoLicenca cache, IAuditoria auditoria, IUtilizadorActual actual,
    IConsultaUtilizadores utilizadores, ConfiguracoesSistema config, TimeProvider relogio, IConsultaDns dns,
    IVerificacaoCodigoInstalacao codigoInstalacao)
{
    public const string AccaoCodigoErrado = "licenca.codigo-errado";
    public const string AccaoCodigoCerto = "licenca.codigo-certo";

    /// <summary>Uma verificação pela internet de cada vez (a automática e a do botão «Verificar agora»).</summary>
    private static readonly SemaphoreSlim UmaVerificacao = new(1, 1);

    public const int DiasAviso = 15;
    /// <summary>Licenças curtas (mensais, até <see cref="DuracaoCurta"/> dias): o aviso começa só a estes dias do fim.</summary>
    public const int DiasAvisoCurta = 5;
    public const int DuracaoCurta = 45;

    /// <summary>Dias antes do fim em que aparece o aviso de renovação (mais cedo nas licenças longas).</summary>
    public static int DiasDeAviso(DateOnly emitidaEm, DateOnly validaAte) =>
        validaAte.DayNumber - emitidaEm.DayNumber <= DuracaoCurta ? DiasAvisoCurta : DiasAviso;
    public const int DiasTolerancia = 7;

    /// <summary>Tolerância desta licença (as quinzenais trazem a sua, mais curta).</summary>
    private static int ToleranciaDe(DadosLicenca dados) => Math.Clamp(dados.Tolerancia ?? DiasTolerancia, 0, DiasTolerancia);

    /// <summary>Folga para acertos de relógio (fusos, sincronização) antes de considerar o relógio atrasado.</summary>
    private static readonly TimeSpan FolgaRelogio = TimeSpan.FromHours(36);

    /// <summary>Estado em cache (até 5 minutos) ou calculado agora.</summary>
    public async Task<EstadoLicencaDto> EstadoAsync(CancellationToken ct = default)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        if (cache.Obter(agora) is { } e)
            return e;
        var estado = await CalcularAsync(agora, ct);
        cache.Guardar(estado, agora);
        return estado;
    }

    private async Task<EstadoLicencaDto> CalcularAsync(DateTime agora, CancellationToken ct)
    {
        var licenca = await UltimaAsync(ct);
        if (licenca is null)
            return new(EstadoLicenca.Inexistente, true, "Sistema sem licença. Peça a licença à LAM company e active-a em Configurações → Licença.", null, null, null, null);
        if (licenca.RetiradaEmUtc is { } retirada)
        {
            var em = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(retirada, await config.FusoAsync()));
            // Os módulos que a licença não incluía continuam desligados: retirá-la não os dá.
            return new(EstadoLicenca.Inexistente, true,
                $"A licença foi retirada em {em:dd/MM/yyyy}. As vendas e gravações estão bloqueadas até activar outra em Configurações → Licença.",
                null, null, null, null, ModulosExcluidos: FormatoLicenca.Ler(licenca.Texto, chave.Chave, out _)?.ModulosExcluidos);
        }

        EstadoLicencaDto Invalida(string motivo) =>
            new(EstadoLicenca.Invalida, true, motivo, licenca.NomeComercial, licenca.Nuit, licenca.ValidaAte, null);

        // O texto guardado volta a ser verificado: alterar a validade na base de dados não serve de nada.
        var dados = FormatoLicenca.Ler(licenca.Texto, chave.Chave, out _);
        if (dados is null || dados.Id != licenca.LicencaId || dados.ValidaAte != licenca.ValidaAte || dados.Nuit != licenca.Nuit)
            return Invalida("A licença guardada não é válida para este sistema. Active de novo a licença.");
        var nuit = (await config.TextoAsync(ChavesConfiguracao.Nuit)).Trim();
        if (nuit != dados.Nuit)
            return Invalida($"O NUIT do estabelecimento ({(nuit.Length == 0 ? "vazio" : nuit)}) não é o da licença ({dados.Nuit}).");
        if (RelogioAtrasado(licenca, agora))
        {
            var pedido = FormatoLicenca.PedidoDesbloqueio(licenca.Nuit, licenca.UltimaVerificacaoUtc);
            return Invalida("O relógio deste servidor está atrasado em relação à última utilização. Acerte a data e a hora do Windows. " +
                    $"Se a data já está certa (o relógio esteve adiantado por engano), peça à LAM Company ({Comum.Provedor.Contactos}) o código de desbloqueio " +
                    $"do pedido {pedido} e introduza-o em Configurações → Licença.")
                with { PedidoDesbloqueio = pedido };
        }
        if (agora - licenca.UltimaVerificacaoUtc > TimeSpan.FromHours(1))
        {
            licenca.UltimaVerificacaoUtc = agora;
            await db.SaveChangesAsync(ct);
        }

        // Suspensão publicada pela LAM Company (recebida pela internet e guardada): vale até chegar uma publicação mais recente.
        var verificadaEm = DateTime.TryParse(await config.TextoAsync(ChavesConfiguracao.LicencaVerificadaEm), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var v) ? v : (DateTime?)null;
        var remota = !string.IsNullOrWhiteSpace(dados.Verificacao);
        var estadoRemoto = await EstadoRemotoAsync(dados.Nuit);
        // Mudança de plano a meio do período: a LAM Company pode ter publicado um fim mais cedo para esta licença.
        var validaAte = estadoRemoto?.FimDe(dados) ?? dados.ValidaAte;
        if (estadoRemoto is { Suspenso: true } suspensao)
        {
            var desde = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(suspensao.PublicadoEmUtc, await config.FusoAsync()));
            return new(EstadoLicenca.Suspensa, true,
                $"Licença suspensa pela LAM Company desde {desde:dd/MM/yyyy}. As vendas e gravações estão bloqueadas (a consulta e os relatórios continuam). " +
                $"Contacte a LAM Company: {Comum.Provedor.Contactos}. Depois de regularizada, carregue em «Verificar agora» em Configurações → Licença.",
                dados.Nome, dados.Nuit, validaAte, null, null, remota, verificadaEm, dados.ModulosExcluidos);
        }

        var hoje = await config.HojeAsync(relogio);
        var dias = validaAte.DayNumber - hoje.DayNumber;
        var aviso = DiasDeAviso(dados.EmitidaEm, validaAte);
        var tolerancia = ToleranciaDe(dados);
        var (estado, mensagem) = dias switch
        {
            >= 0 when dias <= aviso =>(EstadoLicenca.AExpirar, dias == 0 ? $"A licença expira hoje. Renove-a com a LAM Company: {Comum.Provedor.Contactos}." : $"A licença expira dentro de {dias} dias ({validaAte:dd/MM/yyyy}). Renove-a com a LAM Company: {Comum.Provedor.Contactos}."),
            >= 0 => (EstadoLicenca.Valida,$"Licença válida até {validaAte:dd/MM/yyyy}."),
            _ when dias >= -tolerancia => (EstadoLicenca.Tolerancia,
                $"A licença expirou em {validaAte:dd/MM/yyyy}. O sistema bloqueia dentro de {tolerancia + dias + 1} dias: renove-a com a LAM Company ({Comum.Provedor.Contactos})."),
            _ => (EstadoLicenca.Expirada, $"A licença expirou em {validaAte:dd/MM/yyyy}. As vendas e gravações estão bloqueadas até activar uma licença renovada. LAM Company: {Comum.Provedor.Contactos}."),
        };
        return new(estado, estado == EstadoLicenca.Expirada, mensagem, dados.Nome, dados.Nuit, validaAte, dias, null, remota, verificadaEm, dados.ModulosExcluidos);
    }

    /// <summary>A última licença posta no sistema. Se foi retirada, não há nenhuma em vigor (as anteriores não voltam sozinhas).</summary>
    private Task<LicencaSistema?> UltimaAsync(CancellationToken ct = default) =>
        db.Licencas.OrderByDescending(l => l.ActivadaEmUtc).ThenByDescending(l => l.Id).FirstOrDefaultAsync(ct);

    private async Task<LicencaSistema?> EmVigorAsync(CancellationToken ct = default) =>
        await UltimaAsync(ct) is { RetiradaEmUtc: null } l ? l : null;

    /// <summary>Estado do cliente guardado (assinatura verificada de novo), só se for deste NUIT.</summary>
    private async Task<DadosEstadoCliente?> EstadoRemotoAsync(string nuit) =>
        FormatoLicenca.LerEstado(await config.TextoAsync(ChavesConfiguracao.LicencaEstadoRemoto), chave.Chave, out _) is { } e && e.Nuit == nuit ? e : null;

    /// <summary>
    /// Consulta pela internet o estado do cliente publicado pela LAM Company (registo TXT no domínio da licença) e guarda-o. Só aceita
    /// publicações assinadas, deste NUIT e mais recentes do que a guardada: repor uma resposta antiga ou apagar o registo não retira a
    /// suspensão. Sem internet, o estado guardado mantém-se. Corre de hora a hora e com «Verificar agora».
    /// </summary>
    public async Task<VerificacaoRemotaDto> VerificarRemotoAsync(CancellationToken ct = default)
    {
        await UmaVerificacao.WaitAsync(ct);
        try
        {
            var licenca = await EmVigorAsync(ct);
            var dados = licenca is null ? null : FormatoLicenca.Ler(licenca.Texto, chave.Chave, out _);
            if (dados is null)
                return new(false, "Este sistema ainda não tem uma licença válida.", await EstadoAsync(ct));
            if (string.IsNullOrWhiteSpace(dados.Verificacao))
                return new(false, "Esta licença foi emitida sem verificação pela internet. A próxima licença da LAM Company já a terá.", await EstadoAsync(ct));

            var respostas = await dns.TxtAsync(FormatoLicenca.NomeRegistoEstado(dados.Nuit, dados.Verificacao), ct);
            if (respostas is null)
                return new(false, "Sem ligação à internet (ou o serviço de DNS não respondeu). Fica o estado anterior; tente de novo mais tarde.", await EstadoAsync(ct));

            var recebido = respostas.Select(t => (Texto: t, Dados: FormatoLicenca.LerEstado(t, chave.Chave, out _)))
                .Where(r => r.Dados?.Nuit == dados.Nuit).OrderByDescending(r => r.Dados!.Sequencia).FirstOrDefault();
            var anterior = await EstadoRemotoAsync(dados.Nuit);
            var agora = relogio.GetUtcNow().UtcDateTime;
            string mensagem;
            if (recebido.Dados is not { } novo)
                mensagem = anterior is { Suspenso: true } ? "A suspensão continua (a LAM Company ainda não publicou a reactivação)." : "Licença activa: sem suspensão publicada.";
            else if (anterior is not null && novo.Sequencia < anterior.Sequencia)
                mensagem = "A resposta recebida é mais antiga do que o último estado guardado: foi ignorada.";
            else
            {
                if (anterior is null || novo.Sequencia > anterior.Sequencia)
                {
                    await GravarConfiguracaoAsync(ChavesConfiguracao.LicencaEstadoRemoto, FormatoLicenca.Normalizar(recebido.Texto), agora);
                    if (novo.Suspenso != (anterior?.Suspenso ?? false))
                        auditoria.Registar(novo.Suspenso ? "licenca.suspensa" : "licenca.reactivada", "Licenca", licenca!.Id,
                            new { dados.Nuit, novo.Sequencia, Publicado = novo.PublicadoEmUtc.ToString("O") });
                    var (fimAntes, fimDepois) = (anterior?.FimDe(dados) ?? dados.ValidaAte, novo.FimDe(dados));
                    if (fimAntes != fimDepois)
                        auditoria.Registar("licenca.alterar-fim", "Licenca", licenca!.Id,
                            new { dados.Nuit, Antes = fimAntes.ToString("yyyy-MM-dd"), Depois = fimDepois.ToString("yyyy-MM-dd") });
                }
                mensagem = novo.Suspenso ? "A LAM Company suspendeu esta licença." : "Licença activa.";
            }
            await GravarConfiguracaoAsync(ChavesConfiguracao.LicencaVerificadaEm, agora.ToString("O", System.Globalization.CultureInfo.InvariantCulture), agora);
            await db.SaveChangesAsync(ct);
            cache.Invalidar();
            return new(true, mensagem, await EstadoAsync(ct));
        }
        finally
        {
            UmaVerificacao.Release();
        }
    }

    /// <summary>
    /// Activa uma licença (nova ou renovação). O nome comercial e o NUIT do estabelecimento passam a ser os da licença.
    /// Recusa licenças já expiradas, já activadas, ou que encurtariam a validade da licença actual do mesmo estabelecimento, a não ser
    /// que a licença diga que substitui as anteriores (mudança de plano). As emitidas antes de uma substituta deixam de servir.
    /// </summary>
    public async Task<EstadoLicencaDto> ActivarAsync(string texto)
    {
        var dados = FormatoLicenca.Ler(texto, chave.Chave, out var erro) ?? throw new RegraNegocioException(erro!);
        var hoje = await config.HojeAsync(relogio);
        var estadoRemoto = await EstadoRemotoAsync(dados.Nuit);
        var validaAte = estadoRemoto?.FimDe(dados) ?? dados.ValidaAte;
        if (validaAte < hoje)
            throw new RegraNegocioException($"Esta licença já expirou em {validaAte:dd/MM/yyyy}.");
        var ultima = await UltimaAsync();
        var actualLicenca = ultima is { RetiradaEmUtc: null } ? ultima : null;
        var agora = relogio.GetUtcNow().UtcDateTime;
        if (actualLicenca?.LicencaId == dados.Id)
        {
            // A licença em vigor outra vez: repõe o nome e o NUIT do estabelecimento (ex.: alterados por engano).
            await GravarConfiguracaoAsync(ChavesConfiguracao.NomeEstabelecimento, dados.Nome, agora);
            await GravarConfiguracaoAsync(ChavesConfiguracao.Nuit, dados.Nuit, agora);
            auditoria.Registar("licenca.reaplicar", "Licenca", actualLicenca.Id, new { dados.Id, dados.Nuit });
            await db.SaveChangesAsync();
            cache.Invalidar();
            return await EstadoAsync();
        }
        if (await db.Licencas.FirstOrDefaultAsync(l => l.LicencaId == dados.Id) is { } anterior)
            throw new ConflitoException(anterior.RetiradaEmUtc is null
                ? "Esta licença já foi activada antes e foi substituída por outra."
                : "Esta licença foi retirada deste sistema. Para a voltar a usar, carregue em «Voltar a pôr…» no histórico.");
        if (ultima is { RetiradaEmUtc: not null })
            await RecusarFugaASuspensaoAsync(ultima, dados);
        // Uma substituta retirada por engano já não conta.
        var doMesmoNuit = await db.Licencas.Where(l => l.Nuit == dados.Nuit && l.RetiradaEmUtc == null).Select(l => l.Texto).ToListAsync();
        var ultimaSubstituta = doMesmoNuit.Select(t => FormatoLicenca.Ler(t, chave.Chave, out _)).Where(d => d?.Substitui == true).Max(d => d!.Ordem) ?? 0;
        if ((dados.Ordem ?? 0) < ultimaSubstituta)
            throw new ConflitoException("Esta licença foi substituída por outra mais recente da LAM Company.");
        if (actualLicenca is not null && actualLicenca.Nuit == dados.Nuit && dados.Substitui != true)
        {
            var emVigor = FormatoLicenca.Ler(actualLicenca.Texto, chave.Chave, out _);
            var fimActual = emVigor is not null && estadoRemoto is not null ? estadoRemoto.FimDe(emVigor) : actualLicenca.ValidaAte;
            if (fimActual > validaAte)
                throw new RegraNegocioException($"A licença actual é válida até {fimActual:dd/MM/yyyy}; esta terminaria antes ({validaAte:dd/MM/yyyy}).");
        }

        await using var transacao = await db.Database.BeginTransactionAsync();
        var licenca = await PorEmVigorAsync(dados, texto, null, ultima, agora);
        await db.SaveChangesAsync();
        auditoria.Registar("licenca.activar", "Licenca", licenca.Id, new { dados.Id, dados.Nome, dados.Nuit, ValidaAte = dados.ValidaAte.ToString("yyyy-MM-dd") });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        cache.Invalidar();
        return await EstadoAsync();
    }

    /// <summary>Grava a licença como a última e copia o nome e o NUIT para o estabelecimento. <paramref name="existente"/>: uma do histórico que volta a valer.</summary>
    private async Task<LicencaSistema> PorEmVigorAsync(DadosLicenca dados, string texto, LicencaSistema? existente, LicencaSistema? ultima, DateTime agora)
    {
        var licenca = existente ?? db.Licencas.Add(new LicencaSistema
        {
            LicencaId = dados.Id, NomeComercial = dados.Nome, Nuit = dados.Nuit, EmitidaEm = dados.EmitidaEm, ValidaAte = dados.ValidaAte,
            Texto = FormatoLicenca.Normalizar(texto),
        }).Entity;
        // Fica sempre depois da anterior, mesmo que o relógio tenha andado para trás; a detecção do relógio atrasado passa para esta.
        licenca.ActivadaEmUtc = ultima is not null && ultima.ActivadaEmUtc >= agora ? ultima.ActivadaEmUtc.AddSeconds(1) : agora;
        licenca.ActivadaPorId = actual.Id;
        licenca.UltimaVerificacaoUtc = Max(Max(agora, licenca.UltimaVerificacaoUtc), ultima?.UltimaVerificacaoUtc ?? agora);
        (licenca.RetiradaEmUtc, licenca.RetiradaPorId, licenca.MotivoRetirada) = (null, null, null);
        await GravarConfiguracaoAsync(ChavesConfiguracao.NomeEstabelecimento, dados.Nome, agora);
        await GravarConfiguracaoAsync(ChavesConfiguracao.Nuit, dados.Nuit, agora);
        return licenca;
    }

    /// <summary>A suspensão está ligada ao NUIT: retirar a licença e pôr a de outro NUIT não a pode desfazer.</summary>
    private async Task RecusarFugaASuspensaoAsync(LicencaSistema ultima, DadosLicenca nova)
    {
        if (nova.Nuit != ultima.Nuit && await EstadoRemotoAsync(ultima.Nuit) is { Suspenso: true })
            throw new RegraNegocioException("Este sistema está suspenso pela LAM Company: não aceita a licença de outro NUIT até ser reactivado.");
    }

    /// <summary>Lê e valida a licença que vai para o lugar da actual. Com o código de instalação pode terminar antes dela ou já ter sido usada.</summary>
    private async Task<(DadosLicenca Dados, string Texto, DateOnly ValidaAte, LicencaSistema? Existente, LicencaSistema? Ultima)> LerParaTrocaAsync(
        string? texto, Guid? licencaId, CancellationToken ct)
    {
        if (licencaId is { } id)
            texto = await db.Licencas.Where(l => l.LicencaId == id).Select(l => l.Texto).FirstOrDefaultAsync(ct)
                ?? throw new NaoEncontradoException("Licença não encontrada no histórico.");
        var dados = FormatoLicenca.Ler(texto ?? "", chave.Chave, out var erro) ?? throw new RegraNegocioException(erro!);
        var ultima = await UltimaAsync(ct);
        if (ultima is { RetiradaEmUtc: null } && ultima.LicencaId == dados.Id)
            throw new RegraNegocioException("Esta já é a licença em uso.");
        var validaAte = (await EstadoRemotoAsync(dados.Nuit))?.FimDe(dados) ?? dados.ValidaAte;
        if (validaAte < await config.HojeAsync(relogio))
            throw new RegraNegocioException($"Esta licença já expirou em {validaAte:dd/MM/yyyy}.");
        if (ultima is not null)
            await RecusarFugaASuspensaoAsync(ultima, dados);
        return (dados, texto!, validaAte, await db.Licencas.FirstOrDefaultAsync(l => l.LicencaId == dados.Id, ct), ultima);
    }

    /// <summary>O que diz a licença a pôr, para comparar com a actual. Não altera nada.</summary>
    public async Task<LicencaLidaDto> LerAsync(LicencaParaTroca pedido, CancellationToken ct = default)
    {
        var l = await LerParaTrocaAsync(pedido.Texto, pedido.LicencaId, ct);
        return new(l.Dados.Nome, l.Dados.Nuit, l.Dados.EmitidaEm, l.ValidaAte, l.Dados.ModulosExcluidos);
    }

    /// <summary>
    /// Retira a licença em uso, para corrigir um erro: fica no histórico e o sistema fica sem licença até activar outra. Só a licença muda;
    /// vendas, clientes, produtos e configurações ficam como estão. Exige o código de instalação.
    /// </summary>
    public async Task<EstadoLicencaDto> RetirarAsync(RetirarLicenca pedido, CancellationToken ct = default)
    {
        await ConfirmarCodigoAsync(pedido.Codigo, ct);
        var licenca = await EmVigorAsync(ct) ?? throw new RegraNegocioException("Este sistema não tem licença em uso.");
        MarcarRetirada(licenca, pedido.Motivo);
        auditoria.Registar("licenca.retirar", "Licenca", licenca.Id,
            new { licenca.LicencaId, licenca.NomeComercial, licenca.Nuit, ValidaAte = licenca.ValidaAte.ToString("yyyy-MM-dd"), Motivo = pedido.Motivo.Trim() });
        await db.SaveChangesAsync(ct);
        cache.Invalidar();
        return await EstadoAsync(ct);
    }

    /// <summary>
    /// Troca a licença em uso por outra de uma só vez (ou volta a pôr uma do histórico). Com o código de instalação a nova pode terminar
    /// antes. Se o código ou a licença nova não servirem, a actual fica como está.
    /// </summary>
    public async Task<EstadoLicencaDto> TrocarAsync(TrocarLicenca pedido, CancellationToken ct = default)
    {
        await ConfirmarCodigoAsync(pedido.Codigo, ct);
        var nova = await LerParaTrocaAsync(pedido.Texto, pedido.LicencaId, ct);
        var agora = relogio.GetUtcNow().UtcDateTime;

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        var retirada = nova.Ultima is { RetiradaEmUtc: null } ? nova.Ultima : null;
        if (retirada is not null)
            MarcarRetirada(retirada, pedido.Motivo);
        var licenca = await PorEmVigorAsync(nova.Dados, nova.Texto, nova.Existente, nova.Ultima, agora);
        await db.SaveChangesAsync(ct);
        auditoria.Registar("licenca.trocar", "Licenca", licenca.Id, new
        {
            Motivo = pedido.Motivo.Trim(),
            Retirada = retirada?.LicencaId, RetiradaValidaAte = retirada?.ValidaAte.ToString("yyyy-MM-dd"),
            Nova = nova.Dados.Id, nova.Dados.Nome, nova.Dados.Nuit, ValidaAte = nova.Dados.ValidaAte.ToString("yyyy-MM-dd"),
        });
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        cache.Invalidar();
        return await EstadoAsync(ct);
    }

    private async Task ConfirmarCodigoAsync(string codigo, CancellationToken ct)
    {
        await codigoInstalacao.ConfirmarAsync(codigo, AccaoCodigoErrado, ct);
        auditoria.Registar(AccaoCodigoCerto); // recomeça a contagem dos errados
        await db.SaveChangesAsync(ct);
    }

    private void MarcarRetirada(LicencaSistema licenca, string motivo) =>
        (licenca.RetiradaEmUtc, licenca.RetiradaPorId, licenca.MotivoRetirada) = (relogio.GetUtcNow().UtcDateTime, actual.Id, motivo.Trim());

    /// <summary>
    /// Retira o bloqueio «relógio atrasado» com o código de desbloqueio da LAM Company. O código só vale para o pedido actual (NUIT e
    /// última utilização registada), por isso serve uma única vez, e só até à sua validade. A última utilização passa a ser agora.
    /// </summary>
    public async Task<EstadoLicencaDto> DesbloquearRelogioAsync(string codigo)
    {
        var dados = FormatoLicenca.LerDesbloqueio(codigo, chave.Chave, out var erro) ?? throw new RegraNegocioException(erro!);
        var licenca = await EmVigorAsync()
                      ?? throw new RegraNegocioException("Este sistema ainda não tem licença.");
        if (dados.Nuit != licenca.Nuit)
            throw new RegraNegocioException($"Este código é para o NUIT {dados.Nuit}; a licença deste sistema é do NUIT {licenca.Nuit}.");
        var pedido = FormatoLicenca.PedidoDesbloqueio(licenca.Nuit, licenca.UltimaVerificacaoUtc);
        if (dados.Pedido != pedido)
            throw new RegraNegocioException($"Este código é para o pedido {dados.Pedido}, não para o pedido actual ({pedido}). Peça um código novo.");
        var hoje = await config.HojeAsync(relogio);
        if (hoje > dados.ValidoAte)
            throw new RegraNegocioException($"Este código expirou em {dados.ValidoAte:dd/MM/yyyy}. Peça um código novo.");

        var agora = relogio.GetUtcNow().UtcDateTime;
        var anterior = licenca.UltimaVerificacaoUtc;
        licenca.UltimaVerificacaoUtc = agora;
        auditoria.Registar("licenca.desbloquear-relogio", "Licenca", licenca.Id,
            new { dados.Id, dados.Pedido, Anterior = anterior.ToString("O"), Agora = agora.ToString("O") });
        await db.SaveChangesAsync();
        cache.Invalidar();
        return await EstadoAsync();
    }

    /// <summary>
    /// Retira o bloqueio «relógio atrasado» com o código de instalação, sem pedir um código à LAM Company. Só se o relógio está mesmo
    /// bloqueado e a data do servidor não é anterior à emissão da licença (sinal de que ainda está errada). A validade da licença e uma
    /// suspensão continuam a contar.
    /// </summary>
    public async Task<EstadoLicencaDto> DesbloquearRelogioAsync(DesbloquearRelogioInstalacao pedido, CancellationToken ct = default)
    {
        await ConfirmarCodigoAsync(pedido.Codigo, ct);
        var licenca = await EmVigorAsync(ct) ?? throw new RegraNegocioException("Este sistema não tem licença em uso.");
        var agora = relogio.GetUtcNow().UtcDateTime;
        if (!RelogioAtrasado(licenca, agora))
            throw new RegraNegocioException("O relógio não está bloqueado.");
        var emitidaEm = FormatoLicenca.Ler(licenca.Texto, chave.Chave, out _)?.EmitidaEm ?? licenca.EmitidaEm;
        var hoje = await config.HojeAsync(relogio);
        if (hoje < emitidaEm)
            throw new RegraNegocioException($"A data deste servidor ({hoje:dd/MM/yyyy}) é anterior à emissão da licença ({emitidaEm:dd/MM/yyyy}). Acerte primeiro a data e a hora do Windows.");

        var anterior = licenca.UltimaVerificacaoUtc;
        licenca.UltimaVerificacaoUtc = agora;
        auditoria.Registar("licenca.desbloquear-relogio", "Licenca", licenca.Id,
            new { Motivo = pedido.Motivo.Trim(), ComCodigoInstalacao = true, Anterior = anterior.ToString("O"), Agora = agora.ToString("O") });
        await db.SaveChangesAsync(ct);
        cache.Invalidar();
        return await EstadoAsync(ct);
    }

    /// <summary>A data do servidor está muito antes da última utilização: o relógio andou para trás.</summary>
    private static bool RelogioAtrasado(LicencaSistema licenca, DateTime agora) => agora < licenca.UltimaVerificacaoUtc - FolgaRelogio;

    public async Task<IReadOnlyList<LicencaDto>> HistoricoAsync(CancellationToken ct = default)
    {
        var lista = await db.Licencas.AsNoTracking().OrderByDescending(l => l.ActivadaEmUtc).ThenByDescending(l => l.Id).ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(lista.SelectMany(l => new[] { l.ActivadaPorId, l.RetiradaPorId }).OfType<int>().Distinct(), ct);
        return [.. lista.Select(l => new LicencaDto(l.LicencaId, l.NomeComercial, l.Nuit, l.EmitidaEm, l.ValidaAte, l.ActivadaEmUtc,
            l.ActivadaPorId is int u ? nomes.GetValueOrDefault(u) : null,
            l.RetiradaEmUtc, l.RetiradaPorId is int r ? nomes.GetValueOrDefault(r) : null, l.MotivoRetirada))];
    }

    /// <summary>NUIT da licença em vigor (para as Configurações não o deixarem mudar), ou null sem licença.</summary>
    public Task<string?> NuitLicenciadoAsync() =>
        db.Licencas.OrderByDescending(l => l.ActivadaEmUtc).ThenByDescending(l => l.Id).Select(l => l.Nuit).FirstOrDefaultAsync();

    private async Task GravarConfiguracaoAsync(string chaveConfig, string valor, DateTime agora)
    {
        var c = await db.Configuracoes.FirstOrDefaultAsync(x => x.Chave == chaveConfig) ?? db.Configuracoes.Add(new Configuracao { Chave = chaveConfig }).Entity;
        c.Valor = valor;
        c.AlteradoEmUtc = agora;
        c.AlteradoPorId = actual.Id;
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
