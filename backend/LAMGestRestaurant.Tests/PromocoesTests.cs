using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Vendas;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Promoções por datas e horário: aplicam-se sozinhas ao lançar (a de menor preço), o desconto fica na linha e acompanha as
/// quantidades («leve 2 pague 1»); fora do período, do tipo de venda ou do produto não se aplicam.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PromocoesTests(AplicacaoTeste app)
{
    private static DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));

    private static async Task<ProdutoDto> ProdutoAsync(CenarioVenda c, decimal preco) =>
        await (await c.Gerente.Post("/api/produtos", new GuardarProduto(Unico("PR", 10), null, Unico("Sumo ", 14), null, c.Prato.CategoriaId, TipoProduto.Bar,
            preco, 10m, null, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();

    /// <summary>Promoção do dia todo, hoje, só para o produto indicado.</summary>
    private static async Task<PromocaoDto> PromocaoAsync(CenarioVenda c, int produtoId, TipoPromocao tipo, decimal valor = 0, int? leve = null, int? pague = null,
        int modos = 0, DateOnly? de = null, DateOnly? ate = null, string inicio = "00:00", string fim = "00:00") =>
        await (await c.Gerente.Post("/api/promocoes", new GuardarPromocao(Unico("Promo "), tipo, valor, leve, pague, de ?? Hoje(), ate ?? Hoje(), inicio, fim, 0, modos,
            [produtoId], null, null)).Esperar(HttpStatusCode.OK)).Ler<PromocaoDto>();

    private static Task<PedidoDto> BalcaoAsync(CenarioVenda c, params (int Produto, decimal Qtd)[] itens) =>
        c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Balcao, null, null, null, 0, null, null, null, false,
            [.. itens.Select(i => new NovoItem(i.Produto, i.Qtd, null))])).Esperar(HttpStatusCode.Created).ContinueWith(t => t.Result.Ler<PedidoDto>()).Unwrap();

    [Fact]
    public void Horario_que_passa_a_meia_noite_conta_no_dia_em_que_comecou()
    {
        var p = new Promocao { DataInicio = new DateOnly(2026, 12, 4), DataFim = new DateOnly(2026, 12, 4), HoraInicio = new TimeOnly(22, 0), HoraFim = new TimeOnly(2, 0) };
        Assert.True(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 4, 23, 0, 0)));
        Assert.True(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 5, 1, 30, 0)));   // madrugada de sábado: ainda a de sexta
        Assert.False(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 5, 2, 0, 0)));
        Assert.False(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 4, 21, 59, 0)));
        Assert.False(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 4, 1, 0, 0)));    // madrugada de sexta = promoção de quinta
        p.DiasSemana = 1 << 5; // só ao sábado
        Assert.False(ServicoPromocoes.EmVigor(p, new DateTime(2026, 12, 4, 23, 0, 0)));
    }

    [Fact]
    public void Leve_dois_pague_um_desconta_as_unidades_oferecidas_pelas_quantidades_do_pedido()
    {
        var pedido = new Pedido();
        PedidoItem Item(int id, decimal qtd) => new()
        {
            Id = id, ProdutoId = 7, PrecoUnitario = 50m, Quantidade = qtd, PromocaoId = 1, PromocaoTipo = TipoPromocao.LeveXPagueY, PromocaoLeve = 2, PromocaoPague = 1,
        };
        pedido.Itens.AddRange([Item(1, 1), Item(2, 2)]); // 3 unidades → 1 oferecida
        CalculoPedido.Recalcular(pedido);
        Assert.Equal((50m, 0m, 100m), (pedido.Itens[0].Desconto, pedido.Itens[1].Desconto, pedido.Total));
        pedido.Itens[0].Quantidade = 2; // 4 unidades → 2 oferecidas
        CalculoPedido.Recalcular(pedido);
        Assert.Equal(100m, pedido.Total);
    }

    [Fact]
    public async Task Promocao_aplica_se_sozinha_ao_lancar_e_aparece_no_relatorio()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var sumo = await ProdutoAsync(c, 100m);
        var outro = await ProdutoAsync(c, 100m);

        // Duas promoções válidas: aplica-se a de menor preço (70), não se acumulam.
        await PromocaoAsync(c, sumo.Id, TipoPromocao.DescontoPercentagem, 20m);
        var especial = await PromocaoAsync(c, sumo.Id, TipoPromocao.PrecoEspecial, 70m);
        // Fora do período e só para Delivery: não se aplicam.
        await PromocaoAsync(c, outro.Id, TipoPromocao.DescontoValor, 30m, de: Hoje().AddDays(1), ate: Hoje().AddDays(5));
        await PromocaoAsync(c, outro.Id, TipoPromocao.DescontoValor, 40m, modos: 8);

        var pedido = await BalcaoAsync(c, (sumo.Id, 2), (outro.Id, 1));
        var linha = pedido.Itens.Single(i => i.ProdutoId == sumo.Id);
        Assert.Equal((100m, 60m, 140m, especial.Nome), (linha.PrecoUnitario, linha.Desconto, linha.Total, linha.Promocao));
        Assert.Null(pedido.Itens.Single(i => i.ProdutoId == outro.Id).Promocao);
        Assert.Equal(240m, pedido.Total);

        // O POS vê o preço promocional do produto.
        var agora = await c.Gerente.Obter<List<PromocaoProdutoAgora>>("/api/promocoes/agora?tipo=Balcao");
        Assert.Equal(especial.Id, Assert.Single(agora, a => a.ProdutoId == sumo.Id).PromocaoId);
        Assert.DoesNotContain(agora, a => a.ProdutoId == outro.Id);

        // Leve 2 pague 1 no pedido, recalculado ao mudar a quantidade.
        var combo = await ProdutoAsync(c, 50m);
        await PromocaoAsync(c, combo.Id, TipoPromocao.LeveXPagueY, leve: 2, pague: 1);
        var p2 = await BalcaoAsync(c, (combo.Id, 3));
        Assert.Equal(100m, p2.Total); // 3 unidades, 1 oferecida
        var item = p2.Itens.Single();
        p2 = await (await c.Gerente.Put($"/api/pedidos/{p2.Id}/itens/{item.Id}", new { quantidade = 4, observacoes = (string?)null, rowVersion = p2.RowVersion })
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(100m, p2.Total);

        // Pago, aparece no relatório de vendas por promoção.
        await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        var rel = await c.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?desde={Hoje():yyyy-MM-dd}&ate={Hoje():yyyy-MM-dd}");
        Assert.Contains(rel.PorPromocao!, v => v.Promocao == especial.Nome && v.Desconto == 60m && v.Quantidade == 2);

        // Só quem gere promoções as cria.
        var (caixa, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        Assert.Equal(HttpStatusCode.Forbidden, (await caixa.Post("/api/promocoes", new GuardarPromocao("X", TipoPromocao.DescontoValor, 1, null, null, Hoje(), Hoje(),
            "00:00", "00:00", 0, 0, [sumo.Id], null, null))).StatusCode);
    }
}
