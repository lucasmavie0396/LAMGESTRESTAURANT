using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Modelos novos de menu (barra lateral, lista de preços, …) e a opção «Ajustar à página» gravam-se e chegam ao desenho.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class MenusModelosTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Modelos_novos_e_ajustar_a_pagina_gravam_e_chegam_ao_menu_gerado()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var categoria = await (await g.Post("/api/categorias", new GuardarCategoria(Unico("Modelos "), null, null, null, null, 0))
            .Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();
        var dados = new GuardarMenu(Unico("Capulana "), "Ementa", null, ModeloMenu.Capulana, PapelMenu.A5, true, false, false, true, null, false,
            [categoria.Id], [], AjustarPagina: true);
        var menu = await (await g.Post("/api/menus", dados).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal((ModeloMenu.Capulana, PapelMenu.A5, true), (menu.Modelo, menu.Papel, menu.AjustarPagina));
        var gerado = await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado");
        Assert.Equal((ModeloMenu.Capulana, true), (gerado.Modelo, gerado.AjustarPagina));

        foreach (var modelo in new[] { ModeloMenu.BarraLateral, ModeloMenu.ListaPrecos, ModeloMenu.FotosLista, ModeloMenu.Gourmet, ModeloMenu.Bistro })
        {
            var editado = await (await g.Put($"/api/menus/{menu.Id}", dados with { Modelo = modelo, AjustarPagina = false }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
            Assert.Equal((modelo, false), (editado.Modelo, editado.AjustarPagina));
        }
        Assert.False((await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado")).AjustarPagina);
    }
}
