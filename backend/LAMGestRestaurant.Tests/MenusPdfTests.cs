using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// PDF dos menus gerado no servidor, no papel escolhido: o navegador do servidor abre a página de impressão com uma ficha de
/// curta duração, que só serve para esse menu, e recebe o menu com as fotografias dentro.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class MenusPdfTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Pdf_no_papel_escolhido_com_ficha_que_so_abre_esse_menu()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var categoria = await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Pdf "), null, null, null, null, 0))
            .Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();
        var produto = await (await g.Post("/api/produtos", new GuardarProduto(Unico("PDF", 10), null, "Camarão grelhado", null, categoria.Id,
            TipoProduto.Restaurante, 1250m, 0m, null, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        var imagem = Guid.NewGuid();
        await using (var db = app.CriarContexto())
        {
            db.ImagensProduto.Add(new ImagemProduto { Id = imagem, TipoConteudo = "image/png", Dados = [1, 2, 3], CriadoEmUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await db.Produtos.Where(p => p.Id == produto.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.ImagemUrl, $"/api/imagens/{imagem:N}"));
        }
        var dados = new GuardarMenu(Unico("Almoço/PDF "), "Ementa", null, ModeloMenu.Escuro, PapelMenu.A4, true, true, false, true, null, false, [categoria.Id], []);
        var menu = await (await g.Post("/api/menus", dados).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        var outro = await (await g.Post("/api/menus", dados with { Nome = Unico("Outro ") }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();

        var resposta = await g.GetAsync($"/api/menus/{menu.Id}/pdf?papel=A3").Esperar(HttpStatusCode.OK);
        Assert.Equal("application/pdf", resposta.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(" A3.pdf", resposta.Content.Headers.ContentDisposition?.FileNameStar ?? resposta.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.StartsWith("%PDF", await resposta.Content.ReadAsStringAsync());

        var endereco = app.NavegadorPdf.Enderecos.Last(e => e.AbsolutePath == $"/menu/imprimir/{menu.Id}");
        var consulta = System.Web.HttpUtility.ParseQueryString(endereco.Query);
        Assert.Equal("A3", consulta["papel"]);
        var ficha = consulta["ficha"]!;

        // Sem papel, o do menu.
        await g.GetAsync($"/api/menus/{menu.Id}/pdf").Esperar(HttpStatusCode.OK);
        Assert.Equal("A4", System.Web.HttpUtility.ParseQueryString(app.NavegadorPdf.Enderecos.Last(e => e.AbsolutePath == $"/menu/imprimir/{menu.Id}").Query)["papel"]);

        // O navegador do servidor não tem sessão: lê o menu com a ficha, com a fotografia dentro.
        var anonimo = app.CreateClient();
        var gerado = await (await anonimo.GetAsync($"/api/menus/{menu.Id}/gerado-pdf?ficha={Uri.EscapeDataString(ficha)}").Esperar(HttpStatusCode.OK)).Ler<MenuGerado>();
        var item = Assert.Single(Assert.Single(gerado.Seccoes).Itens);
        Assert.Equal("data:image/png;base64,AQID", item.Imagem);

        // A ficha não abre outro menu, nem serve alterada ou em falta.
        await anonimo.GetAsync($"/api/menus/{outro.Id}/gerado-pdf?ficha={Uri.EscapeDataString(ficha)}").Esperar(HttpStatusCode.NotFound);
        await anonimo.GetAsync($"/api/menus/{menu.Id}/gerado-pdf?ficha=xyz").Esperar(HttpStatusCode.NotFound);
        await anonimo.GetAsync($"/api/menus/{menu.Id}/gerado-pdf").Esperar(HttpStatusCode.NotFound);
        // Sem sessão não se pede o PDF.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync($"/api/menus/{menu.Id}/pdf")).StatusCode);
    }
}
