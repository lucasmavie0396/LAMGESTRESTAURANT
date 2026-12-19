using System.Net;
using LAMGestRestaurant.Application.Cartoes;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Facturacao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Facturacao;
using LAMGestRestaurant.Domain.Stock;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>Estorno parcial (devolver alguns produtos de um pedido pago) e facturas fora do POS com baixa de stock.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class DevolucaoParcialTests(AplicacaoTeste app)
{
    /// <summary>Artigo com stock e ficha técnica do produto (quantidade por unidade, em kg).</summary>
    private async Task<int> FichaAsync(int produtoId, decimal porUnidade, decimal stock)
    {
        await using var db = app.CriarContexto();
        var kg = await db.UnidadesMedida.SingleAsync(u => u.Codigo == "kg");
        var artigo = new Artigo { Codigo = ExtensoesHttp.Unico("ART", 12), Nome = "Frango", Tipo = TipoArtigo.Ingrediente, UnidadeMedidaId = kg.Id, CustoMedio = 200m };
        db.Artigos.Add(artigo);
        await db.SaveChangesAsync();
        db.StockSaldos.Add(new StockSaldo { ArtigoId = artigo.Id, ArmazemId = (await db.Armazens.SingleAsync(a => a.Principal)).Id, Quantidade = stock });
        db.Receitas.Add(new Receita { ProdutoId = produtoId, Versao = await FichaTecnicaTeste.ProximaVersaoAsync(db, produtoId), Activa = true, ValidaDesdeUtc = DateTime.UtcNow,
            Itens = [new ReceitaItem { ArtigoId = artigo.Id, Quantidade = porUnidade, UnidadeMedidaId = kg.Id }] });
        await db.SaveChangesAsync();
        return artigo.Id;
    }

    private async Task<decimal> SaldoAsync(int artigoId)
    {
        await using var db = app.CriarContexto();
        return (await db.StockSaldos.SingleAsync(s => s.ArtigoId == artigoId)).Quantidade;
    }

    private static Task<HttpResponseMessage> DevolverAsync(CenarioVenda c, PedidoDto p, string metodo, bool reporStock, string? chave = null, params (int Item, decimal Qtd)[] linhas) =>
        c.Gerente.PostComChave($"/api/pedidos/{p.Id}/devolver", chave ?? CenarioVenda.Chave(),
            new DevolverProdutos(c.Sessao.Id, c.Metodos[metodo], "Cliente devolveu", p.RowVersion, [.. linhas.Select(l => new LinhaSeparar(l.Item, l.Qtd))], reporStock));

    [Fact]
    public async Task Devolver_produtos_mantem_o_resto_pago_e_acerta_caixa_stock_documentos_e_relatorios()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var artigo = await FichaAsync(c.Prato.Id, 0.333m, 10m);
        var dinheiro = c.Metodos["DINHEIRO"];
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 3), (c.Bebida, 2)); // 1351,50 + 120
        pedido = await (await c.Gerente.Post($"/api/pedidos/{pedido.Id}/desconto", new AplicarDesconto(71.50m, null, pedido.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        await c.PagarAsync(c.Gerente, pedido.Id, "MPESA", 1000m, referencia: "REF-1").Esperar(HttpStatusCode.Created);
        pedido = await (await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", 400m, 500m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        Assert.Equal((EstadoPedido.Pago, 1400m), (pedido.Estado, pedido.Total));
        Assert.Equal(10m - 0.999m, await SaldoAsync(artigo));
        var prato = pedido.Itens.Single(i => i.ProdutoId == c.Prato.Id);
        var bebida = pedido.Itens.Single(i => i.ProdutoId == c.Bebida.Id);

        // Um prato e uma bebida: mais do que o dinheiro que este pedido pagou, por isso parte sai do pagamento M-Pesa.
        var chave = CenarioVenda.Chave();
        var r = await (await DevolverAsync(c, pedido, "DINHEIRO", true, chave, (prato.Id, 1), (bebida.Id, 1)).Esperar(HttpStatusCode.Created)).Ler<ResultadoDevolucao>();
        Assert.Equal(485.69m, r.Valor); // 510,50 menos a parte do desconto: 71,50 × 510,50 / 1471,50
        Assert.StartsWith("NC-", r.NotaCredito);
        Assert.Equal((EstadoPedido.Pago, 1400m - r.Valor, 1400m - r.Valor, r.Valor), (r.Pedido.Estado, r.Pedido.Total, r.Pedido.TotalPago, r.Pedido.Devolvido));
        Assert.Equal(r.Pedido.Total, r.Pedido.Subtotal - r.Pedido.Desconto);
        Assert.Equal(r.Pedido.Subtotal, r.Pedido.Itens.Sum(i => i.Total));
        Assert.Equal(r.Pedido.TotalPago, r.Pedido.Pagamentos.Sum(p => p.Valor));
        Assert.Equal((2m, 1m), (r.Pedido.Itens.Single(i => i.Id == prato.Id).Quantidade, r.Pedido.Itens.Single(i => i.Id == bebida.Id).Quantidade));

        // O reenvio com a mesma chave não devolve outra vez; a versão antiga é recusada.
        var repetida = await (await DevolverAsync(c, pedido, "DINHEIRO", true, chave, (prato.Id, 1), (bebida.Id, 1)).Esperar(HttpStatusCode.OK)).Ler<ResultadoDevolucao>();
        Assert.Equal(r.Devolucao, repetida.Devolucao);
        await DevolverAsync(c, pedido, "DINHEIRO", true, null, (prato.Id, 1)).Esperar(HttpStatusCode.Conflict);
        Assert.Equal(1000m + 400m - r.Valor, await app.EsperadoAsync(c.Sessao.Id, dinheiro));
        Assert.Equal(10m - 0.666m, await SaldoAsync(artigo));

        await using (var db = app.CriarContexto())
        {
            var devolucao = await db.Pedidos.Include(p => p.Itens).SingleAsync(p => p.PedidoOrigemId == pedido.Id);
            Assert.Equal((EstadoPedido.Estornado, r.Valor, r.Valor), (devolucao.Estado, devolucao.Total, devolucao.TotalPago));
            Assert.Equal(devolucao.Subtotal, devolucao.Itens.Sum(i => i.Total));
            // Os totais da sessão por método não mudam: só se dividiram pelos dois pedidos.
            var pagamentos = await db.Pagamentos.Where(p => p.SessaoCaixaId == c.Sessao.Id).ToListAsync();
            Assert.Equal(400m, pagamentos.Where(p => p.MetodoPagamentoId == dinheiro).Sum(p => p.Valor));
            Assert.Equal(1000m, pagamentos.Where(p => p.MetodoPagamentoId != dinheiro).Sum(p => p.Valor));
        }
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(2));
        async Task<VendaProduto> VendidoAsync() =>
            (await c.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?desde={hoje.AddDays(-1):yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}")).Produtos.Single(p => p.ProdutoId == c.Prato.Id);
        var vendido = await VendidoAsync();
        Assert.Equal(2m, vendido.Quantidade);
        Assert.Equal(0.666m * 200m, vendido.CustoEstimado);

        // Segunda devolução, sem repor o stock (prato já servido); depois o resto do pedido estorna-se todo.
        var segunda = await (await DevolverAsync(c, r.Pedido, "DINHEIRO", false, null, (prato.Id, 1)).Esperar(HttpStatusCode.Created)).Ler<ResultadoDevolucao>();
        Assert.Equal(10m - 0.666m, await SaldoAsync(artigo));
        await DevolverAsync(c, segunda.Pedido, "DINHEIRO", true, null, (prato.Id, 1), (bebida.Id, 1)).Esperar(HttpStatusCode.UnprocessableEntity); // tudo: estorno total
        var fim = await (await c.Gerente.Post($"/api/pedidos/{pedido.Id}/estornar",
            new EstornarPedido(c.Sessao.Id, c.Metodos["MPESA"], "Devolveu o resto", segunda.Pedido.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Estornado, fim.Estado);
        Assert.Equal(10m - 0.333m, await SaldoAsync(artigo)); // só falta o prato que não voltou ao stock
        await using var dados = app.CriarContexto();
        var vd = await dados.Documentos.SingleAsync(d => d.PedidoId == pedido.Id && d.Tipo == TipoDocumento.VendaDinheiro);
        Assert.Equal((1400m, 1400m), (vd.Total, vd.ValorCreditado));
        Assert.Equal(1400m, await dados.Documentos.Where(d => d.DocumentoOrigemId == vd.Id).SumAsync(d => d.Total));
        Assert.Equal(1400m, await dados.MovimentosCaixa.Where(m => m.SessaoCaixaId == c.Sessao.Id && m.Tipo == TipoMovimentoCaixa.Reembolso).SumAsync(m => m.Valor));
    }

    [Fact]
    public async Task Conta_recibo_e_VD_juntam_os_produtos_iguais_e_a_devolucao_parcial_continua_certa()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Bebida, 2));
        // Mais pedidos, em envios diferentes: cada um com as suas linhas.
        foreach (var itens in new[] { new[] { (c.Prato, 1m), (c.Bebida, 1m) }, [(c.Bebida, 3m)] })
        {
            await c.Gerente.Post($"/api/pedidos/{pedido.Id}/enviar-cozinha", new { pedido.RowVersion });
            pedido = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{pedido.Id}");
            pedido = await (await c.Gerente.Post($"/api/pedidos/{pedido.Id}/itens", new AdicionarItens([.. itens.Select(i => new NovoItem(i.Item1.Id, i.Item2, null))], pedido.RowVersion))
                .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        }
        Assert.Equal(4, pedido.Itens.Count);

        Assert.Equal([("Refrigerante", 6m, 360m), ("Frango grelhado", 1m, 450.50m)],
            Application.Impressao.ComposicaoImpressao.JuntarIguais(pedido.Itens).Select(l => (l.Produto, l.Quantidade, l.Total)));
        // Peso em que a soma não daria quantidade × preço: ficam separadas, para a conta bater certo.
        var peso = pedido.Itens[0] with { PrecoUnitario = 0.05m, Quantidade = 0.333m, Total = 0.02m, Unidade = "kg" };
        Assert.Equal(2, Application.Impressao.ComposicaoImpressao.JuntarIguais([peso, peso]).Count);
        // Outros acompanhamentos: outra linha.
        Assert.Equal(2, Application.Impressao.ComposicaoImpressao.JuntarIguais([pedido.Itens[0], pedido.Itens[0] with { Acompanhamentos = "Arroz" }]).Count);

        pedido = await (await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        var recibo = await c.Gerente.Obter<ReciboDto>($"/api/pedidos/{pedido.Id}/recibo");
        Assert.Equal((2, 810.50m), (recibo.Linhas.Count, recibo.Linhas.Sum(l => l.Total)));
        var vd = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>($"/api/pedidos/{pedido.Id}/recibo/documento"));
        Assert.Single(vd.Split('\n'), l => l.Contains("Refrigerante"));
        Assert.Contains("360,00", vd);

        // As linhas guardadas são as do pedido: devolve-se 1 unidade do último envio.
        var ultima = pedido.Itens.Last(i => i.ProdutoId == c.Bebida.Id).Id;
        var r = await (await DevolverAsync(c, pedido, "DINHEIRO", true, null, (ultima, 1)).Esperar(HttpStatusCode.Created)).Ler<ResultadoDevolucao>();
        Assert.Equal(60m, r.Valor);
    }

    [Fact]
    public async Task Devolver_a_linha_inteira_e_para_o_cartao_que_pagou()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var cartao = await (await c.Gerente.PostComChave("/api/cartoes", CenarioVenda.Chave(), new RegistarCartao(null, "Cliente", 1000m, c.Metodos["DINHEIRO"]))
            .Esperar(HttpStatusCode.Created)).Ler<CartaoDto>();
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 1)); // 510,50
        pedido = await (await c.Gerente.PostComChave($"/api/pedidos/{pedido.Id}/pagamentos", CenarioVenda.Chave(),
            new RegistarPagamento(c.Sessao.Id, c.Metodos[ServicoCartoes.CodigoMetodo], 510.50m, 510.50m, cartao.Numero)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();

        var bebida = pedido.Itens.Single(i => i.ProdutoId == c.Bebida.Id).Id;
        var r = await (await DevolverAsync(c, pedido, ServicoCartoes.CodigoMetodo, true, null, (bebida, 1)).Esperar(HttpStatusCode.Created)).Ler<ResultadoDevolucao>();
        Assert.Equal((60m, 450.50m), (r.Valor, r.Pedido.Total));
        Assert.DoesNotContain(r.Pedido.Itens, i => i.Id == bebida);
        Assert.Equal(1000m - 450.50m, (await c.Gerente.Obter<CartaoDto>($"/api/cartoes/{cartao.Id}")).Saldo);
        await c.Gerente.Post($"/api/pedidos/{pedido.Id}/estornar",
            new EstornarPedido(c.Sessao.Id, c.Metodos[ServicoCartoes.CodigoMetodo], "Devolveu o resto", r.Pedido.RowVersion)).Esperar(HttpStatusCode.OK);
        Assert.Equal(1000m, (await c.Gerente.Obter<CartaoDto>($"/api/cartoes/{cartao.Id}")).Saldo);
    }

    [Fact]
    public async Task Devolver_exige_permissao_caixa_com_dinheiro_e_pedido_pago()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2));
        var item = pedido.Itens[0].Id;
        await DevolverAsync(c, pedido, "DINHEIRO", true, null, (item, 1)).Esperar(HttpStatusCode.UnprocessableEntity); // ainda aberto
        pedido = await (await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", 901m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        await DevolverAsync(c, pedido, "DINHEIRO", true, null, (item, 3)).Esperar(HttpStatusCode.UnprocessableEntity);
        await DevolverAsync(c, pedido, "DINHEIRO", true, null, (item, 2)).Esperar(HttpStatusCode.UnprocessableEntity);
        await DevolverAsync(c, pedido, ServicoCartoes.CodigoMetodo, true, null, (item, 1)).Esperar(HttpStatusCode.UnprocessableEntity); // não pagou com cartão
        var (garcom, _) = await app.ClienteAutenticadoAsync(Application.Seguranca.PerfisPadrao.Garcom);
        await garcom.PostComChave($"/api/pedidos/{pedido.Id}/devolver", CenarioVenda.Chave(),
            new DevolverProdutos(c.Sessao.Id, c.Metodos["DINHEIRO"], "Cliente devolveu", pedido.RowVersion, [new LinhaSeparar(item, 1)])).Esperar(HttpStatusCode.Forbidden);
        Assert.Equal(901m, (await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{pedido.Id}")).Total); // nada mudou
    }

    [Fact]
    public async Task Factura_com_baixa_de_stock_e_nota_de_credito_que_o_repoe()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var artigo = await FichaAsync(c.Prato.Id, 0.333m, 2m);
        var cliente = await (await c.Gerente.Post("/api/clientes", new GuardarCliente(TipoCliente.Empresa, ExtensoesHttp.Unico("Empresa "), null, null, null, null, null, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<ClienteDto>();
        NovoDocumento Corpo(decimal q, bool stock) => new(cliente.Id, null, null, null, null, null,
            [new NovaLinhaDocumento(c.Prato.Id, null, q, null, null, null), new NovaLinhaDocumento(null, "Transporte", 1, 100m, null, null)], stock);

        // Sem a opção, nada muda no stock; com stock insuficiente a factura não é emitida.
        await c.Gerente.PostComChave("/api/documentos/facturas", CenarioVenda.Chave(), Corpo(3, false)).Esperar(HttpStatusCode.Created);
        Assert.Equal(2m, await SaldoAsync(artigo));
        await c.Gerente.PostComChave("/api/documentos/facturas", CenarioVenda.Chave(), Corpo(50, true)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(2m, await SaldoAsync(artigo));

        var factura = await (await c.Gerente.PostComChave("/api/documentos/facturas", CenarioVenda.Chave(), Corpo(3, true)).Esperar(HttpStatusCode.Created)).Ler<DocumentoDto>();
        Assert.True(factura.StockBaixado);
        Assert.Equal(2m - 0.999m, await SaldoAsync(artigo));

        var linha = factura.Linhas.Single(l => l.ProdutoId == c.Prato.Id).Id;
        async Task CreditarAsync(decimal q, bool repor) => await c.Gerente.PostComChave("/api/documentos/notas-credito", CenarioVenda.Chave(),
            new NovaNotaCredito(factura.Id, "Devolução", [new LinhaCredito(linha, q)], repor)).Esperar(HttpStatusCode.Created);
        await CreditarAsync(1, false); // estragado: não volta
        Assert.Equal(2m - 0.999m, await SaldoAsync(artigo));
        await CreditarAsync(1, true);
        Assert.Equal(2m - 0.666m, await SaldoAsync(artigo));
        await CreditarAsync(1, true);
        Assert.Equal(2m - 0.333m, await SaldoAsync(artigo));
    }
}
