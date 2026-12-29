using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary>
/// App de venda (APK) que este servidor tem para os tablets. <see cref="ChaveFixa"/>: assinada com a chave própria; só assim o
/// Android a instala por cima da anterior (a chave provisória muda em cada compilação).
/// </summary>
public sealed record VersaoAppVenda(string Versao, int Codigo, bool ChaveFixa, long Tamanho, string Sha256);

/// <summary>Lê a APK do servidor. Null = não há APK, ou é de uma versão antiga que ainda não diz a sua versão.</summary>
public interface IAppVenda
{
    VersaoAppVenda? Actual();
}

/// <summary>Tablets a actualizar; null = todos os que estão desactualizados e se podem actualizar.</summary>
public sealed record PedirActualizacaoApp(IReadOnlyList<int>? Ids);

/// <summary>O que a app do tablet diz de si: versão, se está assinada com a chave fixa e porque falhou a última actualização.</summary>
public sealed record VersaoAppAparelho(string Versao, bool ChaveFixa, string? Erro = null);

/// <summary>Actualização pedida para este tablet; null = nada a fazer.</summary>
public sealed record RespostaVersaoApp(VersaoAppVenda? Actualizacao);

/// <summary>
/// Actualização da app dos tablets a partir do servidor: a gestão pede-a em Configurações → Postos, o tablet sabe do pedido quando
/// diz a sua versão, descarrega a APK pela rede local e instala-a. O pedido fica até o tablet aparecer com a versão nova.
/// </summary>
public class ServicoActualizacaoApp(IAppDbContext db, IAuditoria auditoria, IAppVenda app, TimeProvider relogio)
{
    /// <summary>A versão do tablet é anterior à do servidor? Versões que não se percebem não contam como desactualizadas.</summary>
    public static bool Desactualizada(string? doTablet, string? doServidor) =>
        Version.TryParse(doTablet, out var t) && Version.TryParse(doServidor, out var s) && t < s;

    /// <summary>Pede a actualização e devolve quantos tablets a vão receber.</summary>
    public async Task<int> PedirAsync(IReadOnlyList<int>? ids, CancellationToken ct = default)
    {
        var versao = app.Actual() ?? throw new RegraNegocioException("Este servidor ainda não tem uma app de venda que se possa enviar aos tablets. Actualize-o com o LAMGest-Setup.exe mais recente.");
        if (!versao.ChaveFixa)
            throw new RegraNegocioException("A app deste servidor está assinada com uma chave provisória: o Android não a instala por cima da anterior. Instale-a à mão, pelo QR code.");
        var aparelhos = await db.Aparelhos.Where(a => a.Estado == EstadoAparelho.Activo && (ids == null || ids.Contains(a.Id))).ToListAsync(ct);
        var escolhidos = aparelhos.Where(a => a.AppActualizavel && Desactualizada(a.VersaoApp, versao.Versao)).ToList();
        if (escolhidos.Count == 0)
            throw new RegraNegocioException("Nenhum destes tablets se pode actualizar daqui: já têm a versão nova ou ainda têm uma app antiga, que se troca à mão pelo QR code.");
        foreach (var a in escolhidos)
        {
            a.ActualizarPedidoEmUtc = relogio.GetUtcNow().UtcDateTime;
            a.ActualizarErro = null;
            auditoria.Registar("aparelho.actualizar-app", "Aparelho", a.Id, new { a.Nome, De = a.VersaoApp, Para = versao.Versao });
        }
        await db.SaveChangesAsync(ct);
        return escolhidos.Count;
    }

    /// <summary>Desiste de uma actualização que o tablet ainda não fez.</summary>
    public async Task CancelarAsync(int id, CancellationToken ct = default)
    {
        var a = await db.Aparelhos.FirstOrDefaultAsync(x => x.Id == id && x.Estado != EstadoAparelho.Removido, ct) ?? throw new NaoEncontradoException("Aparelho não encontrado.");
        if (a.ActualizarPedidoEmUtc is null)
            return;
        a.ActualizarPedidoEmUtc = null;
        a.ActualizarErro = null;
        auditoria.Registar("aparelho.cancelar-actualizacao", "Aparelho", a.Id, new { a.Nome, a.VersaoApp });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>O tablet diz a versão que tem: guarda-se (só se mudou) e responde-se com a actualização pedida, se ainda fizer falta.</summary>
    public async Task<RespostaVersaoApp> ReceberAsync(int aparelhoId, VersaoAppAparelho dados, CancellationToken ct = default)
    {
        var versao = (dados.Versao ?? "").Trim();
        if (versao.Length is 0 or > 30)
            throw new RegraNegocioException("Versão da app inválida.");
        var a = await db.Aparelhos.FirstOrDefaultAsync(x => x.Id == aparelhoId, ct) ?? throw new NaoEncontradoException("Aparelho não encontrado.");
        var servidor = app.Actual();
        if (a.VersaoApp != versao || a.AppActualizavel != dados.ChaveFixa)
        {
            if (a.VersaoApp != versao)
                auditoria.Registar("aparelho.versao-app", "Aparelho", a.Id, new { a.Nome, De = a.VersaoApp, Para = versao });
            a.VersaoApp = versao;
            a.AppActualizavel = dados.ChaveFixa;
        }
        var falta = servidor is { ChaveFixa: true } && a.AppActualizavel && Desactualizada(versao, servidor.Versao);
        if (!falta)
        {
            a.ActualizarPedidoEmUtc = null;
            a.ActualizarErro = null;
        }
        else if (a.ActualizarPedidoEmUtc is not null && dados.Erro is not null)
        {
            var erro = dados.Erro.Trim();
            a.ActualizarErro = erro.Length == 0 ? null : erro.Length > 200 ? erro[..200] : erro;
        }
        await db.SaveChangesAsync(ct);
        return new RespostaVersaoApp(falta && a.ActualizarPedidoEmUtc is not null ? servidor : null);
    }
}
