using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Gorjetas nos pagamentos: em valor, fora do total do pedido, no esperado do caixa e no relatório próprio.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class GorjetasTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    private static string Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Maputo)).ToString("yyyy-MM-dd");

    private static Task Gorjetas(HttpClient c, bool ligadas) =>
        c.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.Gorjetas] = ligadas ? "true" : "false" }))
            .Esperar(HttpStatusCode.OK);

    private static Task<HttpResponseMessage> Pagar(CenarioVenda c, int pedidoId, params LinhaPagamento[] linhas) =>
        c.Gerente.PostComChave($"/api/pedidos/{pedidoId}/pagamentos/multiplos", CenarioVenda.Chave(), new RegistarPagamentos(c.Sessao.Id, linhas));

    [Fact]
    public async Task Gorjeta_so_com_o_modo_ligado_e_sempre_dentro_do_recebido()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2), (c.Bebida, 1)); // 961,00
        var dinheiro = c.Metodos["DINHEIRO"];
        var mpesa = c.Metodos["MPESA"];

        await Gorjetas(c.Gerente, false);
        // Desligadas: recusa a gorjeta; o pedido continua por pagar.
        await Pagar(c, pedido.Id, new LinhaPagamento(dinheiro, 961m, 1000m, null, 39m)).Esperar(HttpStatusCode.UnprocessableEntity);
        try
        {
            await Gorjetas(c.Gerente, true);
            Assert.True((await c.Gerente.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas")).Gorjetas);

            // Gorjeta maior do que o que sobra do recebido; troco a mais num método sem troco; Cartão Evento sem gorjeta.
            await Pagar(c, pedido.Id, new LinhaPagamento(dinheiro, 961m, 1000m, null, 40m)).Esperar(HttpStatusCode.UnprocessableEntity);
            await Pagar(c, pedido.Id, new LinhaPagamento(mpesa, 961m, 1000m, "MP1", 20m)).Esperar(HttpStatusCode.UnprocessableEntity);
            await Pagar(c, pedido.Id, new LinhaPagamento(mpesa, 961m, 1000m, "MP1", -1m)).Esperar(HttpStatusCode.BadRequest);

            // Numerário: 1000 recebidos para 961, 30 de gorjeta e 9 de troco. M-Pesa não entra aqui: o pedido fica pago.
            pedido = await (await Pagar(c, pedido.Id, new LinhaPagamento(dinheiro, 961m, 1000m, null, 30m)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.Equal(EstadoPedido.Pago, pedido.Estado);
            Assert.Equal(961m, pedido.Total); // a gorjeta não entra no total nem no pago
            Assert.Equal(961m, pedido.TotalPago);
            var pagamento = Assert.Single(pedido.Pagamentos);
            Assert.Equal((30m, 9m, 1000m), (pagamento.Gorjeta, pagamento.Troco, pagamento.ValorRecebido));

            // A gorjeta fica na gaveta: esperado = fundo 1000 + 961 + 30.
            Assert.Equal(1991m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));

            // Recibo com a gorjeta; a venda a dinheiro tem o total do pedido.
            var recibo = await c.Gerente.Obter<ReciboDto>($"/api/pedidos/{pedido.Id}/recibo");
            Assert.Equal(961m, recibo.Total);
            Assert.Equal(30m, Assert.Single(recibo.Pagamentos).Gorjeta);

            // Método sem troco: o cliente paga a conta mais a gorjeta.
            var outro = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 2)); // 120,00
            outro = await (await Pagar(c, outro.Id, new LinhaPagamento(mpesa, 120m, 135m, "MP2", 15m)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.Equal((15m, 0m), (outro.Pagamentos.Single().Gorjeta, outro.Pagamentos.Single().Troco));

            // Relatórios: gorjetas à parte; as vendas não mudam.
            var gorjetas = await c.Gerente.Obter<RelatorioGorjetas>($"/api/relatorios/gorjetas?desde={Hoje()}&ate={Hoje()}");
            Assert.True(gorjetas.Activas);
            Assert.Contains(gorjetas.Lista, g => g.PedidoId == pedido.Id && g.Gorjeta == 30m && g.Metodo.Length > 0 && g.ValorConta == 961m);
            Assert.Contains(gorjetas.Lista, g => g.PedidoId == outro.Id && g.Gorjeta == 15m);
            Assert.Equal(gorjetas.Lista.Sum(g => g.Gorjeta), gorjetas.Total);
            Assert.Equal(gorjetas.Total, gorjetas.PorEmpregado.Sum(e => e.Valor));
            Assert.Equal(gorjetas.Total, gorjetas.PorMetodo.Sum(e => e.Valor));
            var lista = await c.Gerente.Obter<ListaVendas>($"/api/relatorios/lista-vendas?desde={Hoje()}&ate={Hoje()}&pesquisa={pedido.Numero}");
            var venda = Assert.Single(lista.Vendas.Itens);
            Assert.Equal((961m, 30m, 9m, 1000m), (venda.Total, venda.Gorjeta, venda.Troco, venda.Recebido));
            var vendas = await c.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?desde={Hoje()}&ate={Hoje()}");
            Assert.True(vendas.Gorjetas >= 45m);

            // Documentos imprimíveis: o das gorjetas e o de pagamentos.
            var periodo = $"desde={Hoje()}&ate={Hoje()}";
            var doc = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.Gorjetas}&{periodo}"));
            Assert.Contains("Por empregado", doc);
            Assert.Contains("30,00", doc);
            Assert.Contains("gorjeta 30,00", TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.Pagamentos}&{periodo}")));

            // Estorno: devolve a conta e a gorjeta; a gorjeta sai do relatório.
            await c.Gerente.Post($"/api/pedidos/{outro.Id}/estornar", new EstornarPedido(c.Sessao.Id, dinheiro, "Devolução", outro.RowVersion)).Esperar(HttpStatusCode.OK);
            Assert.Equal(1991m - 135m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));
            gorjetas = await c.Gerente.Obter<RelatorioGorjetas>($"/api/relatorios/gorjetas?desde={Hoje()}&ate={Hoje()}");
            Assert.DoesNotContain(gorjetas.Lista, g => g.PedidoId == outro.Id);
        }
        finally
        {
            await Gorjetas(c.Gerente, false);
        }
    }

    [Fact]
    public async Task Anular_o_pagamento_anula_a_gorjeta()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2)); // 901,00
        var dinheiro = c.Metodos["DINHEIRO"];
        await Gorjetas(c.Gerente, true);
        try
        {
            // Pagamento parcial com gorjeta (o pedido fica aberto) e anulado depois.
            pedido = await (await Pagar(c, pedido.Id, new LinhaPagamento(dinheiro, 500m, 600m, null, 100m)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.Equal((0m, 100m), (pedido.Pagamentos.Single().Troco, pedido.Pagamentos.Single().Gorjeta));
            Assert.Equal(1600m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));

            await c.Gerente.Post($"/api/pagamentos/{pedido.Pagamentos.Single().Id}/anular", new { Motivo = "Engano" }).Esperar(HttpStatusCode.OK);
            Assert.Equal(1000m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));
            var gorjetas = await c.Gerente.Obter<RelatorioGorjetas>($"/api/relatorios/gorjetas?desde={Hoje()}&ate={Hoje()}");
            Assert.DoesNotContain(gorjetas.Lista, g => g.PedidoId == pedido.Id);
            var anulacoes = await c.Gerente.Obter<RelatorioAnulacoes>($"/api/relatorios/anulacoes?desde={Hoje()}&ate={Hoje()}");
            Assert.Contains(anulacoes.PagamentosAnulados, p => p.PedidoId == pedido.Id && p.Gorjeta == 100m);
        }
        finally
        {
            await Gorjetas(c.Gerente, false);
        }
    }
}
