using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Várias contas na mesma mesa: mover produtos, contas separadas e mesas inteiras, para mesas livres ou com consumo.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ContasMesaTests(AplicacaoTeste app)
{
    private static int Linha(PedidoDto p, ProdutoDto produto) => p.Itens.Single(i => i.ProdutoId == produto.Id && !i.Cancelado).Id;

    private static async Task<ResultadoSeparacao> SepararAsync(HttpClient cliente, PedidoDto de, SepararConta dados, HttpStatusCode estado = HttpStatusCode.Created) =>
        await (await cliente.PostComChave($"/api/pedidos/{de.Id}/separar", CenarioVenda.Chave(), dados).Esperar(estado)).Ler<ResultadoSeparacao>();

    private static Task<MesaDto> MesaAsync(CenarioVenda c, MesaDto mesa) => c.Gerente.Obter<MesaDto>($"/api/mesas/{mesa.Id}");
    private static Task<PedidoDto> PedidoAsync(CenarioVenda c, int id) => c.Gerente.Obter<PedidoDto>($"/api/pedidos/{id}");

    [Fact]
    public async Task A_mesa_so_fica_livre_com_todas_as_contas_pagas_e_cada_conta_imprime_se_sozinha()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 2));
        var r = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(a, c.Bebida), 1)], null, null, a.RowVersion, Nome: "Dona Ana"));

        // A conta separada sai com a mesa, o nome e só o que é dela.
        var conta = await (await c.Gerente.Post($"/api/pedidos/{r.Destino.Id}/conta", new { terminalId = (int?)null, semImpressora = true }).Esperar(HttpStatusCode.OK)).Content.ReadAsStringAsync();
        Assert.Contains("Conta separada", conta);
        Assert.Contains("Dona Ana", conta);
        Assert.Contains(c.Mesa1.Nome, conta);
        Assert.DoesNotContain("Frango grelhado", conta);
        Assert.DoesNotContain("Conta separada",
            await (await c.Gerente.Post($"/api/pedidos/{a.Id}/conta", new { terminalId = (int?)null, semImpressora = true }).Esperar(HttpStatusCode.OK)).Content.ReadAsStringAsync());

        // Paga-se primeiro a conta da mesa: continua ocupada (não se abre outra) até a separada ser paga.
        await c.PagarAsync(c.Gerente, a.Id, "DINHEIRO", r.Origem.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(EstadoMesa.Ocupada, (await MesaAsync(c, c.Mesa1)).Estado);
        await c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(),
            new NovoPedido(TipoPedido.Mesa, c.Mesa1.Id, null, null, 2, null, null, null, false, null)).Esperar(HttpStatusCode.Conflict);
        await c.PagarAsync(c.Gerente, r.Destino.Id, "DINHEIRO", r.Destino.Total).Esperar(HttpStatusCode.Created);
        Assert.Equal(EstadoMesa.Livre, (await MesaAsync(c, c.Mesa1)).Estado);
    }

    [Fact]
    public async Task Produtos_passam_para_a_conta_escolhida_ou_para_uma_separada_nova_numa_mesa_com_consumo()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 5));
        var b = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Prato, 1));

        // Conta separada nova na mesa 2, ocupada.
        var r = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(a, c.Bebida), 1)], c.Mesa2.Id, null, a.RowVersion, NovaConta: true));
        Assert.Equal((c.Mesa2.Id, 1, 60m), (r.Destino.MesaId, r.Destino.ContaMesa, r.Destino.Total));
        // Com duas contas lá, sem dizer qual: recusado; indicada, entra nela.
        await c.Gerente.PostComChave($"/api/pedidos/{a.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(r.Origem, c.Bebida), 1)], c.Mesa2.Id, null, r.Origem.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        var r2 = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(r.Origem, c.Bebida), 1)], null, null, r.Origem.RowVersion, PedidoDestinoId: r.Destino.Id), HttpStatusCode.OK);
        Assert.Equal((r.Destino.Id, 120m), (r2.Destino.Id, r2.Destino.Total));
        Assert.Equal(b.Total, (await PedidoAsync(c, b.Id)).Total);

        // O garçom move entre contas da mesma mesa e junta-as, mas não passa nada para outra mesa.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        var mesa3 = await (await c.Gerente.Post("/api/mesas", new GuardarMesa(Unico("M", 8), c.Mesa1.ZonaId, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        var g = await c.AbrirMesaAsync(garcom, mesa3, (c.Prato, 1), (c.Bebida, 2));
        var g1 = await SepararAsync(garcom, g, new SepararConta([new(Linha(g, c.Bebida), 1)], null, null, g.RowVersion));
        var g2 = await SepararAsync(garcom, g, new SepararConta([new(Linha(g1.Origem, c.Bebida), 1)], null, null, g1.Origem.RowVersion, PedidoDestinoId: g1.Destino.Id), HttpStatusCode.OK);
        await garcom.PostComChave($"/api/pedidos/{g.Id}/separar", CenarioVenda.Chave(),
            new SepararConta([new(Linha(g2.Origem, c.Prato), 0.5m)], null, null, g2.Origem.RowVersion, PedidoDestinoId: b.Id)).Esperar(HttpStatusCode.Forbidden);
        var junta = await (await garcom.Post($"/api/pedidos/{g2.Destino.Id}/juntar", new JuntarPedidos(g.Id, g2.Destino.RowVersion, g2.Origem.RowVersion, null))
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(g.Total, junta.Total);
        var m3 = await MesaAsync(c, mesa3);
        Assert.Equal((EstadoMesa.Ocupada, 1), (m3.Estado, m3.PedidosAbertos));
    }

    [Fact]
    public async Task Conta_separada_transfere_se_para_mesa_livre_ou_com_consumo()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 1));
        var r = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(a, c.Bebida), 1)], null, null, a.RowVersion));

        // Mesa livre: passa a ser a conta dela, e a mesa de origem continua ocupada com o resto.
        var t = await (await c.Gerente.Post($"/api/pedidos/{r.Destino.Id}/transferir", new TransferirMesa(c.Mesa2.Id, null, r.Destino.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal((c.Mesa2.Id, 0), (t.MesaId, t.ContaMesa));
        Assert.Equal(EstadoMesa.Ocupada, (await MesaAsync(c, c.Mesa1)).Estado);

        // Mesa ocupada: só com «manter separada».
        await c.Gerente.Post($"/api/pedidos/{t.Id}/transferir", new TransferirMesa(c.Mesa1.Id, null, t.RowVersion)).Esperar(HttpStatusCode.Conflict);
        t = await (await c.Gerente.Post($"/api/pedidos/{t.Id}/transferir", new TransferirMesa(c.Mesa1.Id, null, t.RowVersion, ManterSeparada: true)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal((c.Mesa1.Id, 1), (t.MesaId, t.ContaMesa));
        Assert.Equal(EstadoMesa.Livre, (await MesaAsync(c, c.Mesa2)).Estado);
        Assert.Equal(2, (await MesaAsync(c, c.Mesa1)).PedidosAbertos);
    }

    [Fact]
    public async Task Mesa_inteira_passa_com_as_contas_separadas_ou_junta_tudo_numa_conta()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 2));
        var r = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(a, c.Bebida), 1)], null, null, a.RowVersion));
        var b = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));

        // Falta uma das contas na lista: 409 (o ecrã estava desactualizado).
        await c.Gerente.Post("/api/pedidos/mover-mesa", new MoverMesa(c.Mesa1.Id, c.Mesa2.Id, [new(a.Id, r.Origem.RowVersion)])).Esperar(HttpStatusCode.Conflict);

        await c.Gerente.Post("/api/pedidos/mover-mesa", new MoverMesa(c.Mesa1.Id, c.Mesa2.Id,
            [new(a.Id, r.Origem.RowVersion), new(r.Destino.Id, r.Destino.RowVersion)])).Esperar(HttpStatusCode.OK);
        Assert.Equal(EstadoMesa.Livre, (await MesaAsync(c, c.Mesa1)).Estado);
        var m2 = await MesaAsync(c, c.Mesa2);
        Assert.Equal((3, a.Total + b.Total), (m2.PedidosAbertos, m2.TotalAberto));
        var contas = (await c.Gerente.Obter<Pagina<PedidoResumo>>($"/api/pedidos?estado=Aberto&mesaId={c.Mesa2.Id}")).Itens.OrderBy(p => p.ContaMesa).ToList();
        Assert.Equal([(b.Id, 0), (a.Id, 1), (r.Destino.Id, 2)], contas.Select(p => (p.Id, p.ContaMesa)));

        // De volta a uma mesa com consumo, agora tudo numa só conta.
        var d = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Bebida, 1));
        var mover = new MoverMesa(c.Mesa2.Id, c.Mesa1.Id, [.. contas.Select(p => new VersaoConta(p.Id, p.RowVersion))], d.Id, d.RowVersion, "Grupo junto");
        var tudo = await (await c.Gerente.Post("/api/pedidos/mover-mesa", mover).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal((d.Id, a.Total + b.Total + d.Total), (tudo.Id, tudo.Total));
        Assert.Equal(EstadoMesa.Livre, (await MesaAsync(c, c.Mesa2)).Estado);
        Assert.Equal(EstadoPedido.Junto, (await PedidoAsync(c, a.Id)).Estado);

        // Sem permissão: recusado. Conta com pagamentos: não se junta, mas passa separada.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Post("/api/pedidos/mover-mesa", new MoverMesa(c.Mesa1.Id, c.Mesa2.Id, [new(d.Id, tudo.RowVersion)])).Esperar(HttpStatusCode.Forbidden);
        await c.PagarAsync(c.Gerente, d.Id, "DINHEIRO", 10m).Esperar(HttpStatusCode.Created);
        tudo = await PedidoAsync(c, d.Id);
        var e = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));
        await c.Gerente.Post("/api/pedidos/mover-mesa", new MoverMesa(c.Mesa1.Id, c.Mesa2.Id, [new(d.Id, tudo.RowVersion)], e.Id, e.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.Post("/api/pedidos/mover-mesa", new MoverMesa(c.Mesa1.Id, c.Mesa2.Id, [new(d.Id, tudo.RowVersion)])).Esperar(HttpStatusCode.OK);
        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(x => x.Accao == "pedido.transferir-mesa" && x.EntidadeId == d.Id.ToString()));
    }

    [Fact]
    public async Task Mover_para_outra_mesa_avisa_a_cozinha_so_do_que_ja_foi_enviado()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var cozinha = await (await c.Gerente.Post("/api/configuracoes/impressoras",
            new GuardarImpressora(Unico("Cozinha "), FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2), (c.Bebida, 1));
            a = await (await c.Gerente.Post($"/api/pedidos/{a.Id}/enviar-cozinha", new ComVersao(a.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
            // Separar na mesma mesa não avisa; passar a conta para outra mesa avisa, uma vez e só do prato.
            var r = await SepararAsync(c.Gerente, a, new SepararConta([new(Linha(a, c.Prato), 1)], null, null, a.RowVersion));
            await c.Gerente.Post($"/api/pedidos/{r.Destino.Id}/transferir", new TransferirMesa(c.Mesa2.Id, null, r.Destino.RowVersion)).Esperar(HttpStatusCode.OK);
            var aviso = Assert.Single(await app.Impressoras.EsperarAsync($"Da mesa {c.Mesa1.Nome} para a mesa {c.Mesa2.Nome}"));
            Assert.Contains("*** MUDOU DE MESA ***", aviso.Texto);
            Assert.Contains("1 x Frango grelhado", aviso.Texto);
            Assert.Contains(r.Destino.Numero, aviso.Texto);
        }
        finally
        {
            await c.Gerente.Post($"/api/configuracoes/impressoras/{cozinha.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public void O_talao_de_mudanca_de_mesa_avisa_a_cozinha_para_nao_repetir()
    {
        var doc = ComposicaoImpressao.Talao(new DadosTalao("Cozinha", "P-1", TipoPedido.Mesa, "7", null, null, new DateTime(2026, 12, 19, 13, 0, 0), null,
            [new ItemTalao(1, "Frango", null)], TipoTalao.MudancaMesa, "Da mesa 4 para a mesa 7"));
        var textos = doc.Linhas.Select(l => l.Texto).ToList();
        Assert.Contains("*** MUDOU DE MESA ***", textos);
        Assert.Contains("Da mesa 4 para a mesa 7", textos);
        Assert.Contains("1 x Frango", textos);
        Assert.StartsWith("Mudança de mesa", doc.Titulo);
    }
}
