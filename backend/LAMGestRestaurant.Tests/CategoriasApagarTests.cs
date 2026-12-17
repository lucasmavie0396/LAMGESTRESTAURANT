using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Vendas;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Apagar categorias e subcategorias: subcategorias primeiro, fora de promoções; os produtos (mesmo já vendidos) passam para outra
/// categoria; só quem gere produtos; auditado.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class CategoriasApagarTests(AplicacaoTeste app)
{
    private static async Task<CategoriaDto> CategoriaAsync(HttpClient g, int? pai = null) =>
        await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Cat "), null, pai, null, null, 0)).Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();

    [Fact]
    public async Task Apaga_a_subcategoria_e_depois_a_categoria_passando_os_produtos_vendidos_para_outra()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var principal = await CategoriaAsync(g);
        var sub = await CategoriaAsync(g, principal.Id);
        var destino = await CategoriaAsync(g);
        var produto = await (await g.Post("/api/produtos", new GuardarProduto(Unico("CA", 10), null, Unico("Sumo ", 14), null, sub.Id, TipoProduto.Bar,
            80m, 30m, null, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        // Vendido: a venda guarda o produto, não a categoria; continua igual depois de apagar.
        var pedido = await (await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Balcao, null, null, null, 0, null, null, null, false,
            [new NovoItem(produto.Id, 2m, null)])).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();

        // Quem não gere produtos não apaga; com subcategorias, nem o gerente.
        var (caixa, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        await caixa.DeleteAsync($"/api/categorias/{sub.Id}?moverPara={destino.Id}").Esperar(HttpStatusCode.Forbidden);
        var comSub = await g.DeleteAsync($"/api/categorias/{principal.Id}").Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("apague-as primeiro", await comSub.Content.ReadAsStringAsync());

        // Com produtos é preciso dizer para onde passam (nem a própria, nem uma inexistente).
        Assert.Equal(1, (await g.Obter<List<CategoriaDto>>("/api/categorias?incluirInactivas=true")).Single(x => x.Id == sub.Id).NumeroProdutos);
        var semDestino = await g.DeleteAsync($"/api/categorias/{sub.Id}").Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("1 produto(s)", await semDestino.Content.ReadAsStringAsync());
        await g.DeleteAsync($"/api/categorias/{sub.Id}?moverPara={sub.Id}").Esperar(HttpStatusCode.UnprocessableEntity);

        await g.DeleteAsync($"/api/categorias/{sub.Id}?moverPara={destino.Id}").Esperar(HttpStatusCode.NoContent);
        await g.DeleteAsync($"/api/categorias/{principal.Id}").Esperar(HttpStatusCode.NoContent);

        Assert.Equal(destino.Id, (await g.Obter<ProdutoDto>($"/api/produtos/{produto.Id}")).CategoriaId);
        var categorias = await g.Obter<List<CategoriaDto>>("/api/categorias?incluirInactivas=true");
        Assert.DoesNotContain(categorias, x => x.Id == sub.Id || x.Id == principal.Id);
        Assert.Equal(pedido.Total, (await g.Obter<PedidoDto>($"/api/pedidos/{pedido.Id}")).Total);
        await using var db = app.CriarContexto();
        var registo = await db.RegistosAuditoria.SingleAsync(a => a.Accao == "categoria.apagar" && a.EntidadeId == sub.Id.ToString());
        Assert.Contains(destino.Nome, registo.Detalhes);
        await g.DeleteAsync($"/api/categorias/{principal.Id}").Esperar(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Categoria_numa_promocao_nao_se_apaga()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var categoria = await CategoriaAsync(g);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var nome = Unico("Promo ");
        await g.Post("/api/promocoes", new GuardarPromocao(nome, TipoPromocao.DescontoPercentagem, 10, null, null, hoje, hoje.AddDays(5), "00:00", "00:00", 0, 0,
            null, [categoria.Id], null)).Esperar(HttpStatusCode.OK);
        var r = await g.DeleteAsync($"/api/categorias/{categoria.Id}").Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains(nome, await r.Content.ReadAsStringAsync());
    }
}
