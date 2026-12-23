using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Compras;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

[Collection(ColeccaoBaseDados.Nome)]
public class StockComprasTests(AplicacaoTeste app)
{
    private record Contexto(HttpClient Gerente, Dictionary<string, int> Unidades, int Armazem);

    private async Task<Contexto> PrepararAsync()
    {
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        var unidades = (await gerente.Obter<List<UnidadeDto>>("/api/stock/unidades")).ToDictionary(u => u.Codigo, u => u.Id);
        var armazem = (await gerente.Obter<List<ArmazemDto>>("/api/stock/armazens")).Single(a => a.Principal).Id;
        return new Contexto(gerente, unidades, armazem);
    }

    private static async Task<ArtigoDto> CriarArtigoAsync(Contexto c, string unidade = "kg", decimal minimo = 0) =>
        await (await c.Gerente.Post("/api/stock/artigos", new GuardarArtigo(Unico("A", 12), "Frango inteiro", TipoArtigo.Ingrediente, c.Unidades[unidade], minimo, false))
            .Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();

    private static async Task<FornecedorDto> CriarFornecedorAsync(Contexto c) =>
        await (await c.Gerente.Post("/api/fornecedores", new GuardarFornecedor(Unico("Forn ", 16), null, "840000000", null, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<FornecedorDto>();

    private static GuardarCompra Compra(Contexto c, int fornecedor, string documento, params NovaLinhaCompra[] linhas) =>
        new(fornecedor, documento, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)), null, c.Armazem, null, linhas, null);

    [Fact]
    public async Task Compra_calcula_totais_entra_em_stock_uma_vez_e_actualiza_custo_medio()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        var fornecedor = await CriarFornecedorAsync(c);

        // 10 kg a 200/kg, desconto 100, IVA 16% → líquido 1900, IVA 304, total 2204.
        var rascunho = await (await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, "FT 1/2026", new NovaLinhaCompra(artigo.Id, 10, c.Unidades["kg"], 200, 100, 16)))
            .Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        Assert.Equal((2000m, 100m, 304m, 2204m), (rascunho.Subtotal, rascunho.Desconto, rascunho.Impostos, rascunho.Total));
        Assert.Equal(0m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}")).Saldo); // rascunho não movimenta

        var confirmada = await (await c.Gerente.Post($"/api/compras/{rascunho.Id}/confirmar", new ComVersaoSimples(rascunho.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        Assert.Equal(EstadoCompra.Confirmada, confirmada.Estado);
        await c.Gerente.Post($"/api/compras/{rascunho.Id}/confirmar", new ComVersaoSimples(confirmada.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);

        var depois1 = await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}");
        Assert.Equal((10m, 190m, 190m), (depois1.Saldo, depois1.CustoMedio, depois1.UltimoCusto)); // custo sem IVA, com desconto

        // Segunda compra: 5000 g a 0,25/g = 5 kg a 250/kg → custo médio (10×190 + 5×250) / 15 = 210.
        var r2 = await (await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, "FT 2/2026", new NovaLinhaCompra(artigo.Id, 5000, c.Unidades["g"], 0.25m, 0, 0)))
            .Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        await c.Gerente.Post($"/api/compras/{r2.Id}/confirmar", new ComVersaoSimples(r2.RowVersion)).Esperar(HttpStatusCode.OK);
        var depois2 = await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}");
        Assert.Equal((15m, 210m, 250m), (depois2.Saldo, depois2.CustoMedio, depois2.UltimoCusto));

        // O mesmo documento do mesmo fornecedor não se regista duas vezes.
        await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, "FT 1/2026", new NovaLinhaCompra(artigo.Id, 1, c.Unidades["kg"], 1, 0, 0)))
            .Esperar(HttpStatusCode.Conflict);
        await using var db = app.CriarContexto();
        Assert.Equal(2, await db.MovimentosStock.CountAsync(m => m.ArtigoId == artigo.Id && m.Tipo == TipoMovimentoStock.EntradaCompra));
    }

    [Fact]
    public async Task Anular_compra_estorna_stock_mas_nao_se_ja_foi_consumido()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        var fornecedor = await CriarFornecedorAsync(c);
        async Task<CompraDto> Confirmada(string doc, decimal kg)
        {
            var r = await (await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, doc, new NovaLinhaCompra(artigo.Id, kg, c.Unidades["kg"], 100, 0, 0)))
                .Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
            return await (await c.Gerente.Post($"/api/compras/{r.Id}/confirmar", new ComVersaoSimples(r.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        }
        var c1 = await Confirmada("A-1", 10);
        var c2 = await Confirmada("A-2", 10);

        var anulada = await (await c.Gerente.Post($"/api/compras/{c2.Id}/anular", new AnularComMotivo("Factura em duplicado", c2.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        Assert.Equal(EstadoCompra.Anulada, anulada.Estado);
        Assert.Equal(10m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}")).Saldo);

        // Consome 8 kg e tenta anular a primeira compra de 10 kg.
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Perda, 8, "Estragado")).Esperar(HttpStatusCode.OK);
        var r = await c.Gerente.Post($"/api/compras/{c1.Id}/anular", new AnularComMotivo("Erro", c1.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("já foi consumida", await r.Content.ReadAsStringAsync());
        Assert.Equal(2m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}")).Saldo);

        // Após anular, o mesmo número de documento pode ser registado de novo.
        await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, "A-2", new NovaLinhaCompra(artigo.Id, 1, c.Unidades["kg"], 100, 0, 0))).Esperar(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rascunho_pode_ser_editado_e_eliminado_e_valida_unidades_e_descontos()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        var fornecedor = await CriarFornecedorAsync(c);
        await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, Unico("D"), new NovaLinhaCompra(artigo.Id, 1, c.Unidades["l"], 10, 0, 0)))
            .Esperar(HttpStatusCode.UnprocessableEntity); // litros num artigo em kg
        await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, Unico("D"), new NovaLinhaCompra(artigo.Id, 1, c.Unidades["kg"], 10, 50, 0)))
            .Esperar(HttpStatusCode.UnprocessableEntity); // desconto > linha

        var r = await (await c.Gerente.Post("/api/compras", Compra(c, fornecedor.Id, Unico("D"), new NovaLinhaCompra(artigo.Id, 1, c.Unidades["kg"], 10, 0, 0))).Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        var editada = await (await c.Gerente.Put($"/api/compras/{r.Id}", Compra(c, fornecedor.Id, r.NumeroDocumento, new NovaLinhaCompra(artigo.Id, 3, c.Unidades["kg"], 10, 0, 16)) with { RowVersion = r.RowVersion })
            .Esperar(HttpStatusCode.OK)).Ler<CompraDto>();
        Assert.Equal(34.80m, editada.Total);
        Assert.Single(editada.Itens);
        await c.Gerente.Post($"/api/compras/{r.Id}/eliminar", new ComVersaoSimples(editada.RowVersion)).Esperar(HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NotFound, (await c.Gerente.GetAsync($"/api/compras/{r.Id}")).StatusCode);
    }

    [Fact]
    public async Task Ficha_tecnica_e_versionada_e_a_venda_usa_a_versao_activa()
    {
        var venda = await CenarioVenda.CriarAsync(app);
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Ajuste, 5, "Stock inicial")).Esperar(HttpStatusCode.OK);

        var url = $"/api/receitas/produtos/{venda.Prato.Id}";
        await c.Gerente.Put(url, new GuardarReceita([new NovaLinhaReceita(artigo.Id, 250, c.Unidades["g"])], null)).Esperar(HttpStatusCode.OK);
        var v2 = await (await c.Gerente.Put(url, new GuardarReceita([new NovaLinhaReceita(artigo.Id, 300, c.Unidades["g"])], "Porção maior")).Esperar(HttpStatusCode.OK)).Ler<ReceitaDto>();
        Assert.Equal((3, true), (v2.Versao, v2.Activa)); // v1 = ficha 1:1 automática do produto; v2 e v3 = as duas guardadas

        var versoes = await c.Gerente.Obter<List<ReceitaDto>>(url);
        Assert.Equal(3, versoes.Count);
        Assert.All(versoes.Where(v => v.Versao < 3), v => Assert.False(v.Activa));
        Assert.NotNull(versoes.Single(v => v.Versao == 2).ValidaAteUtc);

        // Validações: unidade de outra dimensão e artigo repetido.
        await c.Gerente.Put(url, new GuardarReceita([new NovaLinhaReceita(artigo.Id, 1, c.Unidades["ml"])], null)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.Put(url, new GuardarReceita([new NovaLinhaReceita(artigo.Id, 1, c.Unidades["g"]), new NovaLinhaReceita(artigo.Id, 2, c.Unidades["g"])], null))
            .Esperar(HttpStatusCode.UnprocessableEntity);

        var pedido = await venda.AbrirMesaAsync(venda.Gerente, venda.Mesa1, (venda.Prato, 2));
        await venda.PagarAsync(venda.Gerente, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(4.4m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}")).Saldo); // 5 − 2 × 0,3

        // Artigo usado numa ficha activa não se desactiva.
        await c.Gerente.Post($"/api/stock/artigos/{artigo.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.Post($"{url}/retirar", new { }).Esperar(HttpStatusCode.NoContent);
        await c.Gerente.Post($"/api/stock/artigos/{artigo.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Inventario_acerta_para_a_contagem_mesmo_com_movimentos_depois_de_aberto()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        // Armazém próprio, para não interferir com inventários de outros testes no armazém principal.
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, armazem.Id, TipoMovimentoStock.Ajuste, 10, "Inicial")).Esperar(HttpStatusCode.OK);

        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.Conflict);
        var linha = inv.Linhas.Single(l => l.ArtigoId == artigo.Id);
        Assert.Equal(10m, linha.QuantidadeSistema);

        inv = await (await c.Gerente.Put($"/api/stock/inventarios/{inv.Id}/contagem", new GuardarContagem([new ContagemLinha(linha.Id, 8)], null, inv.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        // Entretanto há uma perda de 1 kg: no fecho o saldo tem de ficar 8 (o contado), com um ajuste de −1.
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, armazem.Id, TipoMovimentoStock.Perda, 1, "Queda")).Esperar(HttpStatusCode.OK);
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.OK);

        var saldo = (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigo.Id}")).PorArmazem.Single(a => a.ArmazemId == armazem.Id);
        Assert.Equal(8m, saldo.Quantidade);
        var movimentos = await c.Gerente.Obter<Pagina<MovimentoStockDto>>($"/api/stock/movimentos?artigoId={artigo.Id}&tipo=Inventario");
        Assert.Equal(-1m, Assert.Single(movimentos.Itens).Quantidade);
    }

    [Fact]
    public async Task Inventario_em_branco_so_acerta_os_artigos_acrescentados()
    {
        var c = await PrepararAsync();
        var contado = await CriarArtigoAsync(c);
        var outro = await CriarArtigoAsync(c);
        var engano = await CriarArtigoAsync(c);
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(contado.Id, armazem.Id, TipoMovimentoStock.Ajuste, 10, "Inicial")).Esperar(HttpStatusCode.OK);
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(outro.Id, armazem.Id, TipoMovimentoStock.Ajuste, 5, "Inicial")).Esperar(HttpStatusCode.OK);

        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Vazio: true, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.Empty(inv.Linhas);
        // Lista vazia não se confirma.
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);

        inv = await (await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(contado.Id, 7.5m, inv.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        var linha = Assert.Single(inv.Linhas);
        Assert.Equal(10m, linha.QuantidadeSistema);
        Assert.Equal(7.5m, linha.QuantidadeContada);
        // Repetido: recusado. Versão antiga: 409.
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(contado.Id, 1, inv.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        var antiga = inv.RowVersion;
        inv = await (await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(engano.Id, 3, inv.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(outro.Id, 1, antiga)).Esperar(HttpStatusCode.Conflict);
        Assert.Equal(2, inv.Linhas.Count);

        // Retirar o acrescentado por engano.
        var linhaEngano = inv.Linhas.Single(l => l.ArtigoId == engano.Id);
        inv = await (await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas/{linhaEngano.Id}/retirar", new ComVersaoSimples(inv.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.Equal(contado.Id, Assert.Single(inv.Linhas).ArtigoId);

        // O garçom não pode acrescentar.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(outro.Id, 1, inv.RowVersion)).Esperar(HttpStatusCode.Forbidden);

        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.OK);
        var saldos = async (int artigoId) => (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{artigoId}")).PorArmazem.Single(a => a.ArmazemId == armazem.Id).Quantidade;
        Assert.Equal(7.5m, await saldos(contado.Id));
        // O artigo que não foi acrescentado fica como estava.
        Assert.Equal(5m, await saldos(outro.Id));

        await using var db = app.CriarContexto();
        var accoes = await db.RegistosAuditoria.Where(r => r.Entidade == "Inventario" && r.EntidadeId == inv.Id.ToString()).Select(r => r.Accao).ToListAsync();
        Assert.Equal(2, accoes.Count(x => x == "inventario.acrescentar"));
        Assert.Contains("inventario.retirar", accoes);
    }

    [Fact]
    public async Task Inventario_a_zero_zera_todo_o_stock_do_armazem_incluindo_artigos_inactivos()
    {
        var c = await PrepararAsync();
        var activo = await CriarArtigoAsync(c);
        var inactivo = await CriarArtigoAsync(c);
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(activo.Id, armazem.Id, TipoMovimentoStock.Ajuste, 10, "Inicial")).Esperar(HttpStatusCode.OK);
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(inactivo.Id, armazem.Id, TipoMovimentoStock.Ajuste, 4, "Inicial")).Esperar(HttpStatusCode.OK);
        await c.Gerente.Post($"/api/stock/artigos/{inactivo.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);

        // Um inventário normal só tem os artigos activos, com a contagem igual ao saldo.
        var normal = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.DoesNotContain(normal.Linhas, l => l.ArtigoId == inactivo.Id);
        Assert.Equal(10m, normal.Linhas.Single(l => l.ArtigoId == activo.Id).QuantidadeContada);
        await c.Gerente.Post($"/api/stock/inventarios/{normal.Id}/cancelar", new ComVersaoSimples(normal.RowVersion)).Esperar(HttpStatusCode.NoContent);

        // A zero: todas as contagens a 0, com o artigo inactivo que ainda tem saldo; o stock só muda ao confirmar.
        var zero = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Zerar: true, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.All(zero.Linhas, l => Assert.Equal(0m, l.QuantidadeContada));
        Assert.Equal(4m, zero.Linhas.Single(l => l.ArtigoId == inactivo.Id).QuantidadeSistema);
        Assert.Contains("zero", zero.Observacoes);
        Assert.Equal(10m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{activo.Id}")).PorArmazem.Single(a => a.ArmazemId == armazem.Id).Quantidade);

        await c.Gerente.Post($"/api/stock/inventarios/{zero.Id}/confirmar", new ComVersaoSimples(zero.RowVersion)).Esperar(HttpStatusCode.OK);
        await using var db = app.CriarContexto();
        Assert.Empty(await db.StockSaldos.Where(s => s.ArmazemId == armazem.Id && s.Quantidade != 0).ToListAsync());
        // Nada é apagado: os acertos ficam como movimentos de inventário.
        var acertos = await db.MovimentosStock.Where(m => m.ArmazemId == armazem.Id && m.Tipo == TipoMovimentoStock.Inventario)
            .Select(m => new { m.ArtigoId, m.Quantidade }).ToListAsync();
        Assert.Equal(-10m, acertos.Single(m => m.ArtigoId == activo.Id).Quantidade);
        Assert.Equal(-4m, acertos.Single(m => m.ArtigoId == inactivo.Id).Quantidade);
        Assert.True(await db.MovimentosStock.AnyAsync(m => m.ArtigoId == activo.Id && m.Tipo == TipoMovimentoStock.Ajuste));
    }

    [Fact]
    public async Task Inventario_exige_titulo_valoriza_ao_custo_e_guarda_o_custo_ao_confirmar()
    {
        var c = await PrepararAsync();
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        var arroz = await CriarArtigoAsync(c);
        var oleo = await CriarArtigoAsync(c);
        var guardanapo = await CriarArtigoAsync(c);
        await using (var db = app.CriarContexto())
        {
            await db.Artigos.Where(a => a.Id == arroz.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.CustoMedio, 62.5m));
            await db.Artigos.Where(a => a.Id == oleo.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.CustoMedio, 95m));
        }
        foreach (var (id, q) in new[] { (arroz.Id, 50m), (oleo.Id, 18m) })
            await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(id, armazem.Id, TipoMovimentoStock.Ajuste, q, "Inicial")).Esperar(HttpStatusCode.OK);

        // Sem título (ou só espaços) não abre.
        foreach (var titulo in new[] { null, "", "   " })
            await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Vazio: true, Titulo: titulo)).Esperar(HttpStatusCode.BadRequest);

        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Vazio: true, Titulo: "  Mensal de Dezembro  ")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.Equal("Mensal de Dezembro", inv.Titulo);
        foreach (var (id, q) in new[] { (arroz.Id, 48m), (oleo.Id, 20m), (guardanapo.Id, 30m) })
            inv = await (await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(id, q, inv.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        InventarioLinhaDto Linha(int artigoId) => inv.Linhas.Single(l => l.ArtigoId == artigoId);
        Assert.Equal((62.5m, 3000m, -125m, false), (Linha(arroz.Id).CustoUnitario, Linha(arroz.Id).Valor, Linha(arroz.Id).ValorDiferenca, Linha(arroz.Id).CustoEditavel));
        Assert.True(Linha(guardanapo.Id).CustoEditavel);
        Assert.Equal(new InventarioTotais(4900m, 4835m, 125m, 190m, 1), inv.Totais);

        var url = $"/api/relatorios/documento?tipo=Inventario&inventarioId={inv.Id}";
        var provisorio = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url));
        Assert.Contains("PROVISÓRIO", provisorio);
        Assert.Contains("1 artigo(s) sem custo", provisorio);

        // O custo escreve-se no artigo sem custo; no que já o tem, manda o custo médio. O título não pode ficar em branco.
        await c.Gerente.Put($"/api/stock/inventarios/{inv.Id}/contagem", new GuardarContagem([], null, inv.RowVersion, "  ")).Esperar(HttpStatusCode.UnprocessableEntity);
        inv = await (await c.Gerente.Put($"/api/stock/inventarios/{inv.Id}/contagem", new GuardarContagem(
            [new ContagemLinha(Linha(guardanapo.Id).Id, 30, 12.5m), new ContagemLinha(Linha(arroz.Id).Id, 48, 999m)], null, inv.RowVersion, "Mensal Dez"))
            .Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.Equal("Mensal Dez", inv.Titulo);
        Assert.Equal(62.5m, Linha(arroz.Id).CustoUnitario);
        Assert.Equal(new InventarioTotais(5275m, 4835m, 125m, 565m, 0), inv.Totais);
        Assert.Equal(0m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{guardanapo.Id}")).CustoMedio); // só muda ao confirmar

        inv = await (await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        Assert.Equal(12.5m, (await c.Gerente.Obter<ArtigoDto>($"/api/stock/artigos/{guardanapo.Id}")).CustoMedio);
        await using (var db = app.CriarContexto())
        {
            Assert.Equal(12.5m, (await db.MovimentosStock.SingleAsync(m => m.ArtigoId == guardanapo.Id && m.Tipo == TipoMovimentoStock.Inventario)).CustoUnitario);
            // O custo muda depois: o inventário confirmado fica com o valor da altura.
            await db.Artigos.Where(a => a.Id == arroz.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.CustoMedio, 80m));
        }
        inv = await c.Gerente.Obter<InventarioDto>($"/api/stock/inventarios/{inv.Id}");
        Assert.Equal(5275m, inv.Totais!.ValorContado);
        Assert.All(inv.Linhas, l => Assert.False(l.CustoEditavel));
        var resumo = (await c.Gerente.Obter<List<InventarioResumo>>("/api/stock/inventarios")).Single(i => i.Id == inv.Id);
        Assert.Equal(("Mensal Dez", 5275m), (resumo.Titulo, resumo.ValorContado));

        var documento = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url));
        Assert.Contains("Mensal Dez", documento);
        Assert.Contains($"{arroz.Codigo} | Frango inteiro | 50 kg | 48 kg | -2 | 62,50 | 3 000,00 | -125,00", documento.Replace('\u00a0', ' ').Replace('\u202f', ' '));
        Assert.DoesNotContain("PROVISÓRIO", documento);
        // Nos talões, duas linhas por artigo em vez das oito colunas do A4 (que sairiam cortadas).
        var linhas = (await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url)).Linhas;
        Assert.All(linhas.Where(x => x.Celulas?.Count > 2), x => Assert.True(x.SoA4));
        Assert.Contains(linhas, x => x.SoTalao && x.Celulas is { Count: 2 } && x.Celulas[0] == "48 kg × 62,50 · dif. -2" && x.Celulas[1] == "-125,00");
        await c.Gerente.GetAsync("/api/relatorios/documento?tipo=Inventario").Esperar(HttpStatusCode.UnprocessableEntity);
        await (await app.ClienteComPermissoesAsync(Permissoes.PosUsar)).GetAsync(url).Esperar(HttpStatusCode.Forbidden);

        // Inventário de antes destes campos: sem título nem custo guardado, mostra-se sem valores.
        await using (var db = app.CriarContexto())
        {
            await db.Inventarios.Where(i => i.Id == inv.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Titulo, (string?)null));
            await db.InventarioLinhas.Where(l => l.InventarioId == inv.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.CustoUnitario, (decimal?)null));
        }
        Assert.Null((await c.Gerente.Obter<InventarioDto>($"/api/stock/inventarios/{inv.Id}")).Totais);
        Assert.Null((await c.Gerente.Obter<List<InventarioResumo>>("/api/stock/inventarios")).Single(i => i.Id == inv.Id).ValorContado);
        Assert.Contains("anterior à valorização", TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url)));
    }

    [Fact]
    public async Task Inventario_aberto_sem_titulo_nao_se_confirma()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Vazio: true, Titulo: "X")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/linhas", new AcrescentarLinhaInventario(artigo.Id, 5, inv.RowVersion)).Esperar(HttpStatusCode.OK);
        // Aberto antes da actualização: ainda não tem título.
        await using (var db = app.CriarContexto())
            await db.Inventarios.Where(i => i.Id == inv.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Titulo, (string?)null));
        inv = await c.Gerente.Obter<InventarioDto>($"/api/stock/inventarios/{inv.Id}");
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        inv = await (await c.Gerente.Put($"/api/stock/inventarios/{inv.Id}/contagem", new GuardarContagem([], null, inv.RowVersion, "Agora com título")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/confirmar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Transferencia_e_ajustes_respeitam_stock_e_permissoes()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        var bar = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Bar ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Ajuste, 10, "Inicial")).Esperar(HttpStatusCode.OK);

        var depois = await (await c.Gerente.Post("/api/stock/transferencias", new TransferirStock(artigo.Id, c.Armazem, bar.Id, 3, null)).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        Assert.Equal(10m, depois.Saldo);
        Assert.Equal(3m, depois.PorArmazem.Single(a => a.ArmazemId == bar.Id).Quantidade);
        await c.Gerente.Post("/api/stock/transferencias", new TransferirStock(artigo.Id, bar.Id, c.Armazem, 5, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Perda, 50, "Demasiado")).Esperar(HttpStatusCode.UnprocessableEntity);

        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Perda, 1, "x x x")).Esperar(HttpStatusCode.Forbidden);
        // Autorizar stock negativo exige stock.ajustar.
        var semAjuste = await app.ClienteComPermissoesAsync(Permissoes.StockGerir, Permissoes.StockVer);
        await semAjuste.Post("/api/stock/artigos", new GuardarArtigo(Unico("A", 12), "Gelo", TipoArtigo.Consumivel, c.Unidades["kg"], 0, true)).Esperar(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Artigo_abaixo_do_minimo_aparece_no_filtro_e_no_dashboard()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c, minimo: 5);
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, c.Armazem, TipoMovimentoStock.Ajuste, 2, "Inicial")).Esperar(HttpStatusCode.OK);

        var abaixo = await c.Gerente.Obter<Pagina<ArtigoDto>>("/api/stock/artigos?abaixoMinimo=true&tamanho=200");
        Assert.Contains(abaixo.Itens, a => a.Id == artigo.Id && a.AbaixoMinimo);
        var dash = await c.Gerente.Obter<Application.Relatorios.Dashboard>("/api/dashboard");
        Assert.Contains(dash.StockBaixo!, s => s.ArtigoId == artigo.Id);
    }

    [Fact]
    public async Task Folha_de_contagem_do_inventario_cega_por_omissao_e_com_saldo_a_pedido()
    {
        var c = await PrepararAsync();
        var artigo = await CriarArtigoAsync(c);
        // Armazém próprio, para não interferir com inventários de outros testes no armazém principal.
        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(artigo.Id, armazem.Id, TipoMovimentoStock.Ajuste, 7.5m, "Inicial")).Esperar(HttpStatusCode.OK);
        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();

        var url = $"/api/relatorios/documento?tipo=FolhaContagem&inventarioId={inv.Id}";
        var cega = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url));
        Assert.Contains("FOLHA DE CONTAGEM", cega);
        Assert.Contains($"Inventário n.º {inv.Id} · {armazem.Nome}", cega);
        Assert.Contains($"{artigo.Codigo} | Frango inteiro | kg | __________", cega);
        Assert.Contains("Artigo | Un. | Contado", cega);
        Assert.DoesNotContain("7,5", cega); // contagem cega: sem o saldo do sistema

        var comSaldo = TextoDocumento.De(await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url + "&comSaldo=true"));
        Assert.Contains($"{artigo.Codigo} | Frango inteiro | kg | 7,5 | __________", comSaldo);

        await c.Gerente.GetAsync("/api/relatorios/documento?tipo=FolhaContagem").Esperar(HttpStatusCode.UnprocessableEntity);
        await (await app.ClienteComPermissoesAsync(Permissoes.PosUsar)).GetAsync(url).Esperar(HttpStatusCode.Forbidden);
        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/cancelar", new ComVersaoSimples(inv.RowVersion)).Esperar(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Folha_de_contagem_por_categoria_e_subcategoria_localizacao_filtro_e_pagina_por_grupo()
    {
        var c = await PrepararAsync();
        var bebidas = await (await c.Gerente.Post("/api/categorias", new Application.Catalogo.GuardarCategoria(Unico("Bebidas "), null, null, null, null, 0)).Esperar(HttpStatusCode.Created)).Ler<Application.Catalogo.CategoriaDto>();
        var sumos = await (await c.Gerente.Post("/api/categorias", new Application.Catalogo.GuardarCategoria(Unico("Sumos "), null, bebidas.Id, null, null, 0)).Esperar(HttpStatusCode.Created)).Ler<Application.Catalogo.CategoriaDto>();
        var carnes = await (await c.Gerente.Post("/api/categorias", new Application.Catalogo.GuardarCategoria(Unico("Carnes "), null, null, null, null, 0)).Esperar(HttpStatusCode.Created)).Ler<Application.Catalogo.CategoriaDto>();
        async Task<ArtigoDto> Artigo(string nome, int? categoria, string? local) =>
            await (await c.Gerente.Post("/api/stock/artigos", new GuardarArtigo(Unico("A", 12), nome, TipoArtigo.Ingrediente, c.Unidades["kg"], 0, false, categoria, local)).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        var laranja = await Artigo("Sumo de laranja", sumos.Id, "Câmara 1");
        var agua = await Artigo("Água", bebidas.Id, "Câmara 1");
        var frango = await Artigo("Frango", carnes.Id, "Arca");
        var sal = await Artigo("Sal", null, null);
        Assert.Equal(sumos.Id, laranja.CategoriaId);
        Assert.Equal("Câmara 1", laranja.Localizacao);

        var armazem = await (await c.Gerente.Post("/api/stock/armazens", new GuardarArmazem(Unico("Arm ", 14))).Esperar(HttpStatusCode.OK)).Ler<ArmazemDto>();
        foreach (var a in new[] { laranja, agua, frango })
            await c.Gerente.Post("/api/stock/ajustes", new AjustarStock(a.Id, armazem.Id, TipoMovimentoStock.Ajuste, 3, "Inicial")).Esperar(HttpStatusCode.OK);
        var inv = await (await c.Gerente.Post("/api/stock/inventarios", new NovoInventario(armazem.Id, null, Titulo: "Contagem de teste")).Esperar(HttpStatusCode.OK)).Ler<InventarioDto>();
        var detalhe = await c.Gerente.Obter<InventarioDto>($"/api/stock/inventarios/{inv.Id}");
        var linhaLaranja = Assert.Single(detalhe.Linhas, l => l.ArtigoId == laranja.Id);
        Assert.Equal(bebidas.Nome, linhaLaranja.Categoria);
        Assert.Equal(sumos.Nome, linhaLaranja.Subcategoria);

        var url = $"/api/relatorios/documento?tipo=FolhaContagem&inventarioId={inv.Id}";
        async Task<Application.Impressao.DocumentoImpressao> Folha(string q) => await c.Gerente.Obter<Application.Impressao.DocumentoImpressao>(url + q);

        // Por categoria: títulos por categoria (sem categoria no fim) e subcategoria dentro da categoria.
        var porCategoria = TextoDocumento.De(await Folha("&ordem=Categoria"));
        Assert.Contains("Ordem | por categoria e subcategoria", porCategoria);
        int Pos(string texto, string s) { var i = texto.IndexOf(s, StringComparison.Ordinal); Assert.True(i >= 0, $"Falta «{s}»"); return i; }
        Assert.True(Pos(porCategoria, $"{bebidas.Nome.ToUpperInvariant()} (2)") < Pos(porCategoria, $"{agua.Codigo} | Água"));
        Assert.True(Pos(porCategoria, $"{agua.Codigo} | Água") < Pos(porCategoria, $"{sumos.Nome} (1)"));
        Assert.True(Pos(porCategoria, $"{sumos.Nome} (1)") < Pos(porCategoria, $"{laranja.Codigo} | Sumo de laranja"));
        Assert.True(Pos(porCategoria, $"{frango.Codigo} | Frango") < Pos(porCategoria, "SEM CATEGORIA"));
        Assert.True(Pos(porCategoria, "SEM CATEGORIA") < Pos(porCategoria, $"{sal.Codigo} | Sal"));

        // Por localização, sem os de saldo zero (o sal fica de fora).
        var porLocal = TextoDocumento.De(await Folha("&ordem=Localizacao&esconderZero=true"));
        Assert.True(Pos(porLocal, "ARCA (1)") < Pos(porLocal, "CÂMARA 1 (2)"));
        Assert.DoesNotContain($"{sal.Codigo} | Sal", porLocal);
        Assert.Contains("Artigos | 3", porLocal);

        // Só a categoria Bebidas (inclui a subcategoria Sumos), uma página por grupo.
        var doc = await Folha($"&ordem=Categoria&categorias={bebidas.Id}&paginaPorGrupo=true");
        var soBebidas = TextoDocumento.De(doc);
        Assert.Contains($"{laranja.Codigo} | Sumo de laranja", soBebidas);
        Assert.Contains($"{agua.Codigo} | Água", soBebidas);
        Assert.DoesNotContain($"{frango.Codigo} | Frango", soBebidas);
        Assert.Contains("Artigos | 2", soBebidas);
        Assert.DoesNotContain(doc.Linhas, l => l.QuebraPagina); // um só grupo: sem quebra
        var duasPaginas = await Folha($"&ordem=Categoria&categorias={bebidas.Id}&categorias={carnes.Id}&paginaPorGrupo=true");
        Assert.Single(duasPaginas.Linhas, l => l.QuebraPagina);

        await c.Gerente.Post($"/api/stock/inventarios/{inv.Id}/cancelar", new ComVersaoSimples(detalhe.RowVersion)).Esperar(HttpStatusCode.NoContent);
    }
}
