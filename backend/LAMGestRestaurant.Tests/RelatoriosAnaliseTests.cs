using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Relatórios de análise: engenharia do menu, comparação de períodos e custo teórico × real.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RelatoriosAnaliseTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    private static string Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Maputo)).ToString("yyyy-MM-dd");

    private static async Task VenderAsync(CenarioVenda c, params (ProdutoDto produto, decimal qtd)[] itens)
    {
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, itens);
        await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Engenharia_do_menu_classifica_cada_prato_dentro_da_sua_categoria()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        // Prato do dia sem custo (nem ficha nem custo de referência): fica fora da classificação.
        var semCusto = await (await g.Post("/api/produtos", new GuardarProduto(Unico("S", 10), null, "Prato do dia", null, c.Prato.CategoriaId,
            TipoProduto.Restaurante, 300m, 0m, c.Prato.TaxaImpostoId, null, true, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        // Frango: 450,50 com IVA (388,36 sem), custo 180 → margem 208,36/un. Refrigerante: 60 (51,72 sem), custo 30 → 21,72/un.
        await VenderAsync(c, (c.Prato, 1), (c.Bebida, 5), (semCusto, 1));

        var r = await g.Obter<RelatorioEngenhariaMenu>($"/api/relatorios/engenharia-menu?desde={Hoje()}&ate={Hoje()}");
        var prato = r.Produtos.Single(p => p.ProdutoId == c.Prato.Id);
        var bebida = r.Produtos.Single(p => p.ProdutoId == c.Bebida.Id);
        // Dois pratos com custo na categoria: popular a partir de 35% (70% de 1/2); margem média = (208,36 + 5 × 21,72) ÷ 6 = 52,83.
        Assert.Equal((35m, 52.83m), (prato.MixMinimo, prato.MargemMediaCategoria));
        Assert.Equal((1m, 208.36m, 16.67m, ClasseMenu.QuebraCabeca), (prato.Quantidade, prato.MargemUnitaria, prato.MixPercentagem, prato.Classe));
        Assert.Equal((5m, 21.72m, 83.33m, ClasseMenu.CavaloBatalha), (bebida.Quantidade, bebida.MargemUnitaria, bebida.MixPercentagem, bebida.Classe));
        Assert.Equal(ClasseMenu.SemCusto, r.Produtos.Single(p => p.ProdutoId == semCusto.Id).Classe);
        Assert.Equal(r.Produtos.Sum(p => p.Receita), r.Receita);
        Assert.Equal(r.Produtos.Count, r.PorClasse.Sum(x => x.Produtos));

        var doc = TextoDocumento.De(await g.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.EngenhariaMenu}&desde={Hoje()}&ate={Hoje()}"));
        Assert.Contains("Quebra-cabeça", doc);
        Assert.Contains("Cavalo de batalha", doc);
    }

    [Fact]
    public void Periodo_comparado_tem_os_mesmos_dias_antes_ou_as_mesmas_datas_do_ano_anterior()
    {
        var (d, a) = ServicoRelatoriosAnalise.PeriodoComparado(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), BaseComparacao.PeriodoAnterior);
        Assert.Equal((new DateOnly(2026, 11, 24), new DateOnly(2026, 11, 30)), (d, a));
        (d, a) = ServicoRelatoriosAnalise.PeriodoComparado(new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 16), BaseComparacao.PeriodoAnterior);
        Assert.Equal((new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 15)), (d, a));
        (d, a) = ServicoRelatoriosAnalise.PeriodoComparado(new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29), BaseComparacao.AnoAnterior);
        Assert.Equal((new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)), (d, a));
    }

    [Fact]
    public async Task Comparacao_mostra_o_periodo_actual_contra_o_anterior()
    {
        var c = await CenarioVenda.CriarAsync(app);
        await VenderAsync(c, (c.Prato, 2));

        var r = await c.Gerente.Obter<RelatorioComparacao>($"/api/relatorios/comparacao?desde={Hoje()}&ate={Hoje()}&base=AnoAnterior");
        Assert.Equal(BaseComparacao.AnoAnterior, r.Base);
        Assert.Equal(DateOnly.Parse(Hoje()).AddYears(-1), r.DesdeAnterior);
        var vendas = r.Indicadores.Single(i => i.Rotulo == "Vendas");
        Assert.True(vendas.Actual >= 901m);
        Assert.Equal(vendas.Actual - vendas.Anterior, vendas.Variacao);
        Assert.Null(r.Indicadores.Single(i => i.Rotulo == "Margem (%)").VariacaoPercentagem);
        Assert.Contains(r.Produtos, p => p.Rotulo == "Frango grelhado" && p.Actual > 0);
        var dia = DateOnly.Parse(Hoje());
        r = await c.Gerente.Obter<RelatorioComparacao>($"/api/relatorios/comparacao?desde={Hoje()}&ate={Hoje()}");
        Assert.Equal((BaseComparacao.PeriodoAnterior, dia.AddDays(-1), dia.AddDays(-1)), (r.Base, r.DesdeAnterior, r.AteAnterior));

        var doc = TextoDocumento.De(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.ComparacaoAno}&desde={Hoje()}&ate={Hoje()}"));
        Assert.Contains("ano anterior", doc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Por categoria", doc);
    }

    [Fact]
    public async Task Custo_real_soma_ao_teorico_as_perdas_e_os_acertos_do_inventario()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var unidades = await g.Obter<List<UnidadeDto>>("/api/stock/unidades");
        // Farinha a 50 MT/kg; 300 g por prato.
        var farinha = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Farinha ", 20), TipoArtigo.Ingrediente,
            unidades.Single(u => u.Codigo == "kg").Id, 1, false, StockInicial: new StockInicialArtigo(10, 50m))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        await g.Put($"/api/receitas/produtos/{c.Prato.Id}", new GuardarReceita([new NovaLinhaReceita(farinha.Id, 300, unidades.Single(u => u.Codigo == "g").Id)], null))
            .Esperar(HttpStatusCode.OK);
        var armazem = Assert.Single((await g.Obter<ArtigoDto>($"/api/stock/artigos/{farinha.Id}")).PorArmazem).ArmazemId;

        // Teórico: 2 pratos = 0,6 kg (30 MT). Perda registada: 0,2 kg (10 MT). Contagem: 9 kg em vez de 9,2 → falta 0,2 kg (10 MT).
        await VenderAsync(c, (c.Prato, 2));
        await g.Post("/api/stock/ajustes", new AjustarStock(farinha.Id, armazem, TipoMovimentoStock.Perda, 0.2m, "Caiu ao chão")).Esperar(HttpStatusCode.OK);
        var inv = await (await g.Post("/api/stock/inventarios", new NovoInventario(armazem, null, Vazio: true, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        inv = await (await g.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(farinha.Id, 9m, inv.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        await g.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.OK);

        var r = await g.Obter<RelatorioCustoReal>($"/api/relatorios/custo-real?desde={Hoje()}&ate={Hoje()}&armazemId={armazem}");
        var linha = r.Artigos.Single(a => a.ArtigoId == farinha.Id);
        Assert.Equal((0.6m, 0.2m, 0.2m, 0m, 1m, 0.4m, 66.7m), (linha.Teorico, linha.Perdas, linha.Inventario, linha.Ajustes, linha.Real, linha.Desvio, linha.DesvioPercentagem));
        Assert.Equal((30m, 10m, 10m, 50m, 20m), (linha.ValorTeorico, linha.ValorPerdas, linha.ValorInventario, linha.ValorReal, linha.ValorDesvio));
        Assert.True(linha.Contado);
        Assert.True(r.InventariosConfirmados >= 1);
        Assert.Equal(r.CustoReal - r.CustoTeorico, r.Desvio);
        Assert.True(r.Receita > 0 && r.CustoTeoricoPercentagem is not null);

        var doc = TextoDocumento.De(await g.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.CustoReal}&desde={Hoje()}&ate={Hoje()}&armazemId={armazem}"));
        Assert.Contains(farinha.Nome, doc);
        Assert.Contains("Custo real", doc);
    }

    [Fact]
    public async Task Relatorios_de_analise_exigem_a_permissao_respectiva()
    {
        var (caixa, _) = await app.ClienteAutenticadoAsync(Application.Seguranca.PerfisPadrao.Caixa);
        await caixa.GetAsync($"/api/relatorios/engenharia-menu?desde={Hoje()}&ate={Hoje()}").Esperar(HttpStatusCode.Forbidden);
        await caixa.GetAsync($"/api/relatorios/comparacao?desde={Hoje()}&ate={Hoje()}").Esperar(HttpStatusCode.Forbidden);
        await caixa.GetAsync($"/api/relatorios/custo-real?desde={Hoje()}&ate={Hoje()}").Esperar(HttpStatusCode.Forbidden);
    }
}
