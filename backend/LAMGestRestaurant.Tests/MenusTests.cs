using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Menus do restaurante: categorias escolhidas (as subcategorias só com a de cima), produtos de fora, esgotados, preços da
/// tabela e o endereço público (QR) que só abre menus públicos e activos com a chave em vigor.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class MenusTests(AplicacaoTeste app)
{
    private static GuardarMenu Menu(string nome, IReadOnlyList<int> categorias, IReadOnlyList<int>? ocultos = null, int? tabela = null, bool publico = false) =>
        new(nome, "Ementa", "Preços com IVA", ModeloMenu.Escuro, PapelMenu.A4, true, false, true, true, tabela, publico, categorias, ocultos ?? []);

    private static async Task<CategoriaDto> CategoriaAsync(HttpClient c, string nome, int? pai = null, int ordem = 0) =>
        await (await c.Post("/api/categorias", new GuardarCategoria(Unico(nome), null, pai, null, null, ordem)).Esperar(HttpStatusCode.Created)).Ler<CategoriaDto>();

    private static async Task<ProdutoDto> ProdutoAsync(HttpClient c, int categoria, string nome, decimal preco, params PrecoTabelaProduto[] precos) =>
        await (await c.Post("/api/produtos", new GuardarProduto(Unico("MN", 10), null, nome, "Descrição de " + nome, categoria, TipoProduto.Restaurante,
            preco, 0m, null, null, false, true, null, Precos: precos)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();

    [Fact]
    public async Task Menu_gerado_mostra_as_categorias_escolhidas_sem_os_produtos_de_fora_e_com_os_precos_da_tabela()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var tabela = await (await g.Post("/api/tabelas-preco", new GuardarTabelaPreco(Unico("Menu "), null)).Esperar(HttpStatusCode.OK)).Ler<TabelaPrecoDto>();
        var pratos = await CategoriaAsync(g, "Pratos ", ordem: 1);
        var mariscos = await CategoriaAsync(g, "Mariscos ", pratos.Id);
        var carnes = await CategoriaAsync(g, "Carnes ", pratos.Id);
        var bebidas = await CategoriaAsync(g, "Bebidas ", ordem: 2);
        var interno = await CategoriaAsync(g, "Interno ", bebidas.Id);
        var camarao = await ProdutoAsync(g, mariscos.Id, "Camarão", 1250m, new PrecoTabelaProduto(tabela.Id, 1400m));
        var lagosta = await ProdutoAsync(g, mariscos.Id, "Lagosta", 3000m);
        var esgotado = await ProdutoAsync(g, mariscos.Id, "Lulas", 700m);
        var frango = await ProdutoAsync(g, carnes.Id, "Frango", 550m);
        var cerveja = await ProdutoAsync(g, bebidas.Id, "Cerveja", 90m);
        await ProdutoAsync(g, interno.Id, "Água interna", 0m);
        await g.Post($"/api/produtos/{esgotado.Id}/disponibilidade", new AlterarDisponibilidade(false)).Esperar(HttpStatusCode.OK);

        // «Pratos», «Mariscos» e «Bebidas» escolhidas; «Carnes» e «Interno» não; a lagosta fica de fora.
        var menu = await (await g.Post("/api/menus", Menu(Unico("Jantar "), [pratos.Id, mariscos.Id, bebidas.Id], [lagosta.Id], tabela.Id))
            .Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal((ModeloMenu.Escuro, tabela.Nome, 32), (menu.Modelo, menu.TabelaPreco, menu.ChavePublica.Length));

        var gerado = await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado");
        Assert.Null(gerado.ChavePublica);
        var seccoes = gerado.Seccoes.ToDictionary(s => s.CategoriaId);
        Assert.False(seccoes.ContainsKey(pratos.Id)); // sem produtos próprios
        Assert.False(seccoes.ContainsKey(carnes.Id));
        Assert.Equal([pratos.Nome], seccoes[mariscos.Id].Caminho);
        var item = Assert.Single(seccoes[mariscos.Id].Itens); // sem a lagosta (de fora) nem as lulas (esgotadas)
        Assert.Equal((camarao.Id, 1400m, "Descrição de Camarão"), (item.Id, item.Preco, item.Descricao));
        Assert.Equal(90m, Assert.Single(seccoes[cerveja.CategoriaId].Itens).Preco);
        Assert.True(gerado.Seccoes.ToList().FindIndex(s => s.CategoriaId == mariscos.Id) < gerado.Seccoes.ToList().FindIndex(s => s.CategoriaId == bebidas.Id));

        // Subcategoria só aparece com a de cima: tirar «Pratos» esconde «Mariscos»; e mostrar esgotados traz as lulas.
        var sem = Menu(menu.Nome, [mariscos.Id, carnes.Id, bebidas.Id], [lagosta.Id], tabela.Id) with { EsconderIndisponiveis = false };
        await g.Put($"/api/menus/{menu.Id}", sem).Esperar(HttpStatusCode.OK);
        Assert.DoesNotContain((await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado")).Seccoes, s => s.CategoriaId == mariscos.Id);
        var com = await (await g.Put($"/api/menus/{menu.Id}", sem with { Categorias = [pratos.Id, mariscos.Id, carnes.Id] }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal(new[] { carnes.Id, mariscos.Id, pratos.Id }.Order(), com.Categorias.Order());
        var itens = (await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado")).Seccoes.SelectMany(s => s.Itens).Select(i => i.Id).ToList();
        Assert.Contains(esgotado.Id, itens);
        Assert.Contains(frango.Id, itens);
        Assert.DoesNotContain(lagosta.Id, itens);
        Assert.DoesNotContain(cerveja.Id, itens);

        // Pré-visualização: mostra o que ficaria, sem gravar.
        var antes = await g.Obter<List<MenuDto>>("/api/menus");
        var previa = await (await g.Post($"/api/menus/pre-visualizar?id={menu.Id}", sem with { Categorias = [bebidas.Id] }).Esperar(HttpStatusCode.OK)).Ler<MenuGerado>();
        Assert.Equal([bebidas.Id], previa.Seccoes.Select(s => s.CategoriaId));
        Assert.Equal(antes.Single(m => m.Id == menu.Id).Categorias.Order(), (await g.Obter<List<MenuDto>>("/api/menus")).Single(m => m.Id == menu.Id).Categorias.Order());

        // Regras: nome repetido, sem categorias, tabela inexistente; quem só vê produtos não cria.
        await g.Post("/api/menus", Menu(menu.Nome, [pratos.Id])).Esperar(HttpStatusCode.Conflict);
        await g.Post("/api/menus", Menu(Unico("Vazio "), [])).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Post("/api/menus", Menu(Unico("Tab "), [pratos.Id], tabela: int.MaxValue)).Esperar(HttpStatusCode.UnprocessableEntity);
        var leitor = await app.ClienteComPermissoesAsync(Permissoes.ProdutosVer);
        await leitor.Post("/api/menus", Menu(Unico("Leitor "), [pratos.Id])).Esperar(HttpStatusCode.Forbidden);
        Assert.Contains(await leitor.Obter<List<MenuDto>>("/api/menus"), m => m.Id == menu.Id);

        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "menu.criar" && r.EntidadeId == menu.Id.ToString()));
        Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "menu.editar" && r.EntidadeId == menu.Id.ToString()));
    }

    [Fact]
    public async Task Endereco_publico_so_abre_menus_publicos_e_activos_com_a_chave_em_vigor()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var anonimo = app.CreateClient();
        var cat = await CategoriaAsync(g, "Petiscos ");
        var produto = await ProdutoAsync(g, cat.Id, "Chamuças", 200m);
        var menu = await (await g.Post("/api/menus", Menu(Unico("Bar "), [cat.Id]))).Ler<MenuDto>();

        // Privado: sem sessão não abre (nem a lista de menus).
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync($"/api/menus/publico/{menu.ChavePublica}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync("/api/menus")).StatusCode);

        menu = await (await g.Put($"/api/menus/{menu.Id}", Menu(menu.Nome, [cat.Id], publico: true)).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        var publico = await anonimo.Obter<MenuGerado>($"/api/menus/publico/{menu.ChavePublica}");
        Assert.Equal(menu.ChavePublica, publico.ChavePublica);
        Assert.Equal(200m, Assert.Single(Assert.Single(publico.Seccoes).Itens).Preco);
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync($"/api/menus/publico/{menu.ChavePublica}/imagens/{Guid.NewGuid()}")).StatusCode);

        // Imagem do produto: servida pelo endereço do menu; uma imagem que não é do menu não.
        Guid imagem = Guid.NewGuid(), outra = Guid.NewGuid();
        await using (var db = app.CriarContexto())
        {
            db.ImagensProduto.AddRange(
                new ImagemProduto { Id = imagem, TipoConteudo = "image/png", Dados = [1, 2, 3], CriadoEmUtc = DateTime.UtcNow },
                new ImagemProduto { Id = outra, TipoConteudo = "image/png", Dados = [4], CriadoEmUtc = DateTime.UtcNow });
            (await db.Produtos.SingleAsync(p => p.Id == produto.Id)).ImagemUrl = $"/api/imagens/{imagem:N}";
            await db.SaveChangesAsync();
        }
        publico = await anonimo.Obter<MenuGerado>($"/api/menus/publico/{menu.ChavePublica}");
        var endereco = Assert.Single(Assert.Single(publico.Seccoes).Itens).Imagem!;
        Assert.Equal($"/api/menus/publico/{menu.ChavePublica}/imagens/{imagem:N}", endereco);
        Assert.Equal([1, 2, 3], await anonimo.GetByteArrayAsync(endereco));
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync($"/api/menus/publico/{menu.ChavePublica}/imagens/{outra:N}")).StatusCode);

        // Nova chave: a antiga deixa de abrir. Desactivado: nada abre.
        var nova = await (await g.Post($"/api/menus/{menu.Id}/nova-chave", new { }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.NotEqual(menu.ChavePublica, nova.ChavePublica);
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync($"/api/menus/publico/{menu.ChavePublica}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonimo.GetAsync($"/api/menus/publico/{nova.ChavePublica}")).StatusCode);
        await g.Post($"/api/menus/{menu.Id}/activo", new AlterarActivo(false, null)).Esperar(HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync($"/api/menus/publico/{nova.ChavePublica}")).StatusCode);
        Assert.DoesNotContain(await g.Obter<List<MenuDto>>("/api/menus"), m => m.Id == menu.Id);
        Assert.Contains(await g.Obter<List<MenuDto>>("/api/menus?incluirInactivos=true"), m => m.Id == menu.Id);
    }

    [Fact]
    public async Task Modelos_novos_com_cor_letra_maior_e_prato_do_dia_com_o_preco_da_tabela()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var tabela = await (await g.Post("/api/tabelas-preco", new GuardarTabelaPreco(Unico("Dia "), null)).Esperar(HttpStatusCode.OK)).Ler<TabelaPrecoDto>();
        var pratos = await CategoriaAsync(g, "Pratos ");
        var caril = await ProdutoAsync(g, pratos.Id, "Caril de caranguejo", 700m, new PrecoTabelaProduto(tabela.Id, 750m));
        await ProdutoAsync(g, pratos.Id, "Matapa", 650m);

        var dados = Menu(Unico("Giz "), [pratos.Id], tabela: tabela.Id) with
        {
            Modelo = ModeloMenu.Giz, CorDestaque = "#d85a30", LetraGrande = true, PratoDoDiaId = caril.Id,
        };
        var menu = await (await g.Post("/api/menus", dados).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal((ModeloMenu.Giz, "#D85A30", true, (int?)caril.Id), (menu.Modelo, menu.CorDestaque, menu.LetraGrande, menu.PratoDoDiaId));

        var gerado = await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado");
        Assert.Equal(("#D85A30", true), (gerado.CorDestaque, gerado.LetraGrande));
        Assert.Equal((caril.Id, 750m), (gerado.PratoDoDia!.Id, gerado.PratoDoDia.Preco));

        // Todos os modelos novos gravam; a cor tem de ser #RRGGBB e o prato do dia um produto activo.
        foreach (var modelo in new[] { ModeloMenu.Minimalista, ModeloMenu.Costa, ModeloMenu.Rustico, ModeloMenu.Jornal, ModeloMenu.Triptico })
            Assert.Equal(modelo, (await (await g.Put($"/api/menus/{menu.Id}", dados with { Modelo = modelo }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>()).Modelo);
        await g.Put($"/api/menus/{menu.Id}", dados with { CorDestaque = "vermelho" }).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Put($"/api/menus/{menu.Id}", dados with { PratoDoDiaId = int.MaxValue }).Esperar(HttpStatusCode.UnprocessableEntity);

        // Sem cor nem prato do dia, volta à cor do modelo e sem caixa.
        var simples = await (await g.Put($"/api/menus/{menu.Id}", dados with { CorDestaque = "", PratoDoDiaId = null }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal(((string?)null, (int?)null), (simples.CorDestaque, simples.PratoDoDiaId));
        Assert.Null((await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado")).PratoDoDia);
    }

    [Fact]
    public async Task Varios_pratos_do_dia_pela_ordem_escolhida_com_limite()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var tabela = await (await g.Post("/api/tabelas-preco", new GuardarTabelaPreco(Unico("Dia "), null)).Esperar(HttpStatusCode.OK)).Ler<TabelaPrecoDto>();
        var pratos = await CategoriaAsync(g, "Pratos ");
        var caril = await ProdutoAsync(g, pratos.Id, "Caril de caranguejo", 700m, new PrecoTabelaProduto(tabela.Id, 750m));
        var matapa = await ProdutoAsync(g, pratos.Id, "Matapa", 650m);
        var frango = await ProdutoAsync(g, pratos.Id, "Frango à zambeziana", 600m);

        var dados = Menu(Unico("Dia "), [pratos.Id], tabela: tabela.Id) with { PratosDoDia = [matapa.Id, caril.Id, matapa.Id] };
        var menu = await (await g.Post("/api/menus", dados).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal([matapa.Id, caril.Id], menu.PratosDoDia!);
        Assert.Equal(matapa.Id, menu.PratoDoDiaId);

        var gerado = await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado");
        Assert.Equal([(matapa.Id, 650m), (caril.Id, 750m)], gerado.PratosDoDia!.Select(p => (p.Id, p.Preco)));
        Assert.Equal(matapa.Id, gerado.PratoDoDia!.Id);

        // Mudar a ordem e acrescentar um; a pré-visualização mostra o mesmo sem gravar.
        var reordenado = dados with { PratosDoDia = [frango.Id, caril.Id, matapa.Id] };
        var editado = await (await g.Put($"/api/menus/{menu.Id}", reordenado).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal([frango.Id, caril.Id, matapa.Id], editado.PratosDoDia!);
        var previsto = await (await g.Post($"/api/menus/pre-visualizar?id={menu.Id}", reordenado with { PratosDoDia = [caril.Id] }).Esperar(HttpStatusCode.OK)).Ler<MenuGerado>();
        Assert.Equal([caril.Id], previsto.PratosDoDia!.Select(p => p.Id));

        // Mais de seis, ou um produto que não existe: recusado.
        await g.Put($"/api/menus/{menu.Id}", dados with { PratosDoDia = [.. Enumerable.Range(caril.Id, 7)] }).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Put($"/api/menus/{menu.Id}", dados with { PratosDoDia = [caril.Id, int.MaxValue] }).Esperar(HttpStatusCode.UnprocessableEntity);

        // O antigo PratoDoDiaId continua a funcionar sozinho; uma lista vazia tira a caixa.
        var antigo = await (await g.Put($"/api/menus/{menu.Id}", dados with { PratosDoDia = null, PratoDoDiaId = caril.Id }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Equal([caril.Id], antigo.PratosDoDia!);
        var vazio = await (await g.Put($"/api/menus/{menu.Id}", dados with { PratosDoDia = [] }).Esperar(HttpStatusCode.OK)).Ler<MenuDto>();
        Assert.Empty(vazio.PratosDoDia!);
        Assert.Null(vazio.PratoDoDiaId);
        Assert.Empty((await g.Obter<MenuGerado>($"/api/menus/{menu.Id}/gerado")).PratosDoDia!);
    }
}
