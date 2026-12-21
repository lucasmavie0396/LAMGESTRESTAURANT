using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Sistema;

/// <summary>Estado do túnel (programa cloudflared) que leva o link do restaurante até este servidor.</summary>
public enum EstadoTunel { Desligado, SemPrograma, SemToken, ALigar, Ligado, Erro }

/// <summary>
/// Acesso remoto: o restaurante tem um endereço próprio (ex.: restaurante.lamgest.co.mz) que um túnel Cloudflare liga a este
/// servidor, sem abrir portas no router. Configuração e estado partilhados entre os pedidos (o filtro de cada pedido não vai à base).
/// </summary>
public sealed class ConfigAcessoRemoto
{
    private volatile Instantaneo actual = new(false, null);
    private volatile EstadoActual estado = new(EstadoTunel.Desligado, null, null);

    public sealed record Instantaneo(bool Activo, string? Endereco);
    public sealed record EstadoActual(EstadoTunel Estado, string? Mensagem, DateTime? DesdeUtc);

    public bool Activo => actual.Activo;
    public string? Endereco => actual.Endereco;
    /// <summary>Muda sempre que a configuração é gravada: o túnel volta a arrancar com o token novo.</summary>
    public int Versao { get; private set; }

    public void Definir(bool activo, string? endereco)
    {
        actual = new Instantaneo(activo, endereco);
        Versao++;
    }

    public EstadoActual Estado => estado;

    public void DefinirEstado(EstadoTunel novo, string? mensagem)
    {
        var anterior = estado;
        estado = new EstadoActual(novo, mensagem, anterior.Estado == novo ? anterior.DesdeUtc : DateTime.UtcNow);
    }
}

public sealed record AcessoRemotoDto(bool Activo, string? Endereco, bool TemToken, EstadoTunel Estado, string? Mensagem, DateTime? DesdeUtc,
    bool ProgramaInstalado, IReadOnlyList<string> PermissoesBloqueadas, bool ExigirCodigo = false);

/// <summary>
/// <paramref name="Token"/>: null ou vazio = manter o guardado. <paramref name="Codigo"/>: código de acesso remoto enviado pela LAM Company
/// (endereço e token num só texto); quando vem, substitui o endereço e o token. <paramref name="ExigirCodigo"/>: só entra de fora quem tiver
/// o código do telemóvel activo (null = não mexe; na primeira configuração fica ligado).
/// </summary>
public sealed record GuardarAcessoRemoto(bool Activo, string? Endereco, string? Token, string? Codigo = null, bool? ExigirCodigo = null);

/// <summary>Programa do túnel (cloudflared): onde está instalado neste servidor e como arrancá-lo.</summary>
public interface IProgramaTunel
{
    /// <summary>Caminho do programa, ou null se não estiver instalado.</summary>
    string? Caminho();
    /// <summary>Arranca o túnel com o token (nunca na linha de comandos); cada linha do registo do programa vai para <paramref name="linha"/>.</summary>
    IProcessoTunel Iniciar(string caminho, string token, Action<string> linha);
}

public interface IProcessoTunel : IDisposable
{
    bool Terminou { get; }
    void Parar();
}

/// <summary>Configurações → Acesso remoto (permissão configuracoes.gerir). O token do túnel fica cifrado e nunca é devolvido.</summary>
public partial class ServicoAcessoRemoto(IAppDbContext db, IAuditoria auditoria, ICifraSegredos cifra, ConfigAcessoRemoto config, IProgramaTunel programa)
{
    public const string ChaveActivo = "acesso-remoto.activo", ChaveEndereco = "acesso-remoto.endereco", ChaveToken = "acesso-remoto.token",
        ChaveExigirCodigo = "acesso-remoto.exigir-codigo";

    public async Task<AcessoRemotoDto> ObterAsync(CancellationToken ct = default)
    {
        var valores = await LerAsync(ct);
        var estado = config.Estado;
        return new AcessoRemotoDto(valores.Activo, valores.Endereco, valores.Token is not null, estado.Estado, estado.Mensagem, estado.DesdeUtc,
            programa.Caminho() is not null, [.. Seguranca.Permissoes.BloqueadasRemoto.Order()], valores.ExigirCodigo ?? valores.Endereco is null);
    }

    public async Task<AcessoRemotoDto> GuardarAsync(GuardarAcessoRemoto dados, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(dados.Codigo))
        {
            var lido = LAMGestRestaurant.Licenciamento.CodigoAcessoRemoto.Ler(dados.Codigo)
                ?? throw new RegraNegocioException("O código de acesso remoto não é válido: copie-o inteiro da mensagem da LAM Company (começa por «LAMGEST-REMOTO:»).");
            dados = dados with { Endereco = lido.Endereco, Token = lido.Token, Codigo = null };
        }
        var endereco = NormalizarEndereco(dados.Endereco);
        if (dados.Endereco is { Length: > 0 } && endereco is null)
            throw new RegraNegocioException("Escreva só o endereço do restaurante (ex.: restaurante.lamgest.co.mz), sem «https://» nem barras.");
        var token = string.IsNullOrWhiteSpace(dados.Token) ? null : dados.Token.Trim();
        if (token is not null && !TokenValido(token))
            throw new RegraNegocioException("O token não é válido: copie-o inteiro do painel da Cloudflare (Túnel → «Install connector»).");
        var anteriores = await LerAsync(ct);
        if (dados.Activo && endereco is null)
            throw new RegraNegocioException("Indique o endereço do restaurante antes de ligar o acesso remoto.");
        if (dados.Activo && token is null && anteriores.Token is null)
            throw new RegraNegocioException("Cole o token do túnel antes de ligar o acesso remoto.");

        await DefinirAsync(ChaveActivo, dados.Activo ? "true" : "false", "Acesso remoto (link externo) ligado", ct);
        await DefinirAsync(ChaveEndereco, endereco ?? "", "Endereço do acesso remoto", ct);
        if (token is not null)
            await DefinirAsync(ChaveToken, cifra.Cifrar(token), "Token do túnel do acesso remoto (cifrado)", ct);
        // Restaurantes que já usavam o link antes desta opção: fica como estava, para ninguém ficar de fora sem aviso.
        var exigir = dados.ExigirCodigo ?? anteriores.ExigirCodigo ?? anteriores.Endereco is null;
        if (exigir != anteriores.ExigirCodigo)
        {
            await DefinirAsync(ChaveExigirCodigo, exigir ? "true" : "false", "Acesso remoto: só com o código do telemóvel", ct);
            auditoria.Registar(exigir ? "acesso-remoto.exigir-codigo" : "acesso-remoto.dispensar-codigo", "Configuracao", ChaveExigirCodigo);
        }
        auditoria.Registar(dados.Activo == anteriores.Activo ? "acesso-remoto.configurar" : dados.Activo ? "acesso-remoto.ligar" : "acesso-remoto.desligar",
            "Configuracao", ChaveActivo, new { dados.Activo, Endereco = endereco, TokenNovo = token is not null });
        await db.SaveChangesAsync(ct);
        config.Definir(dados.Activo, endereco);
        return await ObterAsync(ct);
    }

    /// <summary>Corta o acesso remoto já (o túnel pára e os pedidos que ainda cheguem de fora são recusados).</summary>
    public async Task DesligarAsync(CancellationToken ct = default)
    {
        await DefinirAsync(ChaveActivo, "false", "Acesso remoto (link externo) ligado", ct);
        auditoria.Registar("acesso-remoto.desligar", "Configuracao", ChaveActivo);
        await db.SaveChangesAsync(ct);
        config.Definir(false, config.Endereco);
    }

    /// <summary>Lê a configuração gravada para a memória (arranque do servidor).</summary>
    public async Task CarregarAsync(CancellationToken ct = default)
    {
        var valores = await LerAsync(ct);
        config.Definir(valores.Activo, valores.Endereco);
    }

    /// <summary>Token decifrado, só para arrancar o túnel. Null se não houver ou não for possível decifrar.</summary>
    public async Task<string?> TokenAsync(CancellationToken ct = default) => (await LerAsync(ct)).Token is { } t ? cifra.Decifrar(t) : null;

    private sealed record Valores(bool Activo, string? Endereco, string? Token, bool? ExigirCodigo);

    private async Task<Valores> LerAsync(CancellationToken ct)
    {
        var lidos = await db.Configuracoes.AsNoTracking().Where(c => c.Chave == ChaveActivo || c.Chave == ChaveEndereco || c.Chave == ChaveToken || c.Chave == ChaveExigirCodigo)
            .ToDictionaryAsync(c => c.Chave, c => c.Valor, ct);
        return new Valores(lidos.GetValueOrDefault(ChaveActivo) == "true", Vazio(lidos.GetValueOrDefault(ChaveEndereco)), Vazio(lidos.GetValueOrDefault(ChaveToken)),
            lidos.TryGetValue(ChaveExigirCodigo, out var exigir) ? exigir == "true" : null);
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private async Task DefinirAsync(string chave, string valor, string descricao, CancellationToken ct)
    {
        var c = await db.Configuracoes.FirstOrDefaultAsync(x => x.Chave == chave, ct)
            ?? db.Configuracoes.Add(new Configuracao { Chave = chave, Descricao = descricao }).Entity;
        c.Valor = valor;
        c.AlteradoEmUtc = DateTime.UtcNow;
    }

    /// <summary>Nome do servidor em minúsculas (ex.: restaurante.lamgest.co.mz), ou null se não for um nome válido.</summary>
    public static string? NormalizarEndereco(string? endereco)
    {
        var e = endereco?.Trim().TrimEnd('/').ToLowerInvariant() ?? "";
        if (e.StartsWith("https://", StringComparison.Ordinal)) e = e[8..];
        return e.Length is > 0 and <= 253 && NomeServidor().IsMatch(e) ? e : null;
    }

    /// <summary>Token de túnel da Cloudflare: base64 de um JSON com a conta («a»), o túnel («t») e o segredo («s»).</summary>
    public static bool TokenValido(string token)
    {
        if (token.Length is < 40 or > 4000 || token.Any(char.IsWhiteSpace))
            return false;
        try
        {
            var texto = Encoding.UTF8.GetString(Convert.FromBase64String(token.PadRight(token.Length + (4 - token.Length % 4) % 4, '=')));
            using var json = JsonDocument.Parse(texto);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("a", out _) && json.RootElement.TryGetProperty("t", out _) && json.RootElement.TryGetProperty("s", out _);
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"^(?=.{1,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex NomeServidor();
}
