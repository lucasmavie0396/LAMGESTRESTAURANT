using System.Net;
using System.Text.Json;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Stock;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Ficha do produto (mudar a unidade com stock) e ficha do artigo (código automático, armazém do sistema, erro no campo).</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class FichasProdutoArtigoTests(AplicacaoTeste app)
{
    private static GuardarProduto Produto(ProdutoDto p, int unidadeId) =>
        new(p.Codigo, p.CodigoBarras, p.Nome, null, p.CategoriaId, p.Tipo, p.PrecoVenda, p.Custo, p.TaxaImpostoId, null, p.EnviaCozinha, p.Disponivel, p.RowVersion,
            UnidadeMedidaId: unidadeId);

    /// <summary>Campo indicado pelo servidor em «errors» (o ecrã põe lá o cursor).</summary>
    private static async Task<string?> CampoDoErroAsync(HttpResponseMessage r)
    {
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("errors", out var erros) ? erros.EnumerateObject().First().Name : null;
    }

    [Fact]
    public async Task Mudar_a_unidade_de_um_produto_com_stock_guarda_o_historico_e_converte_o_stock()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var unidades = await g.Obter<List<UnidadeDto>>("/api/stock/unidades");
        int U(string codigo) => unidades.Single(u => u.Codigo == codigo).Id;
        Assert.Equal("un", unidades.Single(u => u.Padrao).Codigo);

        // Produto em unidades (a padrão, sem a indicar) com 5 em stock a 100 MT; vende-se 1.
        var produto = await (await g.Post("/api/produtos", new GuardarProduto(Unico("U", 10), null, Unico("Carne ", 20), null, c.Prato.CategoriaId, TipoProduto.Restaurante,
            300m, 100m, null, null, true, true, null, StockInicial: new StockInicialProduto(5, 100m, 0, null))).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        Assert.Equal("un", produto.Unidade);
        var artigoAntigo = produto.ArtigoId!.Value;
        var codigoArtigo = (await g.Obter<ArtigoDto>($"/api/stock/artigos/{artigoAntigo}")).Codigo;
        var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (produto, 1));
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);

        // un → kg com stock: pede a conversão (no campo dela); com «1 un = 0,5 kg» passa.
        produto = await g.Obter<ProdutoDto>($"/api/produtos/{produto.Id}");
        var recusa = await g.Put($"/api/produtos/{produto.Id}", Produto(produto, U("kg"))).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("FactorUnidade", await CampoDoErroAsync(recusa));
        var emKg = await (await g.Put($"/api/produtos/{produto.Id}", Produto(produto, U("kg")) with { FactorUnidade = 0.5m }).Esperar(HttpStatusCode.OK)).Ler<ProdutoDto>();
        Assert.Equal("kg", emKg.Unidade);
        Assert.NotEqual(artigoAntigo, emKg.ArtigoId);

        // O antigo fica inactivo, com o histórico em «un» e o código arquivado; o novo tem o código, o stock convertido e o mesmo valor.
        var antigo = await g.Obter<ArtigoDto>($"/api/stock/artigos/{artigoAntigo}");
        var novo = await g.Obter<ArtigoDto>($"/api/stock/artigos/{emKg.ArtigoId}");
        Assert.Equal(("un", false, 0m, $"{codigoArtigo}-UN"), (antigo.Unidade, antigo.Activo, antigo.Saldo, antigo.Codigo));
        Assert.Equal(("kg", true, 2m, 200m, codigoArtigo), (novo.Unidade, novo.Activo, novo.Saldo, novo.CustoMedio, novo.Codigo));
        Assert.Equal((novo.Id, artigoAntigo), (antigo.Seguinte?.Id, novo.Anterior?.Id));
        await using (var db = app.CriarContexto())
        {
            Assert.Equal(3, await db.MovimentosStock.CountAsync(m => m.ArtigoId == artigoAntigo)); // inicial, venda e mudança
            var entrada = await db.MovimentosStock.SingleAsync(m => m.ArtigoId == novo.Id);
            Assert.Equal((TipoMovimentoStock.MudancaUnidade, 2m), (entrada.Tipo, entrada.Quantidade));
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "artigo.mudar-unidade" && r.EntidadeId == novo.Id.ToString()));
        }

        // Cada venda baixa 1 × a unidade do produto: 1,5 kg.
        pedido = await c.AbrirMesaAsync(g, c.Mesa1, (emKg, 1.5m));
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(0.5m, (await g.Obter<ArtigoDto>($"/api/stock/artigos/{novo.Id}")).Saldo);

        // kg → g (mesmo tipo): conversão automática, 0,5 kg = 500 g; vende-se 200 g.
        emKg = await g.Obter<ProdutoDto>($"/api/produtos/{produto.Id}");
        var emGramas = await (await g.Put($"/api/produtos/{produto.Id}", Produto(emKg, U("g"))).Esperar(HttpStatusCode.OK)).Ler<ProdutoDto>();
        var gramas = await g.Obter<ArtigoDto>($"/api/stock/artigos/{emGramas.ArtigoId}");
        Assert.Equal(("g", 500m, 0.2m), (gramas.Unidade, gramas.Saldo, gramas.CustoMedio));
        pedido = await c.AbrirMesaAsync(g, c.Mesa1, (emGramas, 200));
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(300m, (await g.Obter<ArtigoDto>($"/api/stock/artigos/{gramas.Id}")).Saldo);

        // As vendas guardam a unidade em que foram feitas (o relatório separa-as).
        await using (var db = app.CriarContexto())
            Assert.Equal(["un", "kg", "g"], await db.PedidoItens.Where(i => i.ProdutoId == produto.Id).OrderBy(i => i.Id).Select(i => i.Unidade).ToListAsync());
    }

    [Fact]
    public async Task Mudar_a_unidade_de_um_artigo_converte_o_stock_e_as_fichas_tecnicas()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var unidades = await g.Obter<List<UnidadeDto>>("/api/stock/unidades");
        int U(string codigo) => unidades.Single(u => u.Codigo == codigo).Id;
        GuardarArtigo Edicao(ArtigoDto a, int unidade, decimal? factor = null) => new(null, a.Nome, a.Tipo, unidade, a.StockMinimo, false, FactorUnidade: factor);

        // Sem movimentos: muda no próprio artigo, sem pedir a conversão.
        var livre = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Ovos ", 20), TipoArtigo.Ingrediente, U("un"), 0, false))
            .Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        var livreKg = await (await g.Put($"/api/stock/artigos/{livre.Id}", Edicao(livre, U("kg"))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal((livre.Id, "kg"), (livreKg.Id, livreKg.Unidade));

        // Farinha: 10 kg a 50 MT/kg e uma ficha com 300 g por prato. Passa a pacotes (un) de 0,5 kg: 1 kg = 2 un.
        var farinha = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Farinha ", 20), TipoArtigo.Ingrediente, U("kg"), 1, false,
            StockInicial: new StockInicialArtigo(10, 50m))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        await g.Put($"/api/receitas/produtos/{c.Prato.Id}", new GuardarReceita([new NovaLinhaReceita(farinha.Id, 300, U("g"))], null)).Esperar(HttpStatusCode.OK);
        var recusa = await g.Put($"/api/stock/artigos/{farinha.Id}", Edicao(farinha, U("un"))).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("FactorUnidade", await CampoDoErroAsync(recusa));
        var pacotes = await (await g.Put($"/api/stock/artigos/{farinha.Id}", Edicao(farinha, U("un"), 2m)).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.NotEqual(farinha.Id, pacotes.Id);
        Assert.Equal(("un", 20m, 25m, 2m, farinha.Codigo), (pacotes.Unidade, pacotes.Saldo, pacotes.CustoMedio, pacotes.StockMinimo, pacotes.Codigo));

        // Ficha técnica: versão nova com 0,6 un (300 g = 0,3 kg = 0,6 un); a anterior fica no histórico.
        var versoes = await g.Obter<List<ReceitaDto>>($"/api/receitas/produtos/{c.Prato.Id}");
        var activa = versoes.Single(v => v.Activa).Linhas.Single();
        var anterior = versoes.Single(v => v.Versao == versoes.Single(x => x.Activa).Versao - 1).Linhas.Single();
        Assert.Equal((pacotes.Id, 0.6m, "un"), (activa.ArtigoId, activa.Quantidade, activa.Unidade));
        Assert.Equal((farinha.Id, 300m, "g"), (anterior.ArtigoId, anterior.Quantidade, anterior.Unidade));
        var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (c.Prato, 2));
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(18.8m, (await g.Obter<ArtigoDto>($"/api/stock/artigos/{pacotes.Id}")).Saldo);

        // A unidade padrão não se desactiva.
        await g.Post($"/api/stock/unidades/{U("un")}/activo", new { activo = false }).Esperar(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Artigo_com_codigo_automatico_e_armazem_do_sistema()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var kg = (await g.Obter<List<UnidadeDto>>("/api/stock/unidades")).Single(u => u.Codigo == "kg").Id;
        var camara = await (await g.Post("/api/stock/armazens", new GuardarArmazem(Unico("Câmara ", 20))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();

        // Sem código: o próximo automático (A + número), e o seguinte é mais um.
        var sugerido = (await g.Obter<JsonElement>("/api/stock/artigos/sugerir-codigo")).GetProperty("codigo").GetString()!;
        var a1 = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Arroz ", 20), TipoArtigo.Ingrediente, kg, 0, false, ArmazemId: camara.Id))
            .Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        var a2 = await (await g.Post("/api/stock/artigos", new GuardarArtigo("", Unico("Feijão ", 20), TipoArtigo.Ingrediente, kg, 0, false))
            .Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Matches("^A[0-9]{4,}$", a1.Codigo);
        Assert.True(string.CompareOrdinal(a1.Codigo, sugerido) >= 0);
        Assert.Equal(int.Parse(a1.Codigo[1..]) + 1, int.Parse(a2.Codigo[1..]));

        // Armazém do artigo: o escolhido; sem escolha, o principal.
        Assert.Equal((camara.Id, camara.Nome), (a1.ArmazemId, a1.Armazem));
        Assert.Equal(true, (await g.Obter<List<ArmazemDto>>("/api/stock/armazens")).SingleOrDefault(a => a.Id == a2.ArmazemId)?.Principal);

        // Editar sem código mantém o código; armazém inexistente é recusado no campo do armazém.
        var editado = await (await g.Put($"/api/stock/artigos/{a1.Id}", new GuardarArtigo(null, a1.Nome, a1.Tipo, kg, 1, false, ArmazemId: camara.Id))
            .Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal(a1.Codigo, editado.Codigo);
        var recusa = await g.Put($"/api/stock/artigos/{a1.Id}", new GuardarArtigo(null, a1.Nome, a1.Tipo, kg, 1, false, ArmazemId: 999999))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("ArmazemId", await CampoDoErroAsync(recusa));

        // Transferência entre armazéns do sistema.
        var principal = (await g.Obter<List<ArmazemDto>>("/api/stock/armazens")).Single(a => a.Principal).Id;
        await g.Post("/api/stock/ajustes", new AjustarStock(a1.Id, camara.Id, TipoMovimentoStock.Ajuste, 10, "Entrada")).Esperar(HttpStatusCode.OK);
        var transferido = await (await g.Post("/api/stock/transferencias", new TransferirStock(a1.Id, camara.Id, principal, 4, null)).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal(6m, transferido.PorArmazem.Single(s => s.ArmazemId == camara.Id).Quantidade);
        Assert.Equal(4m, transferido.PorArmazem.Single(s => s.ArmazemId == principal).Quantidade);
    }

    [Fact]
    public async Task Stock_inicial_do_artigo_e_armazem_escolhido_em_cada_ingrediente()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var unidades = await g.Obter<List<UnidadeDto>>("/api/stock/unidades");
        var kg = unidades.Single(u => u.Codigo == "kg").Id;
        var gramas = unidades.Single(u => u.Codigo == "g").Id;
        var principal = (await g.Obter<List<ArmazemDto>>("/api/stock/armazens")).Single(a => a.Principal).Id;
        var camara = await (await g.Post("/api/stock/armazens", new GuardarArmazem(Unico("Câmara ", 20))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();

        // Stock inicial ao criar: entra no armazém escolhido, com movimento «Stock inicial» e o custo como custo médio.
        var carne = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Carne ", 20), TipoArtigo.Ingrediente, kg, 0, false,
            StockInicial: new StockInicialArtigo(10, 250m, camara.Id))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal((10m, 250m), (carne.PorArmazem.Single(s => s.ArmazemId == camara.Id).Quantidade, carne.CustoMedio));
        await using (var db = app.CriarContexto())
            Assert.Equal(TipoMovimentoStock.StockInicial, (await db.MovimentosStock.SingleAsync(m => m.ArtigoId == carne.Id)).Tipo);
        // Sem armazém indicado entra no armazém do artigo (o principal).
        var arroz = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Arroz ", 20), TipoArtigo.Ingrediente, kg, 0, false,
            StockInicial: new StockInicialArtigo(5, 60m))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal(5m, arroz.PorArmazem.Single(s => s.ArmazemId == principal).Quantidade);
        // Ao editar não há stock inicial (corrige-se com ajuste/compra/inventário).
        var recusa = await g.Put($"/api/stock/artigos/{carne.Id}", new GuardarArtigo(null, carne.Nome, carne.Tipo, kg, 0, false,
            StockInicial: new StockInicialArtigo(3, 1m))).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("StockInicial.Quantidade", await CampoDoErroAsync(recusa));

        // Ficha técnica: a carne sai da câmara; o arroz fica automático (o principal). Armazém inexistente é recusado.
        await g.Put($"/api/receitas/produtos/{c.Prato.Id}", new GuardarReceita([new NovaLinhaReceita(carne.Id, 300, gramas, 999999)], null))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        var ficha = await (await g.Put($"/api/receitas/produtos/{c.Prato.Id}", new GuardarReceita(
            [new NovaLinhaReceita(carne.Id, 300, gramas, camara.Id), new NovaLinhaReceita(arroz.Id, 100, gramas)], null)).Esperar(HttpStatusCode.OK)).Ler<ReceitaDto>();
        Assert.Equal(camara.Nome, ficha.Linhas.Single(l => l.ArtigoId == carne.Id).Armazem);
        Assert.Null(ficha.Linhas.Single(l => l.ArtigoId == arroz.Id).ArmazemId);

        // Acompanhamento: o arroz extra também sai da câmara (escolhido na linha da opção).
        var grupo = await (await g.Post("/api/acompanhamentos", new GuardarGrupoAcompanhamentos(Unico("Extra ", 30), 1, 1,
            [new GuardarOpcaoAcompanhamento(null, "Arroz extra", [new NovaLinhaReceita(arroz.Id, 50, gramas, camara.Id)])], [c.Prato.Id]))
            .Esperar(HttpStatusCode.Created)).Ler<GrupoAcompanhamentosDto>();
        await g.Post("/api/stock/transferencias", new TransferirStock(arroz.Id, principal, camara.Id, 1, null)).Esperar(HttpStatusCode.OK);

        var pedido = await (await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Mesa, c.Mesa1.Id, null, null, 2, null, null, null, false,
            [new NovoItem(c.Prato.Id, 2, null, [grupo.Opcoes[0].Id])])).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);

        Task<ArtigoDto> Artigo(int id) => g.Obter<ArtigoDto>($"/api/stock/artigos/{id}");
        decimal Em(ArtigoDto a, int armazem) => a.PorArmazem.SingleOrDefault(s => s.ArmazemId == armazem)?.Quantidade ?? 0;
        var carneDepois = await Artigo(carne.Id);
        Assert.Equal(9.4m, Em(carneDepois, camara.Id)); // 10 − 2 × 300 g
        var arrozDepois = await Artigo(arroz.Id);
        Assert.Equal(3.8m, Em(arrozDepois, principal)); // 5 − 1 transferido − 2 × 100 g (automático)
        Assert.Equal(0.9m, Em(arrozDepois, camara.Id)); // 1 transferido − 2 × 50 g (acompanhamento)
    }
}
