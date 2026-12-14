using System.Net;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Categorias só em certos postos: o POS desse posto não as mostra e o servidor recusa vender os produtos delas lá.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class CategoriasPostosTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Categoria_so_aparece_e_so_se_vende_nos_postos_escolhidos()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var iva = (await g.Obter<List<TaxaImpostoDto>>("/api/catalogo/taxas")).Single(t => t.Percentagem == 16m).Id;
        var a = await (await g.Post("/api/terminais", new GuardarTerminal(Unico("PA "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        var b = await (await g.Post("/api/terminais", new GuardarTerminal(Unico("PB "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();

        var garrafeira = await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Garrafeira "), null, null, null, null, 0, Postos: [a.Id]))
            .Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();
        Assert.Equal([a.Id], garrafeira.Postos!);
        // A subcategoria não tem postos próprios, mas respeita os da principal.
        var tintos = await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Tintos "), null, garrafeira.Id, null, null, 0))
            .Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();
        var vinho = await (await g.Post("/api/produtos", new GuardarProduto(Unico("VT", 10), null, "Vinho tinto", null, tintos.Id,
            TipoProduto.Bar, 900m, 400m, iva, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();

        // Listas do POS: no posto B não aparecem; no A aparecem; a gestão (sem pos) vê tudo; as outras categorias aparecem em todos.
        async Task<List<int>> CategoriasPos(int posto) => [.. (await g.Obter<List<CategoriaDto>>($"/api/categorias?pos=true&terminalId={posto}")).Select(x => x.Id)];
        async Task<bool> ProdutoNoPos(int posto) =>
            (await g.Obter<Pagina<ProdutoDto>>($"/api/produtos?pos=true&activo=true&pesquisa={vinho.Codigo}&terminalId={posto}")).Itens.Any(p => p.Id == vinho.Id);
        Assert.DoesNotContain(garrafeira.Id, await CategoriasPos(b.Id));
        Assert.DoesNotContain(tintos.Id, await CategoriasPos(b.Id));
        Assert.Contains(c.Bebida.CategoriaId, await CategoriasPos(b.Id));
        Assert.Contains(tintos.Id, await CategoriasPos(a.Id));
        Assert.Contains(await g.Obter<List<CategoriaDto>>($"/api/categorias?terminalId={b.Id}"), x => x.Id == garrafeira.Id);
        Assert.False(await ProdutoNoPos(b.Id));
        Assert.True(await ProdutoNoPos(a.Id));
        Assert.Contains((await g.Obter<Pagina<ProdutoDto>>($"/api/produtos?pos=true&pesquisa={vinho.Codigo}")).Itens, p => p.Id == vinho.Id);

        // O servidor recusa vender o vinho no posto B, ao abrir o pedido e ao acrescentar; o resto vende-se.
        NovoPedido Novo(int produto, int? posto) => new(TipoPedido.TakeAway, null, null, null, 0, null, null, null, false, [new NovoItem(produto, 1, null)], TerminalId: posto);
        var recusa = await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Novo(vinho.Id, b.Id)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Vinho tinto não se vende neste posto", await recusa.Content.ReadAsStringAsync());
        var pedido = await (await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Novo(c.Bebida.Id, b.Id)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        await g.Post($"/api/pedidos/{pedido.Id}/itens", new AdicionarItens([new NovoItem(vinho.Id, 1, null)], pedido.RowVersion, b.Id)).Esperar(HttpStatusCode.UnprocessableEntity);
        // O mesmo pedido, no posto A, já pode levar o vinho (a conta aberta no B continua a ser de qualquer posto).
        pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/itens", new AdicionarItens([new NovoItem(vinho.Id, 1, null)], pedido.RowVersion, a.Id))
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Contains(pedido.Itens, i => i.ProdutoId == vinho.Id);

        // Editar sem postos mantém-nos; lista vazia volta a «todos»; posto inexistente é recusado; a mudança fica auditada.
        GuardarCategoria Editar(IReadOnlyList<int>? postos) => new(garrafeira.Nome, null, null, null, null, 0, Postos: postos);
        Assert.Equal([a.Id], (await (await g.Put($"/api/categorias/{garrafeira.Id}", Editar(null)).Esperar(HttpStatusCode.OK)).Ler<CategoriaDto>()).Postos!);
        await g.Put($"/api/categorias/{garrafeira.Id}", Editar([int.MaxValue])).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Empty((await (await g.Put($"/api/categorias/{garrafeira.Id}", Editar([])).Esperar(HttpStatusCode.OK)).Ler<CategoriaDto>()).Postos!);
        Assert.Contains(tintos.Id, await CategoriasPos(b.Id));
        Assert.True(await ProdutoNoPos(b.Id));
        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "categoria.postos" && r.EntidadeId == garrafeira.Id.ToString()));
    }
}
