using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.Identidade;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Cada utilizador aparece e entra só nos seus postos (e nos tablets desses postos); sem postos, em todos.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class UtilizadoresPostosTests(AplicacaoTeste app)
{
    private async Task<(int Id, string Nome)> ComCodigoAsync(HttpClient admin, string perfil = PerfisPadrao.Garcom)
    {
        var nome = await app.CriarUtilizadorAsync(perfil);
        var id = await app.ComServicos(async s => (await s.GetRequiredService<UserManager<Utilizador>>().FindByNameAsync(nome))!.Id);
        if (perfil != PerfisPadrao.Administrador)
            await admin.Post($"/api/utilizadores/{id}/pin", new DefinirPin("25806", true)).Esperar(HttpStatusCode.NoContent);
        return (id, nome);
    }

    private static async Task<TerminalDto> PostoAsync(HttpClient admin) =>
        await (await admin.Post("/api/terminais", new GuardarTerminal(Unico("Posto "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();

    private static async Task<List<int>> TactilAsync(HttpClient c, int? terminalId = null) =>
        [.. (await c.Obter<List<UtilizadorTactil>>("/api/auth/tactil" + (terminalId is null ? "" : $"?terminalId={terminalId}"))).Select(u => u.Id)];

    [Fact]
    public async Task Cada_utilizador_aparece_e_entra_so_nos_seus_postos_e_tablets()
    {
        var admin = (await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador)).Cliente;
        var (sala, bar) = (await PostoAsync(admin), await PostoAsync(admin));
        var (ana, nomeAna) = await ComCodigoAsync(admin);
        var (rui, _) = await ComCodigoAsync(admin);
        await admin.Put($"/api/utilizadores/{ana}", new EditarUtilizador("Ana", [PerfisPadrao.Garcom], [sala.Id])).Esperar(HttpStatusCode.OK);
        await admin.Put($"/api/utilizadores/{ana}", new EditarUtilizador("Ana", [PerfisPadrao.Garcom], [999999])).Esperar(HttpStatusCode.UnprocessableEntity);
        await admin.Put($"/api/utilizadores/{ana}", new EditarUtilizador("Ana", [PerfisPadrao.Garcom])).Esperar(HttpStatusCode.OK); // sem indicar: mantém
        Assert.Equal([sala.Id], (await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{ana}")).Postos);

        var anonimo = app.CreateClient();
        var naSala = await TactilAsync(anonimo, sala.Id);
        Assert.True(naSala.Contains(ana) && naSala.Contains(rui));
        var noBar = await TactilAsync(anonimo, bar.Id);
        Assert.True(!noBar.Contains(ana) && noBar.Contains(rui));
        Assert.Contains(ana, await TactilAsync(anonimo)); // computador sem posto: todos

        // Credenciais certas no posto errado: recusa, e não fica com sessão.
        var recusado = await anonimo.Post("/api/auth/login-pin", new LoginPin(ana, "25806", bar.Id)).Esperar(HttpStatusCode.Forbidden);
        Assert.Contains("neste posto", await recusado.Content.ReadAsStringAsync());
        await anonimo.Post("/api/auth/login", new PedidoLogin(nomeAna, AplicacaoTeste.PalavraPasseTeste, bar.Id)).Esperar(HttpStatusCode.Forbidden);
        await anonimo.GetAsync("/api/auth/me").Esperar(HttpStatusCode.Unauthorized);
        await anonimo.Post("/api/auth/login-pin", new LoginPin(ana, "25806", sala.Id)).Esperar(HttpStatusCode.OK);
        await app.CreateClient().Post("/api/auth/login", new PedidoLogin(nomeAna, AplicacaoTeste.PalavraPasseTeste, sala.Id)).Esperar(HttpStatusCode.OK);

        // Tablet do Bar: manda o posto do aparelho, mesmo que o pedido diga outro.
        var codigo = (await (await admin.Post($"/api/configuracoes/postos/{bar.Id}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>()).Codigo;
        var emparelhado = await (await app.CreateClient().Post("/api/tablets/emparelhar", new Emparelhar(codigo, "Tablet Bar", "Sunmi V2s", "2.0")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
        var tablet = app.CreateClient();
        tablet.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, emparelhado.Token);
        var noTablet = await TactilAsync(tablet, sala.Id);
        Assert.True(!noTablet.Contains(ana) && noTablet.Contains(rui));
        await tablet.Post("/api/auth/login-pin", new LoginPin(ana, "25806", sala.Id)).Esperar(HttpStatusCode.Forbidden);
        await tablet.Post("/api/auth/login-pin", new LoginPin(rui, "25806", sala.Id)).Esperar(HttpStatusCode.OK);

        // Quem gere o sistema nunca fica trancado de fora.
        var (gestor, nomeGestor) = await ComCodigoAsync(admin, PerfisPadrao.Administrador);
        await admin.Put($"/api/utilizadores/{gestor}", new EditarUtilizador("Gestor", [PerfisPadrao.Administrador], [sala.Id])).Esperar(HttpStatusCode.OK);
        await app.CreateClient().Post("/api/auth/login", new PedidoLogin(nomeGestor, AplicacaoTeste.PalavraPasseTeste, bar.Id)).Esperar(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Escolher_os_utilizadores_a_partir_do_posto()
    {
        var admin = (await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador)).Cliente;
        var (sala, bar) = (await PostoAsync(admin), await PostoAsync(admin));
        var (ana, _) = await ComCodigoAsync(admin);
        var (rui, _) = await ComCodigoAsync(admin);
        await admin.Put($"/api/utilizadores/{ana}", new EditarUtilizador("Ana", [PerfisPadrao.Garcom], [bar.Id])).Esperar(HttpStatusCode.OK);

        var lista = await admin.Obter<List<UtilizadorDoPosto>>($"/api/utilizadores/posto/{sala.Id}");
        Assert.Equal((false, false), (lista.Single(u => u.Id == ana).Aparece, lista.Single(u => u.Id == ana).TodosOsPostos));
        Assert.Equal((true, true), (lista.Single(u => u.Id == rui).Aparece, lista.Single(u => u.Id == rui).TodosOsPostos));
        async Task<HttpResponseMessage> GuardarAsync(TerminalDto posto, int[] entram, int[] saem) =>
            await admin.Put($"/api/utilizadores/posto/{posto.Id}", new DefinirUtilizadoresPosto(
                [.. (await admin.Obter<List<UtilizadorDoPosto>>($"/api/utilizadores/posto/{posto.Id}")).Where(u => u.Aparece).Select(u => u.Id).Except(saem).Concat(entram)]));

        // A Ana passa a estar nos dois; o Rui, que estava em todos, sai só da Sala.
        await GuardarAsync(sala, [ana], [rui]).Esperar(HttpStatusCode.NoContent);
        Assert.Equal(new[] { sala.Id, bar.Id }.Order(), (await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{ana}")).Postos!.Order());
        var postosRui = (await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{rui}")).Postos!;
        Assert.True(!postosRui.Contains(sala.Id) && postosRui.Contains(bar.Id));

        // Tirar o último posto não pode transformar «só aqui» em «todos».
        await GuardarAsync(bar, [], [ana]).Esperar(HttpStatusCode.NoContent);
        var recusado = await GuardarAsync(sala, [], [ana]).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("só aparece neste posto", await recusado.Content.ReadAsStringAsync());
        Assert.Equal([sala.Id], (await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{ana}")).Postos);

        var caixa = (await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa)).Cliente;
        await caixa.GetAsync($"/api/utilizadores/posto/{sala.Id}").Esperar(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task O_ecra_sabe_quantos_algarismos_tem_o_codigo_e_aprende_os_codigos_antigos()
    {
        var admin = (await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador)).Cliente;
        var (ana, _) = await ComCodigoAsync(admin);
        var anonimo = app.CreateClient();
        async Task<int?> AlgarismosAsync() => (await anonimo.Obter<List<UtilizadorTactil>>("/api/auth/tactil")).Single(u => u.Id == ana).Algarismos;
        Assert.Equal(5, await AlgarismosAsync());

        // Código definido antes desta versão: sem tamanho guardado, até à primeira entrada.
        await using (var db = app.CriarContexto())
        {
            (await db.Users.FindAsync(ana))!.PinTamanho = null;
            await db.SaveChangesAsync();
        }
        Assert.Null(await AlgarismosAsync());
        await app.CreateClient().Post("/api/auth/login-pin", new LoginPin(ana, "25806")).Esperar(HttpStatusCode.OK);
        Assert.Equal(5, await AlgarismosAsync());
    }
}
