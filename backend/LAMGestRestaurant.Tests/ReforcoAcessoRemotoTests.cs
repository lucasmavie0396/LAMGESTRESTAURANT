using System.Net;
using System.Net.Http.Json;
using System.Text;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Infrastructure.Identidade;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LAMGestRestaurant.Tests;

/// <summary>Reforço do acesso remoto: código do telemóvel, «só consulta» e aviso de aparelho novo.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ReforcoAcessoRemotoTests(AplicacaoTeste app)
{
    private const string Url = "/api/configuracoes/acesso-remoto";
    private const string UrlCodigo = "/api/auth/codigo-telemovel";
    private static readonly string Token = Convert.ToBase64String(Encoding.UTF8.GetBytes(
        "{\"a\":\"0123456789abcdef0123456789abcdef\",\"t\":\"11111111-2222-3333-4444-555555555555\",\"s\":\"c2VncmVkby1kZS10ZXN0ZQ==\"}"));

    /// <summary>Valores de referência do RFC 6238 (SHA-1), com 6 algarismos.</summary>
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(2000000000, "279037")]
    public void Codigo_do_telemovel_e_o_das_apps_de_autenticacao(long segundos, string esperado)
    {
        const string segredo = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"; // «12345678901234567890»
        var agora = DateTimeOffset.FromUnixTimeSeconds(segundos);
        var passo = CodigoTelemovel.Passo(agora);
        Assert.Equal(esperado, CodigoTelemovel.Calcular(segredo, passo));
        Assert.Equal(passo, CodigoTelemovel.Verificar(segredo, esperado, agora.AddSeconds(30), 0)); // meio minuto de diferença
        Assert.Null(CodigoTelemovel.Verificar(segredo, esperado, agora.AddSeconds(90), 0)); // já passou
        Assert.Null(CodigoTelemovel.Verificar(segredo, esperado, agora, passo)); // já usado
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/120.0 Mobile Safari/537.36", "Chrome · Android")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0) Chrome/120.0 Safari/537.36 Edg/120.0", "Edge · Windows")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Version/17.0 Mobile Safari/604.1", "Safari · iPhone")]
    [InlineData(null, "Navegador desconhecido")]
    public void Aparelho_descreve_se_pelo_navegador(string? navegador, string esperado) =>
        Assert.Equal(esperado, ServicoEntradaRemota.Descrever(navegador));

    private HttpClient DeFora()
    {
        var c = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Add(PedidoRemoto.CabecalhoIp, "41.220.10.30");
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Linux; Android 14) Chrome/120.0");
        return c;
    }

    private static Task<HttpResponseMessage> EntrarAsync(HttpClient c, string nome, string? codigo = null) =>
        c.PostAsJsonAsync("/api/auth/login", new { nomeUtilizador = nome, palavraPasse = AplicacaoTeste.PalavraPasseTeste, codigo });

    private static async Task RecusadoAsync(Task<HttpResponseMessage> pedido, string texto, bool pedeCodigo)
    {
        var corpo = await (await pedido.Esperar(HttpStatusCode.Forbidden)).Content.ReadAsStringAsync();
        Assert.Contains(texto, corpo);
        Assert.Equal(pedeCodigo, corpo.Contains("\"codigo-telemovel\""));
    }

    private async Task<int> IdAsync(string nome) =>
        await app.ComServicos(async s => (await s.GetRequiredService<UserManager<Utilizador>>().FindByNameAsync(nome))!.Id);

    private async Task ComAcessoRemotoAsync(bool exigirCodigo, Func<HttpClient, Task> teste)
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        try
        {
            await admin.Put(Url, new GuardarAcessoRemoto(true, "teste.lamgest.co.mz", Token, ExigirCodigo: exigirCodigo)).Esperar(HttpStatusCode.OK);
            await teste(admin);
        }
        finally
        {
            await admin.Put(Url, new GuardarAcessoRemoto(false, "teste.lamgest.co.mz", null, ExigirCodigo: false));
        }
    }

    [Fact]
    public Task De_fora_pede_o_codigo_do_telemovel_e_cada_codigo_serve_uma_vez() => ComAcessoRemotoAsync(true, async admin =>
    {
        var (local, nome) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var id = await IdAsync(nome);
        var fora = DeFora();

        // Sem o código activo não entra; e a activação só se faz dentro do restaurante.
        await RecusadoAsync(EntrarAsync(fora, nome), "dentro do restaurante", false);

        await local.Post($"{UrlCodigo}/iniciar", new ConfirmarPalavraPasse("errada")).Esperar(HttpStatusCode.UnprocessableEntity);
        await local.Post($"{UrlCodigo}/confirmar", new ConfirmarCodigoTelemovel("123456")).Esperar(HttpStatusCode.UnprocessableEntity); // por iniciar
        var novo = await (await local.Post($"{UrlCodigo}/iniciar", new ConfirmarPalavraPasse(AplicacaoTeste.PalavraPasseTeste)).Esperar(HttpStatusCode.OK)).Ler<CodigoTelemovelNovo>();
        Assert.StartsWith("<svg", novo.Svg);
        Assert.False((await local.Obter<EstadoCodigoTelemovel>(UrlCodigo)).Activo); // só vale depois de confirmado
        string Codigo(int mais = 0) => CodigoTelemovel.Calcular(novo.Segredo, CodigoTelemovel.Passo(DateTimeOffset.UtcNow) + mais);
        await local.Post($"{UrlCodigo}/confirmar", new ConfirmarCodigoTelemovel("abc")).Esperar(HttpStatusCode.UnprocessableEntity);
        var reserva = (await (await local.Post($"{UrlCodigo}/confirmar", new ConfirmarCodigoTelemovel(Codigo())).Esperar(HttpStatusCode.OK)).Ler<CodigosDeReserva>()).Codigos;
        Assert.Equal(8, reserva.Distinct().Count());
        await using (var db = app.CriarContexto())
        {
            var r = await db.UtilizadoresRemotos.SingleAsync(x => x.UtilizadorId == id);
            Assert.DoesNotContain(novo.Segredo, r.SegredoCifrado); // cifrado
            Assert.DoesNotContain(reserva[0].Replace("-", ""), r.CodigosReserva); // só o hash
        }

        // Dentro do restaurante continua a entrar só com a palavra-passe.
        await EntrarAsync(app.CreateClient(), nome).Esperar(HttpStatusCode.OK);

        // De fora: sem código pede-o; errado recusa; certo entra uma vez.
        await RecusadoAsync(EntrarAsync(fora, nome), "app do telemóvel", true);
        await fora.GetAsync("/api/auth/me").Esperar(HttpStatusCode.Unauthorized);
        await RecusadoAsync(EntrarAsync(fora, nome, "12"), "errado", true);
        await using (var db = app.CriarContexto()) // o código usado na confirmação ficou gasto: liberta o intervalo actual
            await db.UtilizadoresRemotos.Where(x => x.UtilizadorId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.UltimoPasso, 0));
        var usado = Codigo();
        Assert.True((await (await EntrarAsync(fora, nome, usado).Esperar(HttpStatusCode.OK)).Ler<SessaoUtilizador>()).Remoto);
        await RecusadoAsync(EntrarAsync(DeFora(), nome, usado), "já usado", true);

        // Código de reserva: aceita-se como estiver escrito e serve uma vez.
        await EntrarAsync(DeFora(), nome, reserva[0].ToLowerInvariant()).Esperar(HttpStatusCode.OK);
        await RecusadoAsync(EntrarAsync(DeFora(), nome, reserva[0]), "já usado", true);
        Assert.Equal(7, (await local.Obter<EstadoCodigoTelemovel>(UrlCodigo)).CodigosReserva);

        // De fora não se activa, não se retira nem se dispensa o código.
        await fora.GetAsync(UrlCodigo).Esperar(HttpStatusCode.Forbidden);
        await fora.Post($"{UrlCodigo}/desactivar", new ConfirmarPalavraPasse(AplicacaoTeste.PalavraPasseTeste)).Esperar(HttpStatusCode.Forbidden);
        await fora.PostAsync($"/api/utilizadores/{id}/retirar-codigo-telemovel", null).Esperar(HttpStatusCode.Forbidden);
        await fora.Put(Url, new GuardarAcessoRemoto(true, "teste.lamgest.co.mz", null, ExigirCodigo: false)).Esperar(HttpStatusCode.Forbidden);

        // Experimentar códigos bloqueia a conta, mesmo com a palavra-passe certa pelo meio (já houve 1 errado depois da última entrada).
        for (var i = 0; i < 3; i++)
            await EntrarAsync(DeFora(), nome, "000").Esperar(HttpStatusCode.Forbidden);
        await EntrarAsync(DeFora(), nome).Esperar(HttpStatusCode.Forbidden);
        await EntrarAsync(DeFora(), nome, "000").Esperar(HttpStatusCode.Locked);
        await EntrarAsync(DeFora(), nome, reserva[1]).Esperar(HttpStatusCode.Locked);

        // Telemóvel perdido: o administrador retira o código.
        Assert.True((await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{id}")).CodigoTelemovel);
        await admin.PostAsync($"/api/utilizadores/{id}/retirar-codigo-telemovel", null).Esperar(HttpStatusCode.NoContent);
        Assert.False((await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{id}")).CodigoTelemovel);
        await using (var db = app.CriarContexto())
            foreach (var accao in new[] { "codigo-telemovel.activar", "codigo-telemovel.reserva-usada", "codigo-telemovel.retirar" })
                Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == accao && a.EntidadeId == id.ToString()), accao);
    });

    [Fact]
    public Task So_consulta_ve_mas_nao_grava_de_fora_e_no_restaurante_fica_igual() => ComAcessoRemotoAsync(false, async admin =>
    {
        var nome = await app.CriarUtilizadorAsync(PerfisPadrao.Administrador);
        var id = await IdAsync(nome);
        await admin.Put($"/api/utilizadores/{id}", new EditarUtilizador("Dono", [PerfisPadrao.Administrador], null, true)).Esperar(HttpStatusCode.OK);
        await admin.Put($"/api/utilizadores/{id}", new EditarUtilizador("Dono", [PerfisPadrao.Administrador])).Esperar(HttpStatusCode.OK); // sem indicar: mantém
        Assert.True((await admin.Obter<UtilizadorResumo>($"/api/utilizadores/{id}")).SoConsultaRemoto);

        var fora = DeFora();
        var sessao = await (await EntrarAsync(fora, nome).Esperar(HttpStatusCode.OK)).Ler<SessaoUtilizador>();
        Assert.True(sessao.SoConsulta);
        Assert.Contains(Permissoes.RelatoriosFinanceiros, sessao.Permissoes);
        Assert.All(sessao.Permissoes, p => Assert.Contains(p, Permissoes.DeConsulta));
        await fora.GetAsync("/api/produtos").Esperar(HttpStatusCode.OK);
        var recusa = await fora.PostAsJsonAsync("/api/categorias", new { nome = "Não grava" }).Esperar(HttpStatusCode.Forbidden);
        Assert.Contains("só pode consultar", await recusa.Content.ReadAsStringAsync());
        await fora.PostAsync("/api/auth/logout", null).Esperar(HttpStatusCode.NoContent);

        // No restaurante, o mesmo utilizador tem todas as permissões.
        var local = await (await EntrarAsync(app.CreateClient(), nome).Esperar(HttpStatusCode.OK)).Ler<SessaoUtilizador>();
        Assert.False(local.SoConsulta);
        Assert.Contains(Permissoes.PosUsar, local.Permissoes);
    });

    [Fact]
    public Task Aparelho_novo_avisa_uma_vez_e_pode_ser_reconhecido_ou_expulso() => ComAcessoRemotoAsync(false, async admin =>
    {
        var nome = await app.CriarUtilizadorAsync(PerfisPadrao.Administrador);
        var id = await IdAsync(nome);
        async Task<List<AparelhoRemotoDto>> Aparelhos(bool novos = false) =>
            [.. (await admin.Obter<List<AparelhoRemotoDto>>($"{Url}/aparelhos?novos={novos}")).Where(a => a.UtilizadorId == id)];

        var telemovel = DeFora();
        await EntrarAsync(telemovel, nome).Esperar(HttpStatusCode.OK);
        await EntrarAsync(telemovel, nome).Esperar(HttpStatusCode.OK); // o mesmo navegador: não avisa outra vez
        var a = Assert.Single(await Aparelhos(true));
        Assert.Equal(("Chrome · Android", "41.220.10.30", true), (a.Descricao, a.EnderecoIp, a.Novo));

        await admin.PostAsync($"{Url}/aparelhos/{a.Id}/reconhecer", null).Esperar(HttpStatusCode.NoContent);
        Assert.Empty(await Aparelhos(true));
        Assert.False(Assert.Single(await Aparelhos()).Novo);

        await EntrarAsync(DeFora(), nome).Esperar(HttpStatusCode.OK); // outro navegador
        var outro = Assert.Single(await Aparelhos(true));
        async Task<string?> Selo() => await app.ComServicos(async s => (await s.GetRequiredService<UserManager<Utilizador>>().FindByNameAsync(nome))!.SecurityStamp);
        var antes = await Selo();
        await admin.PostAsync($"{Url}/aparelhos/{outro.Id}/expulsar", null).Esperar(HttpStatusCode.NoContent);
        Assert.NotEqual(antes, await Selo()); // termina as sessões abertas
        Assert.Single(await Aparelhos());

        await using var db = app.CriarContexto();
        Assert.Equal(2, await db.RegistosAuditoria.CountAsync(x => x.Accao == "login.aparelho-novo" && x.EntidadeId == id.ToString()));
        await (await app.ClienteComPermissoesAsync(Permissoes.RelatoriosVendas)).GetAsync($"{Url}/aparelhos").Esperar(HttpStatusCode.Forbidden);
    });
}
