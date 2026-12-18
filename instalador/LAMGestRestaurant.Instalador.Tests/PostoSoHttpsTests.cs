using LAMGestRestaurant.Instalador.Motor;
using LAMGestRestaurant.Testes;

namespace LAMGestRestaurant.Instalador.Tests;

/// <summary>Posto novo num servidor «só HTTPS»: o computador ainda não confia na autoridade local do servidor.</summary>
public class PostoSoHttpsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Le_o_certificado_e_so_depois_pergunta_pelo_posto(bool soHttps)
    {
        using var s = new ServidorCifradoFalso(soHttps);
        Assert.Equal("Servidor LAMGest a funcionar.", await InstalacaoPosto.TestarServidorAsync("localhost", s.Porta));
        var (https, linha) = await InstalacaoPosto.VerificarHttpsAsync("localhost", s.Porta);
        Assert.StartsWith("✔", linha);
        Assert.Equal(soHttps, https!.SoHttps);
        Assert.Equal("Caixa Bar", (await InstalacaoPosto.ObterPostoAsync("localhost", s.Porta, 7, https))?.Nome);
        Assert.Null(await InstalacaoPosto.ObterPostoAsync("localhost", s.Porta, 8, https));
    }

    [Theory]
    [InlineData("outro-servidor", false)]
    [InlineData("localhost", true)]
    public async Task Certificado_que_nao_serve_para_o_so_https_com_explicacao_e_no_outro_fica_em_http(string nome, bool outraAutoridade)
    {
        using (var s = new ServidorCifradoFalso(soHttps: true, nome, outraAutoridade))
            Assert.Contains("só aceita ligações cifradas", (await Assert.ThrowsAsync<InvalidOperationException>(() => InstalacaoPosto.VerificarHttpsAsync("localhost", s.Porta))).Message);

        using var comHttp = new ServidorCifradoFalso(soHttps: false, nome, outraAutoridade);
        var (https, linha) = await InstalacaoPosto.VerificarHttpsAsync("localhost", comHttp.Porta);
        Assert.Null(https);
        Assert.Contains("O posto fica em HTTP", linha);
        Assert.Equal("Caixa Bar", (await InstalacaoPosto.ObterPostoAsync("localhost", comHttp.Porta, 7))?.Nome);
    }
}
