using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Nome do cliente ao abrir a mesa (configuração «não», «opcional» ou «obrigatório») e relatório de descontos.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class NomeClienteMesaTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    private static DateOnly Hoje() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Maputo));
    // Desde ontem: um pedido fechado logo antes da meia-noite continua no período.
    private static string Periodo() => $"desde={Hoje().AddDays(-1):yyyy-MM-dd}&ate={Hoje():yyyy-MM-dd}";

    private static Task Modo(HttpClient c, string modo) =>
        c.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.PosNomeClienteMesa] = modo }))
            .Esperar(HttpStatusCode.OK);

    private static Task<HttpResponseMessage> Abrir(CenarioVenda c, MesaDto mesa, string? nome) =>
        c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Mesa, mesa.Id, null, null, 2, null, null, null, false,
            [new NovoItem(c.Prato.Id, 1, null)], NomeEntrega: nome));

    [Fact]
    public async Task Obrigatorio_pede_o_nome_ao_abrir_a_mesa_e_o_nome_sai_no_mapa_no_talao_e_na_conta()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        Assert.Equal("nao", (await g.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas")).Pos.NomeClienteMesa);
        await g.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.PosNomeClienteMesa] = "talvez" }))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        try
        {
            await Modo(g, "obrigatorio");
            Assert.Equal("obrigatorio", (await g.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas")).Pos.NomeClienteMesa);

            // Sem nome não abre (nem só com espaços); com nome abre e o nome aparece na mesa.
            await Abrir(c, c.Mesa1, null).Esperar(HttpStatusCode.UnprocessableEntity);
            await Abrir(c, c.Mesa1, "   ").Esperar(HttpStatusCode.UnprocessableEntity);
            var pedido = await (await Abrir(c, c.Mesa1, "  Sr. João ").Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.Equal("Sr. João", pedido.NomeEntrega);
            Assert.Equal("Sr. João", (await g.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}")).NomeCliente);
            Assert.Null((await g.Obter<MesaDto>($"/api/mesas/{c.Mesa2.Id}")).NomeCliente);

            // Corrigir o nome: vazio é recusado (obrigatório); o novo nome fica na mesa e no histórico.
            await g.Post($"/api/pedidos/{pedido.Id}/nome-cliente", new NomeClientePedido(" ", pedido.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
            pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/nome-cliente", new NomeClientePedido("Dona Maria", pedido.RowVersion))
                .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            Assert.Equal("Dona Maria", pedido.NomeEntrega);
            Assert.Equal("Dona Maria", (await g.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}")).NomeCliente);
            // Comentário do pedido comprido (mais de 30 caracteres) também se grava.
            pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/comentario", new Comentario("Cliente com pressa, trazer tudo junto e a conta logo", pedido.RowVersion))
                .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            Assert.Equal("Cliente com pressa, trazer tudo junto e a conta logo", pedido.Observacoes);
            var item = pedido.Itens[0];
            pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/itens/{item.Id}/comentario", new Comentario("Bem passado, sem sal, molho de piri-piri à parte", pedido.RowVersion))
                .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            Assert.Equal("Bem passado, sem sal, molho de piri-piri à parte", pedido.Itens[0].Observacoes);
            // Versão antiga: 409.
            await g.Post($"/api/pedidos/{pedido.Id}/nome-cliente", new NomeClientePedido("Outro", c.Mesa1.RowVersion)).Esperar(HttpStatusCode.Conflict);

            // Talão da cozinha e conta com o nome.
            var talao = TextoDocumento.De(ComposicaoImpressao.Talao(new DadosTalao("Cozinha", pedido.Numero, TipoPedido.Mesa, c.Mesa1.Nome, null, null,
                DateTime.Now, null, [new ItemTalao(1, "Frango grelhado", null, null)], Cliente: pedido.NomeEntrega)));
            Assert.Contains("Cliente: Dona Maria", talao);
            Assert.Contains("Cliente: Dona Maria", TextoDocumento.De(ComposicaoImpressao.Conta(pedido, new DadosEstabelecimento("Teste", null, null, null, "MT"), DateTime.Now)));

            // Opcional: abre sem nome, e o nome pode ser retirado depois.
            await Modo(g, "opcional");
            var semNome = await (await Abrir(c, c.Mesa2, null).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            Assert.Null(semNome.NomeEntrega);
            pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/nome-cliente", new NomeClientePedido(null, pedido.RowVersion))
                .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            Assert.Null(pedido.NomeEntrega);
            Assert.Null((await g.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}")).NomeCliente);
        }
        finally
        {
            await Modo(g, "nao");
        }
    }

    [Fact]
    public async Task Relatorio_de_descontos_mostra_quem_deu_o_desconto_pedido_a_pedido()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var antes = await g.Obter<RelatorioDescontos>($"/api/relatorios/descontos?{Periodo()}");

        // 10 % sobre 901,00 (2 pratos) = 90,10; outro pedido sem desconto não entra.
        var pedido = await c.AbrirMesaAsync(g, c.Mesa1, (c.Prato, 2));
        pedido = await (await g.Post($"/api/pedidos/{pedido.Id}/desconto", new AplicarDesconto(null, 10m, pedido.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(90.10m, pedido.Desconto);
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        var sem = await c.AbrirMesaAsync(g, c.Mesa2, (c.Bebida, 1));
        await c.PagarAsync(g, sem.Id, "DINHEIRO", sem.Total).Esperar(HttpStatusCode.Created);

        var r = await g.Obter<RelatorioDescontos>($"/api/relatorios/descontos?{Periodo()}");
        Assert.Equal(antes.Pedidos + 1, r.Pedidos);
        Assert.Equal(antes.Total + 90.10m, r.Total);
        var linha = Assert.Single(r.Lista, l => l.PedidoId == pedido.Id);
        Assert.Equal((901m, 90.10m, 10m, 810.90m, "10%"), (linha.Subtotal, linha.Desconto, linha.Percentagem, linha.Total, linha.PercentagemEscrita));
        Assert.False(string.IsNullOrEmpty(linha.DadoPor));
        Assert.Equal(c.Mesa1.Nome, linha.Mesa);
        Assert.DoesNotContain(r.Lista, l => l.PedidoId == sem.Id);
        Assert.Contains(r.PorOperador, o => o.Rotulo == linha.DadoPor && o.Valor >= 90.10m);

        var documento = TextoDocumento.De(await g.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.Descontos}&{Periodo()}"));
        Assert.Contains("DESCONTOS", documento.ToUpperInvariant());
        Assert.Contains(pedido.Numero, documento);
    }
}
