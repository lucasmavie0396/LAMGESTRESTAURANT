using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Acompanhamentos por categoria: os pratos da categoria (e das subcategorias), mesmo os criados depois, pedem o grupo; as excepções
/// não; o servidor valida a escolha ao lançar; apagar a categoria tira-a do grupo.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class AcompanhamentosCategoriaTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Pratos_da_categoria_e_subcategorias_pedem_o_grupo_menos_as_excepcoes()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        async Task<CategoriaDto> CategoriaAsync(int? pai) =>
            await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Cat "), null, pai, null, null, 0)).Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();
        async Task<ProdutoDto> PratoAsync(int categoria) =>
            await (await g.Post("/api/produtos", new GuardarProduto(Unico("AP", 10), null, Unico("Prato ", 14), null, categoria, TipoProduto.Restaurante,
                300m, 100m, null, null, true, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        var grelhados = await CategoriaAsync(null);
        var peixe = await CategoriaAsync(grelhados.Id);
        var outra = await CategoriaAsync(null);
        var frango = await PratoAsync(grelhados.Id);
        var sopa = await PratoAsync(grelhados.Id);
        var fora = await PratoAsync(outra.Id);

        GuardarGrupoAcompanhamentos Dados(string nome, IReadOnlyList<int> pratos, IReadOnlyList<int>? categorias, IReadOnlyList<int>? excepcoes) =>
            new(nome, 1, 1, [new GuardarOpcaoAcompanhamento(null, "Arroz", null), new GuardarOpcaoAcompanhamento(null, "Batata", null)],
                pratos, categorias, excepcoes);
        var nome = Unico("Guarnição ", 30);

        // Um prato não pode estar nos pratos e nas excepções; excepções sem categorias não servem.
        var ambos = await g.Post("/api/acompanhamentos", Dados(nome, [sopa.Id], [grelhados.Id], [sopa.Id])).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("está nos pratos e nas excepções", await ambos.Content.ReadAsStringAsync());
        await g.Post("/api/acompanhamentos", Dados(nome, [], null, [sopa.Id])).Esperar(HttpStatusCode.UnprocessableEntity);

        var grupo = await (await g.Post("/api/acompanhamentos", Dados(nome, [], [grelhados.Id], [sopa.Id])).Esperar(HttpStatusCode.Created))
            .Ler<GrupoAcompanhamentosDto>();
        var categoria = Assert.Single(grupo.Categorias!);
        Assert.Equal((grelhados.Id, grelhados.Nome, 2), (categoria.Id, categoria.Nome, categoria.Pratos));
        Assert.Equal([sopa.Id], grupo.Excepcoes!.Select(e => e.Id));

        // Prato criado depois numa subcategoria também pede o grupo; a excepção e o de outra categoria não.
        var robalo = await PratoAsync(peixe.Id);
        async Task<bool> Pede(ProdutoDto p) => (await g.Obter<ProdutoDto>($"/api/produtos/{p.Id}")).TemAcompanhamentos;
        Assert.True(await Pede(frango));
        Assert.True(await Pede(robalo));
        Assert.False(await Pede(sopa));
        Assert.False(await Pede(fora));
        Assert.Equal(grupo.Id, Assert.Single(await g.Obter<List<GrupoPos>>($"/api/acompanhamentos/produto/{robalo.Id}")).Id);
        Assert.Empty(await g.Obter<List<GrupoPos>>($"/api/acompanhamentos/produto/{sopa.Id}"));

        // O servidor exige a escolha no prato da subcategoria e aceita a sopa sem nada.
        Task<HttpResponseMessage> Lancar(ProdutoDto p, params int[] opcoes) => g.PostComChave("/api/pedidos", CenarioVenda.Chave(),
            new NovoPedido(TipoPedido.Balcao, null, null, null, 0, null, null, null, false, [new NovoItem(p.Id, 1, null, opcoes)]));
        await Lancar(robalo).Esperar(HttpStatusCode.UnprocessableEntity);
        var pedido = await (await Lancar(robalo, grupo.Opcoes.Single(o => o.Nome == "Batata").Id).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        Assert.Equal("Batata", Assert.Single(pedido.Itens).Acompanhamentos);
        await Lancar(sopa).Esperar(HttpStatusCode.Created);

        // Apagar a subcategoria e a categoria tira-as do grupo (os pratos passam para outra categoria e deixam de pedir).
        await g.DeleteAsync($"/api/categorias/{peixe.Id}?moverPara={outra.Id}").Esperar(HttpStatusCode.NoContent);
        Assert.False(await Pede(robalo));
        await g.DeleteAsync($"/api/categorias/{grelhados.Id}?moverPara={outra.Id}").Esperar(HttpStatusCode.NoContent);
        var depois = (await g.Obter<List<GrupoAcompanhamentosDto>>("/api/acompanhamentos?incluirInactivos=true")).Single(x => x.Id == grupo.Id);
        Assert.Empty(depois.Categorias!);
        Assert.False(await Pede(frango));
        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "acompanhamentos.criar" && a.EntidadeId == grupo.Id.ToString() && a.Detalhes!.Contains("Categorias")));
    }
}
