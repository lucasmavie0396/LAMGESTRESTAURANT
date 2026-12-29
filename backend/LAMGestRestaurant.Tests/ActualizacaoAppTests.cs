using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Actualização da app dos tablets a partir do servidor: versão lida da APK, pedido da gestão e resposta de cada tablet.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ActualizacaoAppTests(AplicacaoTeste app)
{
    private const string Postos = "/api/configuracoes/postos";
    private const string VersaoApp = "/api/tablets/aparelho/app";

    /// <summary>APK mínima: um zip com o ficheiro da versão (ou sem ele, como as antigas).</summary>
    private static void GravarApk(string ficheiro, string? json)
    {
        File.Delete(ficheiro);
        using var zip = ZipFile.Open(ficheiro, ZipArchiveMode.Create);
        using (var m = new StreamWriter(zip.CreateEntry("AndroidManifest.xml").Open()))
            m.Write("x");
        if (json is null)
            return;
        using var v = new StreamWriter(zip.CreateEntry("assets/lamgest-app.json").Open());
        v.Write(json);
    }

    [Theory]
    [InlineData("1.0.9", "1.0.10", true)] // número a número, não por ordem alfabética
    [InlineData("1.0.10", "1.0.10", false)]
    [InlineData("1.0.11", "1.0.10", false)]
    [InlineData(null, "1.0.10", false)]
    [InlineData("teste", "1.0.10", false)]
    [InlineData("1.0.9", null, false)]
    public void Compara_as_versoes(string? tablet, string? servidor, bool esperado) =>
        Assert.Equal(esperado, ServicoActualizacaoApp.Desactualizada(tablet, servidor));

    [Fact]
    public async Task Pede_se_no_servidor_o_tablet_recebe_e_o_pedido_acaba_quando_chega_a_versao_nova()
    {
        var ficheiro = Path.Combine(Path.GetTempPath(), $"lamgest-venda-{Guid.NewGuid():N}.apk");
        var c = await CenarioVenda.CriarAsync(app);
        var posto = c.Sessao.TerminalId;
        await using var servidor = app.WithWebHostBuilder(b => b.UseSetting("AppVenda:Ficheiro", ficheiro));
        var gestor = servidor.CreateClient();
        var nome = await app.CriarUtilizadorAsync(PerfisPadrao.Administrador);
        await gestor.Post("/api/auth/login", new { nomeUtilizador = nome, palavraPasse = AplicacaoTeste.PalavraPasseTeste }).Esperar(HttpStatusCode.OK);
        var codigo = (await (await gestor.Post($"{Postos}/{posto}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>()).Codigo;
        async Task<(int Id, HttpClient Cliente)> Tablet(string n)
        {
            var p = await (await servidor.CreateClient().Post("/api/tablets/emparelhar", new Emparelhar(codigo, n, "Sunmi V2s", "1.0.9")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            var cliente = servidor.CreateClient();
            cliente.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, p.Token);
            return (p.AparelhoId!.Value, cliente);
        }
        async Task<VersaoAppVenda?> Dizer(HttpClient t, string versao, bool chaveFixa, string? erro = null) =>
            (await (await t.Post(VersaoApp, new VersaoAppAparelho(versao, chaveFixa, erro)).Esperar(HttpStatusCode.OK)).Ler<RespostaVersaoApp>()).Actualizacao;
        async Task<AparelhoDto> Ver(int id) => Assert.Single(await gestor.Obter<List<AparelhoDto>>($"{Postos}/aparelhos"), a => a.Id == id);
        try
        {
            var (novo, tablet) = await Tablet("Tablet Sala");
            var (antigo, tabletAntigo) = await Tablet("Tablet Bar");
            await servidor.CreateClient().Post(VersaoApp, new VersaoAppAparelho("1.0.9", true)).Esperar(HttpStatusCode.BadRequest); // sem token

            // APK que não diz a versão (antiga) ou com chave provisória: não se envia aos tablets.
            GravarApk(ficheiro, null);
            Assert.Null((await gestor.Obter<AppVendaServidor>($"{Postos}/app-venda")).Versao);
            await gestor.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp(null)).Esperar(HttpStatusCode.UnprocessableEntity);
            GravarApk(ficheiro, """{"versao":"1.0.10","codigo":10,"chaveFixa":false}""");
            var recusa = await gestor.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp(null)).Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Contains("chave provisória", await recusa.Content.ReadAsStringAsync());

            GravarApk(ficheiro, """{"versao":"1.0.10","codigo":10,"chaveFixa":true}""");
            var info = await gestor.Obter<AppVendaServidor>($"{Postos}/app-venda");
            Assert.Equal(("1.0.10", true), (info.Versao, info.ChaveFixa));

            // O tablet diz a versão; enquanto ninguém pedir, nada se instala.
            Assert.Null(await Dizer(tablet, "1.0.9", true));
            Assert.Null(await Dizer(tabletAntigo, "1.0.9", false));
            Assert.Equal((true, "1.0.9"), ((await Ver(novo)).AppActualizavel, (await Ver(novo)).VersaoApp));

            // «Actualizar todos» só apanha os que se podem actualizar daqui.
            Assert.Equal(1, await (await gestor.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp([novo, antigo])).Esperar(HttpStatusCode.OK)).Ler<int>());
            Assert.NotNull((await Ver(novo)).ActualizarPedidoEmUtc);
            Assert.Null((await Ver(antigo)).ActualizarPedidoEmUtc);
            Assert.Null(await Dizer(tabletAntigo, "1.0.9", false));
            await gestor.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp([antigo])).Esperar(HttpStatusCode.UnprocessableEntity);

            var pedido = await Dizer(tablet, "1.0.9", true);
            Assert.Equal(("1.0.10", 10, new FileInfo(ficheiro).Length), (pedido!.Versao, pedido.Codigo, pedido.Tamanho));
            var descarga = await tablet.GetByteArrayAsync(AppVenda.Rota);
            Assert.Equal(pedido.Sha256, Convert.ToHexStringLower(SHA256.HashData(descarga)));

            // Falhou no tablet: a gestão vê porquê e o pedido continua. Desistir retira-o.
            Assert.NotNull(await Dizer(tablet, "1.0.9", true, "Sem espaço no aparelho."));
            Assert.Equal("Sem espaço no aparelho.", (await Ver(novo)).ActualizarErro);
            await gestor.Post($"{Postos}/aparelhos/{novo}/cancelar-actualizacao", new { }).Esperar(HttpStatusCode.NoContent);
            Assert.Null(await Dizer(tablet, "1.0.9", true));

            // Pedido de novo e instalado: aparece com a versão nova e o pedido acaba.
            await gestor.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp([novo])).Esperar(HttpStatusCode.OK);
            Assert.Null(await Dizer(tablet, "1.0.10", true));
            var feito = await Ver(novo);
            Assert.Equal(("1.0.10", null, null), (feito.VersaoApp, feito.ActualizarPedidoEmUtc, feito.ActualizarErro));

            // Só a gestão pede; fica na auditoria.
            var (caixa, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
            await caixa.Post($"{Postos}/aparelhos/actualizar-app", new PedirActualizacaoApp(null)).Esperar(HttpStatusCode.Forbidden);
            await using var db = app.CriarContexto();
            var accoes = await db.RegistosAuditoria.Where(r => r.Entidade == "Aparelho" && r.EntidadeId == novo.ToString()).Select(r => r.Accao).ToListAsync();
            Assert.Superset(new HashSet<string> { "aparelho.actualizar-app", "aparelho.cancelar-actualizacao", "aparelho.versao-app" }, accoes.ToHashSet());
        }
        finally
        {
            foreach (var a in (await gestor.Obter<List<AparelhoDto>>($"{Postos}/aparelhos")).Where(a => a.TerminalId == posto))
                await gestor.Post($"{Postos}/aparelhos/{a.Id}/remover", new { });
            await gestor.Post($"{Postos}/{posto}/tablets", new DefinirTablets(false));
            File.Delete(ficheiro);
        }
    }
}
