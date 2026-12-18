using System;
using System.Threading.Tasks;
using LAMGestRestaurant.Configurar.Motor;
using LAMGestRestaurant.Testes;
using Xunit;

namespace LAMGestRestaurant.Configurar.Tests;

/// <summary>Mudar um posto para um servidor «só HTTPS» em que este computador ainda não confia.</summary>
public class PostoSoHttpsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Testar_encontra_o_posto(bool soHttps)
    {
        using var s = new ServidorCifradoFalso(soHttps);
        Assert.Equal("Caixa Bar", await ConfiguracaoPosto.TestarAsync("localhost", s.Porta, 7));
        var erro = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfiguracaoPosto.TestarAsync("localhost", s.Porta, 8));
        Assert.Contains("não está registado", erro.Message);
    }

    [Theory]
    [InlineData("outro-servidor", false)]
    [InlineData("localhost", true)]
    public async Task Certificado_que_nao_serve_e_recusado_com_explicacao(string nome, bool outraAutoridade)
    {
        using var s = new ServidorCifradoFalso(soHttps: true, nome, outraAutoridade);
        var erro = await Assert.ThrowsAsync<InvalidOperationException>(() => ConfiguracaoPosto.TestarAsync("localhost", s.Porta, 7));
        Assert.Contains("só aceita ligações cifradas", erro.Message);
    }
}
