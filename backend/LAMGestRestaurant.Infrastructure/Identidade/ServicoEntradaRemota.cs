using System.Security.Cryptography;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Dados;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Infrastructure.Identidade;

/// <summary>PorActivar: o restaurante exige o código e este utilizador ainda não o activou (ou o segredo já não se consegue ler).</summary>
public enum ResultadoCodigo { Valido, Falta, Errado, PorActivar }

/// <summary>
/// Reforço da entrada pelo acesso remoto: código do telemóvel (activa-se só dentro do restaurante, para quem roubar a palavra-passe
/// não o poder activar por fora), «só consulta» e aparelhos por onde já se entrou.
/// </summary>
public class ServicoEntradaRemota(
    AppDbContext db,
    UserManager<Utilizador> utilizadores,
    IUtilizadorActual actual,
    IAuditoria auditoria,
    ICifraSegredos cifra,
    ConfigAcessoRemoto config,
    TimeProvider relogio)
{
    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    // ---------- Código do telemóvel ----------

    /// <summary>Verifica o código escrito na entrada (do telemóvel ou de reserva). Um código certo fica logo gasto.</summary>
    public async Task<ResultadoCodigo> VerificarAsync(int utilizadorId, string? escrito)
    {
        var r = await db.UtilizadoresRemotos.AsNoTracking().FirstOrDefaultAsync(x => x.UtilizadorId == utilizadorId);
        if (r?.SegredoCifrado is null)
            return await ExigidoAsync() ? ResultadoCodigo.PorActivar : ResultadoCodigo.Valido;
        var codigo = CodigoTelemovel.Normalizar(escrito);
        if (codigo.Length == 0)
            return ResultadoCodigo.Falta;

        // Gastar o código na base com condição: dois pedidos ao mesmo tempo com o mesmo código não entram os dois.
        if (codigo.Length == 6)
        {
            if (cifra.Decifrar(r.SegredoCifrado) is not { } segredo)
                return ResultadoCodigo.PorActivar; // servidor reinstalado sem as chaves: activa-se de novo no restaurante
            return CodigoTelemovel.Verificar(segredo, codigo, relogio.GetUtcNow(), r.UltimoPasso) is { } passo
                && await db.UtilizadoresRemotos.Where(x => x.Id == r.Id && x.UltimoPasso < passo).ExecuteUpdateAsync(s => s.SetProperty(x => x.UltimoPasso, passo)) == 1
                ? ResultadoCodigo.Valido : ResultadoCodigo.Errado;
        }
        var hash = CodigoTelemovel.Hash(codigo);
        var reserva = Reserva(r);
        if (!reserva.Contains(hash))
            return ResultadoCodigo.Errado;
        var restantes = string.Join(',', reserva.Where(h => h != hash));
        if (await db.UtilizadoresRemotos.Where(x => x.Id == r.Id && x.CodigosReserva == r.CodigosReserva).ExecuteUpdateAsync(s => s.SetProperty(x => x.CodigosReserva, restantes)) != 1)
            return ResultadoCodigo.Errado;
        auditoria.Registar("codigo-telemovel.reserva-usada", "Utilizador", utilizadorId, new { Restam = reserva.Count - 1 });
        return ResultadoCodigo.Valido;
    }

    public async Task<EstadoCodigoTelemovel> EstadoAsync(CancellationToken ct = default)
    {
        var r = await db.UtilizadoresRemotos.AsNoTracking().FirstOrDefaultAsync(x => x.UtilizadorId == actual.Id, ct);
        return new EstadoCodigoTelemovel(r?.SegredoCifrado is not null, r?.CodigoActivoDesdeUtc, r is null ? 0 : Reserva(r).Count);
    }

    /// <summary>Primeiro passo: segredo novo por confirmar. O código que já estiver activo continua a valer até à confirmação.</summary>
    public async Task<(string Segredo, string Endereco)> IniciarAsync(string palavraPasse)
    {
        var u = await EuAsync(palavraPasse);
        var r = await RegistoAsync(u.Id);
        var segredo = CodigoTelemovel.NovoSegredo();
        r.SegredoPorConfirmar = cifra.Cifrar(segredo);
        await db.SaveChangesAsync();
        return (segredo, CodigoTelemovel.Endereco(segredo, u.UserName!, config.Endereco));
    }

    /// <summary>Segundo passo: um código certo prova que a app do telemóvel ficou bem configurada. Devolve os códigos de reserva.</summary>
    public async Task<CodigosDeReserva> ConfirmarAsync(string codigo)
    {
        var u = await EuAsync(null);
        var r = await RegistoAsync(u.Id);
        if (r.SegredoPorConfirmar is null || cifra.Decifrar(r.SegredoPorConfirmar) is not { } segredo)
            throw new RegraNegocioException("Comece por ler o QR code com a app do telemóvel.");
        if (CodigoTelemovel.Verificar(segredo, CodigoTelemovel.Normalizar(codigo), relogio.GetUtcNow(), 0) is not { } passo)
            throw new RegraNegocioException("Código errado. Confirme que a hora do telemóvel e a do servidor estão certas (automáticas) e escreva o código que está agora no ecrã.");
        var reserva = CodigoTelemovel.NovosDeReserva();
        r.SegredoCifrado = r.SegredoPorConfirmar;
        r.SegredoPorConfirmar = null;
        r.CodigoActivoDesdeUtc = Agora;
        r.UltimoPasso = passo;
        r.CodigosReserva = string.Join(',', reserva.Select(c => CodigoTelemovel.Hash(CodigoTelemovel.Normalizar(c))));
        auditoria.Registar("codigo-telemovel.activar", "Utilizador", u.Id, new { u.UserName });
        await db.SaveChangesAsync();
        return new CodigosDeReserva(reserva);
    }

    public async Task DesactivarMeuAsync(string palavraPasse) => await RetirarAsync(await EuAsync(palavraPasse));

    /// <summary>Administrador: retira o código (telemóvel perdido). O utilizador volta a activá-lo no restaurante.</summary>
    public async Task RetirarAsync(int utilizadorId) =>
        await RetirarAsync(await utilizadores.FindByIdAsync(utilizadorId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ?? throw new NaoEncontradoException("Utilizador não encontrado."));

    private async Task RetirarAsync(Utilizador u)
    {
        var r = await db.UtilizadoresRemotos.FirstOrDefaultAsync(x => x.UtilizadorId == u.Id);
        if (r?.SegredoCifrado is null)
            return;
        (r.SegredoCifrado, r.SegredoPorConfirmar, r.CodigoActivoDesdeUtc, r.CodigosReserva) = (null, null, null, null);
        auditoria.Registar("codigo-telemovel.retirar", "Utilizador", u.Id, new { u.UserName });
        await db.SaveChangesAsync();
    }

    private async Task<bool> ExigidoAsync() =>
        await db.Configuracoes.AnyAsync(c => c.Chave == ServicoAcessoRemoto.ChaveExigirCodigo && c.Valor == "true");

    private async Task<Utilizador> EuAsync(string? palavraPasse)
    {
        var u = await utilizadores.FindByIdAsync($"{actual.Id}") ?? throw new NaoEncontradoException("Utilizador não encontrado.");
        if (palavraPasse is null)
            return u;
        if (await utilizadores.IsLockedOutAsync(u))
            throw new RegraNegocioException("Conta bloqueada temporariamente por tentativas falhadas. Tente mais tarde ou contacte o administrador.");
        if (!await utilizadores.CheckPasswordAsync(u, palavraPasse))
        {
            await utilizadores.AccessFailedAsync(u);
            throw new RegraNegocioException("A palavra-passe actual está errada.");
        }
        return u;
    }

    private async Task<UtilizadorRemoto> RegistoAsync(int utilizadorId) =>
        await db.UtilizadoresRemotos.FirstOrDefaultAsync(x => x.UtilizadorId == utilizadorId)
        ?? db.UtilizadoresRemotos.Add(new UtilizadorRemoto { UtilizadorId = utilizadorId }).Entity;

    private static List<string> Reserva(UtilizadorRemoto r) => [.. (r.CodigosReserva ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)];

    // ---------- Aparelhos ----------

    /// <summary>
    /// Regista a entrada num aparelho (navegador), pelo identificador guardado no cookie. Num aparelho novo para este utilizador,
    /// fica o aviso para o administrador. Devolve o identificador a guardar. Não grava: fica na gravação de quem chama.
    /// </summary>
    public async Task<string> RegistarAparelhoAsync(Utilizador u, string? token, string? navegador, string? ip)
    {
        if (token is not { Length: 43 })
            token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var hash = CodigoTelemovel.Hash(token);
        var a = await db.AparelhosRemotos.FirstOrDefaultAsync(x => x.UtilizadorId == u.Id && x.TokenHash == hash);
        if (a is null)
        {
            a = db.AparelhosRemotos.Add(new AparelhoRemoto { UtilizadorId = u.Id, TokenHash = hash, PrimeiraEntradaUtc = Agora }).Entity;
            auditoria.Registar("login.aparelho-novo", "Utilizador", u.Id, new { u.UserName, Aparelho = Descrever(navegador) });
        }
        (a.Descricao, a.EnderecoIp, a.UltimaEntradaUtc) = (Descrever(navegador), ip, Agora);
        return token;
    }

    public async Task<IReadOnlyList<AparelhoRemotoDto>> ListarAparelhosAsync(bool soNovos, CancellationToken ct = default) =>
        await (from a in db.AparelhosRemotos.AsNoTracking()
               join u in db.Users on a.UtilizadorId equals u.Id
               where !soNovos || a.VistoEmUtc == null
               orderby a.UltimaEntradaUtc descending, a.Id descending
               select new AparelhoRemotoDto(a.Id, u.Id, u.NomeCompleto, a.Descricao, a.EnderecoIp, a.PrimeiraEntradaUtc, a.UltimaEntradaUtc, a.VistoEmUtc == null))
            .Take(100).ToListAsync(ct);

    /// <summary>O administrador conhece o aparelho: o aviso desaparece.</summary>
    public async Task ReconhecerAsync(int id, CancellationToken ct = default)
    {
        var a = await AparelhoAsync(id, ct);
        if (a.VistoEmUtc is not null)
            return;
        a.VistoEmUtc = Agora;
        auditoria.Registar("aparelho-remoto.reconhecer", "Utilizador", a.UtilizadorId, new { a.Descricao, a.EnderecoIp });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Não reconhecido: esquece o aparelho e termina as sessões abertas do utilizador (em todo o lado, no prazo de 1 minuto).
    /// Quem souber a palavra-passe ainda entra: o ecrã manda também repô-la.
    /// </summary>
    public async Task ExpulsarAsync(int id, CancellationToken ct = default)
    {
        var a = await AparelhoAsync(id, ct);
        db.AparelhosRemotos.Remove(a);
        auditoria.Registar("aparelho-remoto.expulsar", "Utilizador", a.UtilizadorId, new { a.Descricao, a.EnderecoIp });
        if (await utilizadores.FindByIdAsync($"{a.UtilizadorId}") is { } u)
            await utilizadores.UpdateSecurityStampAsync(u); // grava também o resto
        await db.SaveChangesAsync(ct);
    }

    private async Task<AparelhoRemoto> AparelhoAsync(int id, CancellationToken ct) =>
        await db.AparelhosRemotos.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException("Aparelho não encontrado.");

    /// <summary>Navegador e sistema a partir do «User-Agent» (só para o administrador reconhecer o aparelho).</summary>
    public static string Descrever(string? navegador)
    {
        var n = navegador ?? "";
        bool Tem(string s) => n.Contains(s, StringComparison.OrdinalIgnoreCase);
        var programa = Tem("Edg") ? "Edge" : Tem("OPR/") ? "Opera" : Tem("Firefox") || Tem("FxiOS") ? "Firefox" : Tem("SamsungBrowser") ? "Samsung Internet"
            : Tem("Chrome") || Tem("CriOS") ? "Chrome" : Tem("Safari") ? "Safari" : "Navegador desconhecido";
        var sistema = Tem("Android") ? "Android" : Tem("iPhone") ? "iPhone" : Tem("iPad") ? "iPad" : Tem("Windows") ? "Windows" : Tem("Mac OS") ? "Mac" : Tem("Linux") ? "Linux" : null;
        return sistema is null ? programa : $"{programa} · {sistema}";
    }
}
