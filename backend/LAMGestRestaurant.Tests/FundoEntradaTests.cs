using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http.Headers;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Imagens;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Foto de fundo do ecrã de entrada: carregada em tamanho grande, escolhida nas configurações e lida sem sessão.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class FundoEntradaTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Foto_de_fundo_e_servida_sem_sessao_so_a_escolhida()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
            return;
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var anonimo = app.CreateClient();
        var guardar = (string valor) => admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.FundoEntrada] = valor }));
        try
        {
            // Sem foto: o ecrã de entrada fica com o fundo de sempre.
            await guardar("").Esperar(HttpStatusCode.OK);
            Assert.Null((await (await anonimo.GetAsync("/api/entrada/aparencia").Esperar(HttpStatusCode.OK)).Ler<AparenciaEntrada>()).Fundo);

            // Para o fundo, a imagem fica com até 1920 píxeis (as dos produtos ficam com 640).
            var fundo = await (await admin.PostAsync("/api/imagens/carregar?uso=fundo", Formulario(Png(3000, 2000))).Esperar(HttpStatusCode.OK)).Ler<ImagemGuardada>();
            Assert.Equal((1920, 1280), (fundo.Largura, fundo.Altura));
            var produto = await (await admin.PostAsync("/api/imagens/carregar", Formulario(Png(3000, 2000))).Esperar(HttpStatusCode.OK)).Ler<ImagemGuardada>();
            Assert.Equal(ServicoImagens.LadoMaximo, produto.Largura);

            await guardar("https://exemplo.com/foto.jpg").Esperar(HttpStatusCode.UnprocessableEntity);
            await guardar(fundo.Url).Esperar(HttpStatusCode.OK);

            var aparencia = await (await anonimo.GetAsync("/api/entrada/aparencia").Esperar(HttpStatusCode.OK)).Ler<AparenciaEntrada>();
            Assert.Equal(fundo.Url.Replace("/api/imagens/", "/api/entrada/fundo/"), aparencia.Fundo);
            var resposta = await anonimo.GetAsync(aparencia.Fundo).Esperar(HttpStatusCode.OK);
            Assert.Equal("image/jpeg", resposta.Content.Headers.ContentType?.MediaType);
            using (var lida = Image.FromStream(new MemoryStream(await resposta.Content.ReadAsByteArrayAsync())))
                Assert.Equal((1920, 1280), (lida.Width, lida.Height));

            // Só a foto escolhida sai sem sessão: as outras imagens continuam a pedir sessão.
            Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync(produto.Url.Replace("/api/imagens/", "/api/entrada/fundo/"))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync(produto.Url)).StatusCode);

            // Retirada a foto, o endereço antigo deixa de responder.
            await guardar("").Esperar(HttpStatusCode.OK);
            Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync(aparencia.Fundo)).StatusCode);

            // Carregar para o fundo exige a permissão das configurações.
            var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
            Assert.Equal(HttpStatusCode.Forbidden, (await garcom.PostAsync("/api/imagens/carregar?uso=fundo", Formulario(Png(100, 100)))).StatusCode);
        }
        finally
        {
            await guardar("");
        }
    }

    private static byte[] Png(int largura, int altura)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
            return [];
        using var bmp = new Bitmap(largura, altura);
        using (var g = Graphics.FromImage(bmp))
            g.Clear(Color.SeaGreen);
        using var m = new MemoryStream();
        bmp.Save(m, ImageFormat.Png);
        return m.ToArray();
    }

    private static MultipartFormDataContent Formulario(byte[] dados)
    {
        var ficheiro = new ByteArrayContent(dados);
        ficheiro.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { ficheiro, "ficheiro", "fundo.png" } };
    }
}
