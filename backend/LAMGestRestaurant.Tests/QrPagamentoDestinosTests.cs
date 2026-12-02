using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Impressao;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// QR codes de pagamento (M-Pesa, e-Mola) no rodapé da conta e dos recibos, e a impressora e o papel escolhidos para cada documento
/// (Configurações → Documentos e POS).
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class QrPagamentoDestinosTests(AplicacaoTeste app)
{
    private const string Url = "/api/configuracoes/impressoras";
    private const string Mpesa = "00020101021126360014mz.co.vm.mpesa0110841234567520400005303943", Emola = "EMOLA:861234567:RESTAURANTE";

    private sealed class Medidor : IMedidorTexto
    {
        public double Largura(string texto, EstiloTexto estilo) => texto.Length * 1.6;
        public double Altura(EstiloTexto estilo) => 4;
    }

    private static Task<HttpResponseMessage> Definir(HttpClient c, params (string Chave, string Valor)[] valores) =>
        c.Put("/api/configuracoes", new GuardarConfiguracoes(valores.ToDictionary(v => v.Chave, v => v.Valor)));

    private static DocumentoImpressao Conta(params QrPagamento[] qr) => new("Conta",
    [
        new("CONTA", Alinhamento: Alinhamento.Centro, Negrito: true),
        new("TOTAL", "1 400,00 MT", Negrito: true),
        .. ComposicaoImpressao.LinhasProvedor(),
    ], Qr: qr);

    [Fact]
    public void Rodape_com_QR_lado_a_lado_em_80_mm_um_por_baixo_do_outro_em_58_e_antes_do_provedor()
    {
        var conta = Conta(new QrPagamento("M-Pesa", Mpesa, "84 123 4567 · Restaurante"), new QrPagamento("e-Mola", Emola));
        var de80 = Assert.Single(Disposicao.Dispor(conta, 80, null, new Medidor(), 72)).Operacoes;
        var qr80 = de80.OfType<OpMatriz>().ToList();
        Assert.Equal(2, qr80.Count);
        Assert.Equal(qr80[0].Y, qr80[1].Y);
        Assert.True(qr80[1].X > qr80[0].X + qr80[0].LadoModulo * qr80[0].Modulos.Count);
        Assert.True(qr80.All(q => q.X >= 0 && q.X + q.LadoModulo * q.Modulos.Count <= 72.01), "os QR cabem na área que a térmica imprime");
        var textos = de80.OfType<OpTexto>().ToList();
        Assert.Contains(textos, t => t.Texto == "Pague por M-Pesa ou e-Mola");
        // A legenda parte-se na largura da coluna do QR.
        var provedor = textos.Single(t => t.Texto.StartsWith("Provedor do sistema", StringComparison.Ordinal));
        Assert.Equal("84 123 4567 · Restaurante", string.Join(" ", textos.Where(t => t.Y > qr80[0].Y && t.Y < provedor.Y && t.X < qr80[1].X
            && t.Estilo == EstiloTexto.Normal).Select(t => t.Texto)));
        var total = textos.Single(t => t.Texto == "TOTAL");
        Assert.True(total.Y < qr80[0].Y && qr80[0].Y < provedor.Y, "os QR ficam depois do total e antes do provedor");

        var qr58 = Assert.Single(Disposicao.Dispor(conta, 58, null, new Medidor(), 48)).Operacoes.OfType<OpMatriz>().ToList();
        Assert.Equal(2, qr58.Count);
        Assert.True(qr58[1].Y > qr58[0].Y);

        var a4 = Disposicao.Dispor(conta, 210, null, new Medidor()).SelectMany(p => p.Operacoes).ToList();
        Assert.Equal(2, a4.OfType<OpMatriz>().Count());
        Assert.DoesNotContain(a4.OfType<OpTexto>(), t => t.Texto.StartsWith("Provedor", StringComparison.Ordinal));
    }

    [Fact]
    public void Tamanho_dos_QR_nos_taloes_vem_das_configuracoes_e_em_A4_fica_em_35_mm()
    {
        double Lado(DocumentoImpressao d, int papel) => Disposicao.Dispor(d, papel, null, new Medidor(), papel == 58 ? 48 : null)
            .SelectMany(p => p.Operacoes).OfType<OpMatriz>().Select(q => q.LadoModulo * q.Modulos.Count).First();
        var conta = Conta(new QrPagamento("M-Pesa", Mpesa), new QrPagamento("e-Mola", Emola));
        Assert.Equal(22, Lado(conta, 80), 3); // por omissão: 22 mm (antes 32)
        Assert.Equal(18, Lado(conta with { LadoQr = 18 }, 80), 3);
        Assert.Equal(18, Lado(conta with { LadoQr = 18 }, 58), 3);
        Assert.Equal(32, Lado(conta with { LadoQr = 50 }, 80), 3); // limitado a 32 mm
        Assert.Equal(35, Lado(conta with { LadoQr = 18 }, 210), 3);
    }

    [Fact]
    public void Dados_para_factura_com_a_linha_a_frente_da_designacao_e_logotipo_discreto_nos_taloes()
    {
        var conta = new DocumentoImpressao("Conta",
        [
            new("DADOS PARA FACTURA", Alinhamento: Alinhamento.Centro, Negrito: true),
            new("Nome comercial:", Campo: true),
            new("", Campo: true),
            new("NUIT:", Campo: true),
        ], [new("Restaurante", Negrito: true, Grande: true)]);
        foreach (var papel in new[] { 58, 80, 210 })
        {
            var ops = Disposicao.Dispor(conta, papel, 1, new Medidor(), papel == 58 ? 48 : papel == 80 ? 72 : null).SelectMany(p => p.Operacoes).ToList();
            var linhas = ops.OfType<OpLinha>().Where(l => !l.Tracejada && !l.Clara && !l.Forte).ToList();
            Assert.Equal(3, linhas.Count);
            foreach (var rotulo in new[] { "Nome comercial:", "NUIT:" })
            {
                var texto = ops.OfType<OpTexto>().Single(t => t.Texto == rotulo);
                // A linha começa logo a seguir à designação, na mesma linha (na base do texto), e vai até à margem direita.
                var linha = Assert.Single(linhas, l => l.Y > texto.Y && l.Y < texto.Y + 4);
                Assert.Equal(texto.X + texto.Largura, linha.X1, 3);
                Assert.True(linha.X2 > linha.X1 + 10);
            }
            Assert.Contains(linhas, l => l.X1 < ops.OfType<OpTexto>().Single(t => t.Texto == "NUIT:").X + 1); // a continuação do nome ocupa a largura toda
            if (papel < 210)
            {
                // Logótipo quadrado: até 12 mm de altura em 58 mm e 15 mm em 80 mm (antes 18 e 23).
                var logo = ops.OfType<OpLogotipo>().Single();
                Assert.Equal(papel == 58 ? 12 : 15, logo.Altura, 3);
            }
        }
    }

    [Fact]
    public async Task Conta_sai_na_impressora_e_no_papel_escolhidos_com_os_QR_de_pagamento()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var caixa = await (await g.Post(Url, new GuardarImpressora(Unico("Caixa "), FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, null)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        var a4 = await (await g.Post(Url, new GuardarImpressora(Unico("Escritório "), FuncaoImpressora.Producao, ImpressorasTeste.A4, 210, null, null)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            // Validação: A4 numa térmica de 80 mm, conteúdo do QR comprido demais.
            await Definir(g, (ChavesConfiguracao.PrefixoImpressora + "fecho", caixa.Id.ToString()), (ChavesConfiguracao.PrefixoPapel + "fecho", "210"))
                .Esperar(HttpStatusCode.UnprocessableEntity);
            await Definir(g, (ChavesConfiguracao.QrMpesa, new string('9', 301))).Esperar(HttpStatusCode.UnprocessableEntity);
            foreach (var errado in new[] { "14", "33", "2x", "" })
                await Definir(g, (ChavesConfiguracao.QrTamanho, errado)).Esperar(HttpStatusCode.UnprocessableEntity);

            await Definir(g, (ChavesConfiguracao.QrMpesa, Mpesa), (ChavesConfiguracao.QrMpesaLegenda, "84 123 4567 · Restaurante"), (ChavesConfiguracao.QrEmola, Emola),
                (ChavesConfiguracao.PrefixoImpressora + "conta", a4.Id.ToString()), (ChavesConfiguracao.PrefixoPapel + "conta", "210"),
                (ChavesConfiguracao.QrTamanho, "18")).Esperar(HttpStatusCode.OK);
            var publicas = await g.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas");
            Assert.Equal(new DestinoConfigurado(a4.Id, 210), publicas.Destinos!["conta"]);
            Assert.Equal(new DestinoConfigurado(null, null), publicas.Destinos["venda-dinheiro"]);

            // A conta vai para a A4 escolhida, com os dois QR no rodapé.
            var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (c.Prato, 1));
            await g.Post($"/api/pedidos/{pedido.Id}/conta", new { terminalId = (int?)null }).Esperar(HttpStatusCode.OK);
            var conta = Assert.Single(await app.Impressoras.EsperarAsync($"Pedido {pedido.Numero} · Mesa"));
            Assert.Equal((ImpressorasTeste.A4, 210), (conta.Impressora, conta.LarguraPapelMm));
            Assert.Equal([("M-Pesa", Mpesa, "84 123 4567 · Restaurante"), ("e-Mola", Emola, null)],
                conta.Documento.Qr!.Select(q => (q.Nome, q.Conteudo, q.Legenda)).ToList());
            Assert.Equal(18, conta.Documento.LadoQr); // o tamanho escolhido para os talões segue no documento

            // A venda a dinheiro fica na automática (a de caixa) e, por omissão, sem QR.
            pedido = await g.Obter<PedidoDto>($"/api/pedidos/{pedido.Id}");
            pedido = await (await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            var recibo = Assert.Single(await app.Impressoras.EsperarAsync(pedido.ReciboNumero!));
            Assert.Equal((ImpressorasTeste.Caixa, 80), (recibo.Impressora, recibo.LarguraPapelMm));
            Assert.Null(recibo.Documento.Qr);

            // Sem QR na conta: a opção desliga-os.
            await Definir(g, (ChavesConfiguracao.QrConta, "false")).Esperar(HttpStatusCode.OK);
            var outro = await c.AbrirMesaAsync(g, c.Mesa1, (c.Prato, 1));
            await g.Post($"/api/pedidos/{outro.Id}/conta", new { terminalId = (int?)null }).Esperar(HttpStatusCode.OK);
            Assert.Null(Assert.Single(await app.Impressoras.EsperarAsync($"Pedido {outro.Numero} · Mesa")).Documento.Qr);
        }
        finally
        {
            await Definir(g, (ChavesConfiguracao.QrMpesa, ""), (ChavesConfiguracao.QrMpesaLegenda, ""), (ChavesConfiguracao.QrEmola, ""), (ChavesConfiguracao.QrConta, "true"),
                (ChavesConfiguracao.QrTamanho, "22"), (ChavesConfiguracao.PrefixoImpressora + "conta", ""), (ChavesConfiguracao.PrefixoPapel + "conta", ""),
                (ChavesConfiguracao.PrefixoImpressora + "fecho", ""), (ChavesConfiguracao.PrefixoPapel + "fecho", "")).Esperar(HttpStatusCode.OK);
            foreach (var i in new[] { caixa, a4 })
                await g.Post($"{Url}/{i.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }
}
