using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Consumo interno: pedido fechado sem pagamento, baixa o stock, fica fora das vendas e do caixa, com relatório próprio.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ConsumoInternoTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    private static string Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Maputo)).ToString("yyyy-MM-dd");

    private static Task<HttpResponseMessage> Consumir(HttpClient c, PedidoDto pedido, TipoConsumoInterno tipo, int? funcionario = null,
        string? beneficiario = null, string? motivo = null, string? chave = null) =>
        c.PostComChave($"/api/pedidos/{pedido.Id}/consumo-interno", chave ?? CenarioVenda.Chave(),
            new RegistarConsumoInterno(tipo, funcionario, beneficiario, motivo, pedido.RowVersion));

    private static async Task<FuncionarioDto> FuncionarioAsync(HttpClient g) =>
        await (await g.Post("/api/funcionarios", new GuardarFuncionario(Unico("Pessoal "), FuncaoFuncionario.Cozinheiro, null, null, null, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<FuncionarioDto>();

    [Fact]
    public async Task Refeicao_do_pessoal_baixa_o_stock_fica_fora_das_vendas_e_anula_se_no_proprio_dia()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var unidades = await g.Obter<List<UnidadeDto>>("/api/stock/unidades");
        // Farinha a 50 MT/kg e 300 g por prato: 15,00 de custo por prato; a bebida não tem ficha (custo de referência 30,00).
        var farinha = await (await g.Post("/api/stock/artigos", new GuardarArtigo(null, Unico("Farinha ", 20), TipoArtigo.Ingrediente,
            unidades.Single(u => u.Codigo == "kg").Id, 1, false, StockInicial: new StockInicialArtigo(10, 50m))).Esperar(HttpStatusCode.OK)).Ler<ArtigoDto>();
        await g.Put($"/api/receitas/produtos/{c.Prato.Id}", new GuardarReceita([new NovaLinhaReceita(farinha.Id, 300, unidades.Single(u => u.Codigo == "g").Id)], null))
            .Esperar(HttpStatusCode.OK);
        var funcionario = await FuncionarioAsync(g);
        var esperadoAntes = await app.EsperadoAsync(c.Sessao.Id, c.Metodos["DINHEIRO"]);
        var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (c.Prato, 2), (c.Bebida, 1)); // 961,00

        // A refeição do pessoal exige o funcionário; a oferta exige o motivo.
        await Consumir(g, pedido, TipoConsumoInterno.RefeicaoPessoal).Esperar(HttpStatusCode.UnprocessableEntity);
        await Consumir(g, pedido, TipoConsumoInterno.OfertaCliente, beneficiario: "Cliente VIP").Esperar(HttpStatusCode.UnprocessableEntity);
        // Sem a chave de idempotência, recusa.
        await g.Post($"/api/pedidos/{pedido.Id}/consumo-interno", new RegistarConsumoInterno(TipoConsumoInterno.Gerencia, null, null, null, pedido.RowVersion))
            .Esperar(HttpStatusCode.UnprocessableEntity);

        var chave = CenarioVenda.Chave();
        var fechado = await (await Consumir(g, pedido, TipoConsumoInterno.RefeicaoPessoal, funcionario.Id, chave: chave).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        Assert.Equal((EstadoPedido.ConsumoInterno, 961m, 0m), (fechado.Estado, fechado.Total, fechado.TotalPago));
        Assert.NotNull(fechado.Consumo);
        Assert.Equal((TipoConsumoInterno.RefeicaoPessoal, funcionario.Nome, 60m), (fechado.Consumo!.Tipo, fechado.Consumo.Funcionario, fechado.Consumo.Custo));
        // Repetir com a mesma chave devolve o mesmo pedido, sem baixar o stock outra vez.
        await Consumir(g, pedido, TipoConsumoInterno.RefeicaoPessoal, funcionario.Id, chave: chave).Esperar(HttpStatusCode.OK);
        Assert.Equal(9.4m, (await g.Obter<ArtigoDto>($"/api/stock/artigos/{farinha.Id}")).Saldo);
        // Não se paga nem se volta a fechar.
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", 961m).Esperar(HttpStatusCode.UnprocessableEntity);

        // Fora do caixa e das vendas; mesa livre.
        Assert.Equal(esperadoAntes, await app.EsperadoAsync(c.Sessao.Id, c.Metodos["DINHEIRO"]));
        Assert.Contains(await g.Obter<List<MesaDto>>("/api/mesas"), m => m.Id == c.Mesa1.Id && m.Estado == EstadoMesa.Livre);
        var vendas = await g.Obter<ListaVendas>($"/api/relatorios/lista-vendas?desde={Hoje()}&ate={Hoje()}&pesquisa={pedido.Numero}");
        Assert.Empty(vendas.Vendas.Itens);
        var consumos = await g.Obter<ListaVendas>($"/api/relatorios/lista-vendas?desde={Hoje()}&ate={Hoje()}&estado=ConsumoInterno&pesquisa={pedido.Numero}");
        Assert.Equal(EstadoPedido.ConsumoInterno, Assert.Single(consumos.Vendas.Itens).Estado);

        // Relatório do consumo interno, documento e financeiro.
        var rel = await g.Obter<RelatorioConsumoInterno>($"/api/relatorios/consumo-interno?desde={Hoje()}&ate={Hoje()}");
        var linha = Assert.Single(rel.Lista, l => l.PedidoId == pedido.Id);
        Assert.Equal(("Refeição do pessoal", funcionario.Nome, 961m, 60m), (linha.Tipo, linha.Quem, linha.Valor, linha.Custo));
        Assert.Contains("2 x Frango grelhado", linha.Itens);
        Assert.Contains(rel.PorPessoa, p => p.Rotulo == funcionario.Nome && p.Valor == 961m && p.Custo == 60m);
        Assert.Contains(rel.PorTipo, t => t.Rotulo == "Refeição do pessoal");
        Assert.Contains(rel.PorProduto, p => p.Produto == "Frango grelhado" && p.Quantidade >= 2);
        Assert.Equal(rel.Lista.Sum(l => l.Valor), rel.Valor);
        var doc = TextoDocumento.De(await g.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.ConsumoInterno}&desde={Hoje()}&ate={Hoje()}"));
        Assert.Contains("Por pessoa", doc);
        Assert.Contains(funcionario.Nome, doc);
        var financeiro = await g.Obter<RelatorioFinanceiro>($"/api/relatorios/financeiro?desde={Hoje()}&ate={Hoje()}");
        Assert.True(financeiro.ConsumosInternos >= 1 && financeiro.CustoConsumoInterno >= 60m);

        // Anular no próprio dia: repõe o stock e o pedido fica cancelado (com o consumo no histórico).
        var anulado = await (await g.Post($"/api/pedidos/{pedido.Id}/consumo-interno/anular", new ComMotivo("Registado por engano", fechado.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Cancelado, anulado.Estado);
        Assert.NotNull(anulado.Consumo);
        Assert.Equal(10m, (await g.Obter<ArtigoDto>($"/api/stock/artigos/{farinha.Id}")).Saldo);
        rel = await g.Obter<RelatorioConsumoInterno>($"/api/relatorios/consumo-interno?desde={Hoje()}&ate={Hoje()}");
        Assert.DoesNotContain(rel.Lista, l => l.PedidoId == pedido.Id);
        Assert.True(rel.Anulados >= 1);
        await g.Post($"/api/pedidos/{pedido.Id}/consumo-interno/anular", new ComMotivo("Outra vez", anulado.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Limite_diario_por_funcionario_permissao_e_pagamentos_parciais()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var funcionario = await FuncionarioAsync(g);

        // O perfil Caixa não tem a permissão.
        var (caixa, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (c.Bebida, 2)); // 120,00
        await Consumir(caixa, pedido, TipoConsumoInterno.Gerencia).Esperar(HttpStatusCode.Forbidden);

        await g.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.ConsumoLimiteFuncionarioDia] = "100" }))
            .Esperar(HttpStatusCode.OK);
        try
        {
            await Consumir(g, pedido, TipoConsumoInterno.RefeicaoPessoal, funcionario.Id).Esperar(HttpStatusCode.UnprocessableEntity);
            // Outro tipo não tem limite (com o funcionário indicado, só como referência).
            await Consumir(g, pedido, TipoConsumoInterno.Degustacao, beneficiario: "Chef").Esperar(HttpStatusCode.Created);

            var segundo = await c.AbrirMesaAsync(g, c.Mesa2, (c.Bebida, 1)); // 60,00 cabe no limite
            await Consumir(g, segundo, TipoConsumoInterno.RefeicaoPessoal, funcionario.Id).Esperar(HttpStatusCode.Created);
            var terceiro = await c.AbrirMesaAsync(g, c.Mesa2, (c.Bebida, 1)); // 60 + 60 > 100
            await Consumir(g, terceiro, TipoConsumoInterno.RefeicaoPessoal, funcionario.Id).Esperar(HttpStatusCode.UnprocessableEntity);

            // Com pagamento registado, não passa a consumo interno.
            terceiro = await (await c.PagarAsync(g, terceiro.Id, "DINHEIRO", 20m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            await g.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.ConsumoLimiteFuncionarioDia] = "0" }))
                .Esperar(HttpStatusCode.OK);
            await Consumir(g, terceiro, TipoConsumoInterno.Gerencia).Esperar(HttpStatusCode.UnprocessableEntity);
        }
        finally
        {
            await g.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.ConsumoLimiteFuncionarioDia] = "0" }))
                .Esperar(HttpStatusCode.OK);
        }
    }
}
