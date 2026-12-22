using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Infrastructure.Identidade;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LAMGestRestaurant.Tests;

/// <summary>«Recuperar administrador» com o código de instalação, só no próprio servidor.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RecuperacaoAdministradorTests(AplicacaoTeste app)
{
    private const string Url = "/api/auth/recuperar";
    private const string Nova = "recuperada456";
    private static string Certo => AplicacaoTeste.CodigoInstalacaoTeste;

    private HttpClient De(string? ip)
    {
        var c = app.CreateClient();
        if (ip is not null)
            c.DefaultRequestHeaders.Add(EnderecoTeste.Cabecalho, ip);
        return c;
    }

    private Task<int> IdAsync(string nome) => app.ComServicos(async s => (await s.GetRequiredService<UserManager<Utilizador>>().FindByNameAsync(nome))!.Id);

    [Fact]
    public void Codigo_e_o_do_instalador()
    {
        var instalador = File.ReadAllText(Path.Combine(AplicacaoTeste.RaizRepositorio, "instalador", "LAMGestRestaurant.Instalador", "Motor", "CodigoInstalacao.cs"));
        Assert.Contains($"\"{CodigoInstalacao.SalBase64}\"", instalador);
        Assert.Contains($"\"{CodigoInstalacao.DerivadoBase64}\"", instalador);
        Assert.Contains("200_000", instalador);
        var real = new CodigoInstalacao();
        Assert.False(real.Valido(null));
        Assert.False(real.Valido(""));
        Assert.False(real.Valido("codigo-errado"));
    }

    [Fact]
    public async Task Recupera_o_administrador_bloqueado_e_desactivado_e_avisa()
    {
        var nome = await app.CriarUtilizadorAsync(PerfisPadrao.Administrador);
        var id = await IdAsync(nome);
        string? carimbo;
        await using (var db = app.CriarContexto())
        {
            carimbo = await db.Users.Where(u => u.Id == id).Select(u => u.SecurityStamp).SingleAsync();
            await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Activo, false).SetProperty(u => u.LockoutEnd, DateTimeOffset.UtcNow.AddHours(1)));
        }

        var servidor = De("127.0.0.1");
        var lista = await (await servidor.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.OK)).Ler<List<AdministradorRecuperavel>>();
        Assert.False(Assert.Single(lista, a => a.Id == id).Activo);

        // As regras da palavra-passe são as de sempre.
        await servidor.Post(Url, new RecuperarAdministrador(Certo, id, "abc")).Esperar(HttpStatusCode.UnprocessableEntity);
        await servidor.Post(Url, new RecuperarAdministrador(Certo, id, Nova)).Esperar(HttpStatusCode.NoContent);

        await app.CreateClient().Post("/api/auth/login", new PedidoLogin(nome, AplicacaoTeste.PalavraPasseTeste)).Esperar(HttpStatusCode.Unauthorized);
        var admin = app.CreateClient();
        var sessao = await (await admin.Post("/api/auth/login", new PedidoLogin(nome, Nova)).Esperar(HttpStatusCode.OK)).Ler<SessaoUtilizador>();
        Assert.False(sessao.DeveAlterarPalavraPasse);

        var avisos = await admin.Obter<List<RecuperacaoFeita>>($"{Url}/recentes");
        Assert.True(avisos.Count > 0 && avisos[0].Utilizador == "Teste" && avisos[0].DataUtc > DateTime.UtcNow.AddMinutes(-5));
        await using var leitura = app.CriarContexto();
        // Carimbo novo: as sessões abertas antes terminam na revalidação seguinte (1 minuto).
        Assert.NotEqual(carimbo, await leitura.Users.Where(u => u.Id == id).Select(u => u.SecurityStamp).SingleAsync());
        var registo = await leitura.RegistosAuditoria.SingleAsync(r => r.Accao == ServicoRecuperacao.AccaoRecuperar && r.EntidadeId == id.ToString());
        Assert.Contains(nome, registo.Detalhes);
        Assert.DoesNotContain(Nova, registo.Detalhes);
        Assert.Equal("127.0.0.1", registo.EnderecoIp);
    }

    [Fact]
    public async Task So_recupera_administradores()
    {
        var id = await IdAsync(await app.CriarUtilizadorAsync(PerfisPadrao.Gerente));
        var servidor = De("::1");
        var lista = await (await servidor.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.OK)).Ler<List<AdministradorRecuperavel>>();
        Assert.DoesNotContain(lista, a => a.Id == id);
        await servidor.Post(Url, new RecuperarAdministrador(Certo, id, Nova)).Esperar(HttpStatusCode.UnprocessableEntity);
        // O aviso é só para quem gere utilizadores.
        await servidor.GetAsync($"{Url}/recentes").Esperar(HttpStatusCode.Unauthorized);
        await (await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa)).Cliente.GetAsync($"{Url}/recentes").Esperar(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData(EnderecoTeste.IpServidor, true)] // o próprio servidor, aberto pelo endereço de rede
    [InlineData("192.168.1.55", false)]
    [InlineData(null, false)]
    public async Task So_no_computador_do_servidor(string? ip, bool permitido)
    {
        var c = De(ip);
        var estado = await c.Obter<Dictionary<string, bool>>(Url);
        Assert.Equal(permitido, estado["disponivel"]);
        await c.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(permitido ? HttpStatusCode.OK : HttpStatusCode.Forbidden);
        if (!permitido)
        {
            var id = await IdAsync(await app.CriarUtilizadorAsync(PerfisPadrao.Administrador));
            await c.Post(Url, new RecuperarAdministrador(Certo, id, Nova)).Esperar(HttpStatusCode.Forbidden);
        }
    }

    /// <summary>O túnel e outros intermediários também se ligam a partir desta máquina: não contam como estar no servidor.</summary>
    [Theory]
    [InlineData(PedidoRemoto.CabecalhoIp)]
    [InlineData("X-Forwarded-For")]
    [InlineData("Forwarded")]
    public async Task Pelo_link_externo_ou_por_um_intermediario_e_recusado(string cabecalho)
    {
        var c = De("127.0.0.1");
        c.DefaultRequestHeaders.Add(cabecalho, "41.220.10.30");
        await c.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.Forbidden);
        Assert.True(Api.Seguranca.AcessoRemotoHttp.Bloqueado(Url));
    }

    [Fact]
    public async Task Cinco_codigos_errados_bloqueiam_quinze_minutos_mesmo_com_o_certo()
    {
        var servidor = De("127.0.0.1");
        await servidor.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.OK); // recomeça a contagem
        try
        {
            // Em simultâneo: nenhum passa à frente da contagem.
            var respostas = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
                await (await servidor.Post($"{Url}/codigo", new CodigoRecuperacao("errado")).Esperar(HttpStatusCode.Forbidden)).Content.ReadAsStringAsync()));
            Assert.Equal(4, respostas.Count(r => r.Contains("Código de instalação errado")));
            Assert.Equal(4, respostas.Count(r => r.Contains("daqui a 15 min")));

            await servidor.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.Forbidden);
            var id = await IdAsync(await app.CriarUtilizadorAsync(PerfisPadrao.Administrador));
            await servidor.Post(Url, new RecuperarAdministrador(Certo, id, Nova)).Esperar(HttpStatusCode.Forbidden);

            // Passados os 15 minutos volta a aceitar.
            await RecuarErrosAsync();
            await servidor.Post($"{Url}/codigo", new CodigoRecuperacao(Certo)).Esperar(HttpStatusCode.OK);
        }
        finally
        {
            await RecuarErrosAsync(); // não deixa os outros testes bloqueados
        }
    }

    private async Task RecuarErrosAsync()
    {
        await using var db = app.CriarContexto();
        await db.RegistosAuditoria.Where(r => r.Accao == ServicoRecuperacao.AccaoErrado)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DataUtc, r => r.DataUtc.AddMinutes(-16)));
    }
}
