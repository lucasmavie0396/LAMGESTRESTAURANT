using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>«Separar a conta»: produtos (ou parte da quantidade) de uma mesa para uma conta separada (que fica na mesa) ou para outra mesa.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class SepararContaTests(AplicacaoTeste app)
{
    private static int Linha(PedidoDto p, ProdutoDto produto) => p.Itens.Single(i => i.ProdutoId == produto.Id && !i.Cancelado).Id;

    [Fact]
    public async Task Separar_para_conta_na_mesa_divide_linhas_e_desconto_e_e_idempotente()
    {
        var c = await CenarioVenda.CriarAsync(app);
        // 2 × 450,50 + 3 × 60 = 1081,00; 10% de desconto da conta = 108,10.
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2), (c.Bebida, 3));
        a = await (await c.Gerente.Post($"/api/pedidos/{a.Id}/desconto", new AplicarDesconto(null, 10m, a.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(108.10m, a.Desconto);

        // Um prato (de dois) e as três bebidas saem para a conta à parte.
        var chave = CenarioVenda.Chave();
        var pedido = new SepararConta([new(Linha(a, c.Prato), 1), new(Linha(a, c.Bebida), 3)], null, "Cliente paga o dele", a.RowVersion, Nome: "Sr. João");
        var r = await (await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", chave, pedido).Esperar(HttpStatusCode.Created)).Ler<ResultadoSeparacao>();

        // Fica na mesma mesa, com número e nome próprios.
        Assert.Equal((TipoPedido.Mesa, c.Mesa1.Id, 1, "Sr. João"), (r.Destino.Tipo, r.Destino.MesaId, r.Destino.ContaMesa, r.Destino.NomeEntrega));
        Assert.Equal(0, r.Origem.ContaMesa);
        var ocupada = await c.Gerente.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}");
        Assert.Equal((2, r.Origem.Total + r.Destino.Total), (ocupada.PedidosAbertos, ocupada.TotalAberto));
        Assert.Equal(EstadoPedido.Aberto, r.Destino.Estado);
        Assert.Equal(2, r.Destino.Itens.Count);
        Assert.Equal(1m, r.Destino.Itens.Single(i => i.ProdutoId == c.Prato.Id).Quantidade);
        // Desconto na proporção do que sai: 108,10 × 630,50 / 1081,00 = 63,05.
        Assert.Equal((630.50m, 63.05m, 567.45m), (r.Destino.Subtotal, r.Destino.Desconto, r.Destino.Total));
        Assert.Equal((450.50m, 45.05m, 405.45m), (r.Origem.Subtotal, r.Origem.Desconto, r.Origem.Total));
        Assert.Equal(1m, Assert.Single(r.Origem.Itens).Quantidade);
        Assert.Equal(c.Mesa1.Id, r.Origem.MesaId);

        // O mesmo pedido (mesma chave) não cria outra conta; com a versão antiga e outra chave: 409 (o que já saiu: 422).
        var repetido = await (await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", chave, pedido).Esperar(HttpStatusCode.OK)).Ler<ResultadoSeparacao>();
        Assert.Equal(r.Destino.Id, repetido.Destino.Id);
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(a, c.Prato), 0.5m)], null, null, a.RowVersion)).Esperar(HttpStatusCode.Conflict);

        // A conta à parte paga-se sozinha; a mesa continua ocupada com o resto.
        await c.PagarAsync(c.Gerente, r.Destino.Id, "DINHEIRO", 567.45m).Esperar(HttpStatusCode.Created);
        Assert.Equal(EstadoPedido.Pago, (await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{r.Destino.Id}")).Estado);
        var mesas = await c.Gerente.Obter<List<MesaDto>>("/api/mesas");
        Assert.Equal(EstadoMesa.Ocupada, mesas.Single(m => m.Id == c.Mesa1.Id).Estado);

        // Fica no histórico das duas contas e na auditoria; a lista de abertas mostra de onde veio.
        await using (var db = app.CriarContexto())
        {
            Assert.True(await db.RegistosAuditoria.AnyAsync(x => x.Accao == "pedido.separar" && x.EntidadeId == a.Id.ToString()));
            Assert.True(await db.HistoricoPedidos.AnyAsync(h => h.PedidoId == a.Id && h.Accao == "separar"));
            Assert.True(await db.HistoricoPedidos.AnyAsync(h => h.PedidoId == r.Destino.Id && h.Detalhes!.StartsWith($"Da mesa {c.Mesa1.Nome}")));
        }

        // Tudo, mais do que há, o mesmo produto duas vezes: recusados.
        var origem = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{a.Id}");
        var tudo = await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(origem, c.Prato), 1)], null, null, origem.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("todos os produtos", await tudo.Content.ReadAsStringAsync());
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(origem, c.Prato), 2)], null, null, origem.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(origem, c.Prato), 0.5m), new(Linha(origem, c.Prato), 0.2m)], null, null, origem.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        // Sem a chave de idempotência: recusado.
        await c.Gerente.Post($"/api/pedidos/{a.Id}/separar", new SepararConta([new(Linha(origem, c.Prato), 0.5m)], null, null, origem.RowVersion))
            .Esperar(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Separar_para_outra_mesa_livre_abre_conta_e_ocupada_junta_a_conta_dela()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 4));

        // Mesa 2 livre: conta nova de mesa, com duas bebidas.
        var r = await (await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(a, c.Bebida), 2)], c.Mesa2.Id, null, a.RowVersion)).Esperar(HttpStatusCode.Created)).Ler<ResultadoSeparacao>();
        Assert.Equal((TipoPedido.Mesa, c.Mesa2.Id, 120m), (r.Destino.Tipo, r.Destino.MesaId, r.Destino.Total));
        Assert.Equal(570.50m, r.Origem.Total);
        var mesas = await c.Gerente.Obter<List<MesaDto>>("/api/mesas");
        Assert.Equal(EstadoMesa.Ocupada, mesas.Single(m => m.Id == c.Mesa2.Id).Estado);

        // Mesa 2 já ocupada: a outra bebida entra na conta dela (200, sem conta nova).
        var r2 = await (await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(r.Origem, c.Bebida), 1)], c.Mesa2.Id, null, r.Origem.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<ResultadoSeparacao>();
        Assert.Equal(r.Destino.Id, r2.Destino.Id);
        Assert.Equal(180m, r2.Destino.Total);
        Assert.Equal(510.50m, r2.Origem.Total);

        // Para a mesma mesa: recusado.
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(r2.Origem, c.Bebida), 1)], c.Mesa1.Id, null, r2.Origem.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Separar_nao_deixa_a_conta_com_menos_do_que_ja_foi_pago_e_o_garcom_nao_passa_para_outra_mesa()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2));
        await c.PagarAsync(c.Gerente, a.Id, "DINHEIRO", 500m).Esperar(HttpStatusCode.Created);
        a = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{a.Id}");
        var recusa = await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(a, c.Prato), 1)], null, null, a.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("pagos", await recusa.Content.ReadAsStringAsync());
        // Meio prato (225,25) deixa 675,25 ≥ 500: aceite.
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(a, c.Prato), 0.5m)], null, null, a.RowVersion)).Esperar(HttpStatusCode.Created);

        // O empregado de mesa separa para uma conta à parte, mas não passa produtos para outra mesa (sem «transferir mesas»).
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        var g = await c.AbrirMesaAsync(garcom, c.Mesa2, (c.Prato, 1), (c.Bebida, 1));
        await garcom.PostComChave($"/api/pedidos/{g.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(g, c.Bebida), 1)], c.Mesa1.Id, null, g.RowVersion)).Esperar(HttpStatusCode.Forbidden);
        await garcom.PostComChave($"/api/pedidos/{g.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(g, c.Bebida), 1)], null, null, g.RowVersion)).Esperar(HttpStatusCode.Created);
    }
}
