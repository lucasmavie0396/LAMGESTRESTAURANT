using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Cartoes;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Infrastructure.Impressao;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Talões encostados à esquerda da área imprimível, corte do papel no fim e gaveta do dinheiro nos pagamentos.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ImpressoraComandosTests(AplicacaoTeste app)
{
    private const string Impressoras = "/api/configuracoes/impressoras";

    private sealed class Medidor : IMedidorTexto
    {
        public double Largura(string texto, EstiloTexto estilo) => texto.Length * 1.5;
        public double Altura(EstiloTexto estilo) => 3;
    }

    [Theory]
    [InlineData(80, 72)]
    [InlineData(58, 48)]
    public void Talao_desenhado_na_area_imprimivel_comeca_encostado_a_esquerda(int papel, double imprimivel)
    {
        var documento = new DocumentoImpressao("Teste", [new LinhaImpressao("Frango", "450,00 MT"), LinhaImpressao.Traco]);
        var antes = Assert.Single(Disposicao.Dispor(documento, papel, null, new Medidor()));
        var agora = Assert.Single(Disposicao.Dispor(documento, papel, null, new Medidor(), imprimivel));
        Assert.Equal((double)papel, antes.Largura);
        Assert.Equal(imprimivel, agora.Largura);
        var texto = agora.Operacoes.OfType<OpTexto>().First(t => t.Texto == "Frango");
        Assert.Equal(Disposicao.MargemImpressora, texto.X);
        Assert.True(texto.X < antes.Operacoes.OfType<OpTexto>().First(t => t.Texto == "Frango").X);
        Assert.Equal(imprimivel - Disposicao.MargemImpressora, agora.Operacoes.OfType<OpLinha>().Single().X2, 3);
        Assert.Equal(papel <= 58 ? 48 : 72, ImpressaoWindows.ImprimivelPadrao(papel));
    }

    [Theory]
    [InlineData(80, 5)]
    [InlineData(58, 6)]
    public void Talao_na_largura_do_papel_fica_dentro_da_area_que_a_termica_imprime(int papel, double margem)
    {
        // PDF e pré-visualização: o papel inteiro, mas o texto só na parte central que a cabeça imprime (72/48 mm) e com folga.
        var documento = new DocumentoImpressao("Teste", [
            new LinhaImpressao("Restaurante com um nome muito comprido para ver se quebra a linha", null, Alinhamento.Centro),
            new LinhaImpressao("Frango grelhado com batata frita e salada da casa", "12 450,00 MT"), LinhaImpressao.Traco,
            LinhaImpressao.Tabela(["Produto", "Qtd.", "Preço", "Total"], cabecalho: true), LinhaImpressao.Tabela(["Coca-Cola 330 ml", "2", "75,00", "150,00"])]);
        var pagina = Assert.Single(Disposicao.Dispor(documento, papel, null, new Medidor()));
        Assert.Equal(margem, Disposicao.MargemTalao(papel));
        Assert.Equal((double)papel, pagina.Largura);
        foreach (var t in pagina.Operacoes.OfType<OpTexto>())
        {
            Assert.True(t.X >= margem - 0.001, $"«{t.Texto}» começa em {t.X} mm");
            Assert.True(t.X + t.Largura <= papel - margem + 0.001, $"«{t.Texto}» acaba em {t.X + t.Largura} mm");
        }
        foreach (var l in pagina.Operacoes.OfType<OpLinha>())
            Assert.True(l.X1 >= margem - 0.001 && l.X2 <= papel - margem + 0.001);
    }

    [Fact]
    public void Quebra_de_pagina_comeca_nova_folha_A4_e_e_ignorada_no_talao()
    {
        var documento = new DocumentoImpressao("Folha", [new LinhaImpressao("Bebidas"), new LinhaImpressao("Carnes", QuebraPagina: true), new LinhaImpressao("Frango")]);
        var a4 = Disposicao.Dispor(documento, 210, null, new Medidor());
        Assert.Equal(2, a4.Count);
        Assert.Contains(a4[1].Operacoes.OfType<OpTexto>(), t => t.Texto == "Carnes");
        Assert.DoesNotContain(a4[0].Operacoes.OfType<OpTexto>(), t => t.Texto == "Carnes");
        Assert.Single(Disposicao.Dispor(documento, 80, null, new Medidor()));
    }

    [Fact]
    public async Task Talao_corta_o_papel_e_cada_pagamento_abre_a_gaveta_da_impressora_de_pagamentos()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var terminal = c.Sessao.TerminalId;
        var caixa = await (await c.Gerente.Post(Impressoras, new GuardarImpressora(Unico("Pagamentos "), FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, terminal,
            AbrirGaveta: true)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        Assert.True(caixa.CortarPapel && caixa.AbrirGaveta);
        try
        {
            var gavetasAntes = app.Impressoras.Gavetas(ImpressorasTeste.Caixa);
            // Pagamento parcial e depois o resto: cada um abre a gaveta; o recibo final sai com corte do papel.
            var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
            await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", 100m).Esperar(HttpStatusCode.Created);
            pedido = await (await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", pedido.Total - 100m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            var recibo = Assert.Single(await app.Impressoras.EsperarAsync(pedido.ReciboNumero!));
            Assert.True(recibo.Documento.Cortar);
            Assert.False(recibo.Documento.AbrirGaveta);
            await Esperar(() => app.Impressoras.Gavetas(ImpressorasTeste.Caixa) >= gavetasAntes + 2);

            // Botão «Abrir gaveta» do POS: fica na auditoria.
            await c.Gerente.Post("/api/caixa/gaveta", new AbrirGavetaTerminal(terminal)).Esperar(HttpStatusCode.Accepted);
            await Esperar(() => app.Impressoras.Gavetas(ImpressorasTeste.Caixa) >= gavetasAntes + 3);
            await using (var db = app.CriarContexto())
                Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "caixa.abrir-gaveta" && r.EntidadeId == terminal.ToString()));
            await (await app.ClienteComPermissoesAsync(Permissoes.CozinhaVer)).Post("/api/caixa/gaveta", new AbrirGavetaTerminal(terminal)).Esperar(HttpStatusCode.Forbidden);

            // Carregar um Cartão Evento é dinheiro recebido: também abre a gaveta.
            await c.Gerente.PostComChave("/api/cartoes", CenarioVenda.Chave(), new RegistarCartao(null, null, 50m, c.Metodos["DINHEIRO"])).Esperar(HttpStatusCode.Created);
            await Esperar(() => app.Impressoras.Gavetas(ImpressorasTeste.Caixa) >= gavetasAntes + 4);

            // Sem corte nem gaveta: o talão sai sem o comando de corte e o botão é recusado.
            await c.Gerente.Put($"{Impressoras}/{caixa.Id}", new GuardarImpressora(caixa.Nome, FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, terminal,
                CortarPapel: false, AbrirGaveta: false)).Esperar(HttpStatusCode.OK);
            await c.Gerente.Post("/api/caixa/gaveta", new AbrirGavetaTerminal(terminal)).Esperar(HttpStatusCode.UnprocessableEntity);
            var outro = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));
            outro = await (await c.PagarAsync(c.Gerente, outro.Id, "DINHEIRO", outro.Total).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.False(Assert.Single(await app.Impressoras.EsperarAsync(outro.ReciboNumero!)).Documento.Cortar);
        }
        finally
        {
            await c.Gerente.Post($"{Impressoras}/{caixa.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public void Comandos_do_bip_para_cada_tipo_de_impressora()
    {
        Assert.Equal([0x1B, 0x42, 0x02, 0x03], new SinalBip(ModoBip.Interno, 2).Comandos());
        Assert.Equal([0x1B, 0x70, 0x00, 0x32, 0x64, 0x1B, 0x70, 0x00, 0x32, 0x64], new SinalBip(ModoBip.Gaveta, 2).Comandos());
        Assert.Equal([0x07, 0x07, 0x07], new SinalBip(ModoBip.Star, 3).Comandos());
        Assert.Equal(9, new SinalBip(ModoBip.Interno, 50).Comandos()[2]);
        Assert.Equal((int)ModoBip.Star, (int)TipoBip.Star); // o servidor converte um no outro pelo valor
        Assert.Equal(Enum.GetNames<ModoBip>(), Enum.GetNames<TipoBip>());
    }

    [Fact]
    public async Task Bip_ao_imprimir_pedido_na_cozinha_so_quando_ligado_e_nunca_na_reimpressao()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var cozinha = await (await c.Gerente.Post(Impressoras, new GuardarImpressora(Unico("Cozinha bip "), FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null,
            BipPedido: true, TipoBip: TipoBip.Gaveta, VezesBip: 2)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        var caixa = await (await c.Gerente.Post(Impressoras, new GuardarImpressora(Unico("Caixa bip "), FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, null,
            BipPedido: true)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            Assert.True(cozinha.BipPedido);
            Assert.Equal((TipoBip.Gaveta, 2), (cozinha.TipoBip, cozinha.VezesBip));
            Assert.False(caixa.BipPedido); // só as impressoras de pedidos apitam

            // Pedido enviado: o talão leva o bip; a reimpressão não.
            var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
            pedido = await (await c.Gerente.Post($"/api/pedidos/{pedido.Id}/enviar-cozinha", new ComVersao(pedido.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            var talao = Assert.Single(await app.Impressoras.EsperarAsync(pedido.Numero));
            Assert.Equal(new SinalBip(ModoBip.Gaveta, 2), talao.Documento.Bip);
            Assert.True(talao.Documento.Cortar);
            await c.Gerente.Post($"/api/pedidos/{pedido.Id}/taloes/reimprimir", new { }).Esperar(HttpStatusCode.Accepted);
            var reimpresso = (await app.Impressoras.EsperarAsync(pedido.Numero, 2)).Last();
            Assert.Contains("(REIMPRESSÃO)", reimpresso.Texto);
            Assert.Null(reimpresso.Documento.Bip);

            // Testar bip: só o comando, com o tipo e o número ainda por guardar.
            await c.Gerente.Post($"{Impressoras}/{cozinha.Id}/bip", new TestarBip(TipoBip.Star, 4)).Esperar(HttpStatusCode.Accepted);
            await Esperar(() => app.Impressoras.Bips(ImpressorasTeste.Cozinha).Any(b => b == new SinalBip(ModoBip.Star, 4)));
            await c.Gerente.Post($"{Impressoras}/{cozinha.Id}/bip", new TestarBip(TipoBip.Star, 0)).Esperar(HttpStatusCode.UnprocessableEntity);
            await c.Gerente.Post($"{Impressoras}/{caixa.Id}/bip", new TestarBip(TipoBip.Interno, 1)).Esperar(HttpStatusCode.UnprocessableEntity);
            await (await app.ClienteComPermissoesAsync(Permissoes.CozinhaVer)).Post($"{Impressoras}/{cozinha.Id}/bip", new TestarBip(TipoBip.Interno, 1)).Esperar(HttpStatusCode.Forbidden);

            // Número de bips fora de 1 a 9: recusado. Em PDF não há bip.
            await c.Gerente.Put($"{Impressoras}/{cozinha.Id}", new GuardarImpressora(cozinha.Nome, FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null,
                BipPedido: true, VezesBip: 10)).Esperar(HttpStatusCode.UnprocessableEntity);
            var pdf = await (await c.Gerente.Put($"{Impressoras}/{cozinha.Id}", new GuardarImpressora(cozinha.Nome, FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null,
                ModoImpressora.Pdf, BipPedido: true)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
            Assert.False(pdf.BipPedido);

            // Desligado: o talão sai sem bip.
            await c.Gerente.Put($"{Impressoras}/{cozinha.Id}", new GuardarImpressora(cozinha.Nome, FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null))
                .Esperar(HttpStatusCode.OK);
            var outro = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Prato, 1));
            outro = await (await c.Gerente.Post($"/api/pedidos/{outro.Id}/enviar-cozinha", new ComVersao(outro.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            Assert.Null(Assert.Single(await app.Impressoras.EsperarAsync(outro.Numero)).Documento.Bip);
            await using var db = app.CriarContexto();
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "impressora.criar" && r.EntidadeId == cozinha.Id.ToString() && r.Detalhes!.Contains("BipPedido")));
        }
        finally
        {
            await c.Gerente.Post($"{Impressoras}/{cozinha.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
            await c.Gerente.Post($"{Impressoras}/{caixa.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    private static async Task Esperar(Func<bool> condicao)
    {
        for (var i = 0; i < 100 && !condicao(); i++)
            await Task.Delay(100);
        Assert.True(condicao());
    }
}
