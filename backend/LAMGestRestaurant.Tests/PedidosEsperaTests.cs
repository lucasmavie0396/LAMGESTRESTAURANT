using System.Net;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>Tablet sem servidor: cópia das contas abertas e pedidos em espera, lançados uma só vez quando o servidor volta.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PedidosEsperaTests(AplicacaoTeste app)
{
    private static LancarEspera Espera(CenarioVenda c, int? pedidoId, params (ProdutoDto Produto, decimal Quantidade)[] itens) =>
        new(c.Mesa1.Id, pedidoId, [.. itens.Select(i => new NovoItem(i.Produto.Id, i.Quantidade, null))], AnotadoEmUtc: DateTime.UtcNow.AddMinutes(-10));

    private static async Task<EsperaLancada> LancarAsync(HttpClient cliente, string chave, LancarEspera dados) =>
        await (await cliente.PostComChave("/api/pedidos/espera", chave, dados).Esperar(HttpStatusCode.OK)).Ler<EsperaLancada>();

    [Fact]
    public async Task Mesa_livre_abre_conta_e_segue_para_a_cozinha_uma_so_vez()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var chave = CenarioVenda.Chave();
        var dados = Espera(c, null, (c.Prato, 2), (c.Bebida, 1));
        var primeira = await LancarAsync(c.Gerente, chave, dados);
        var segunda = await LancarAsync(c.Gerente, chave, dados);

        Assert.Null(primeira.Aviso);
        Assert.Equal((primeira.Pedido.Id, 961m, 2), (segunda.Pedido.Id, segunda.Pedido.Total, segunda.Pedido.Itens.Count));
        Assert.DoesNotContain(segunda.Pedido.Itens, i => i.EstadoCozinha == EstadoItemCozinha.NaoEnviado);
        await using var db = app.CriarContexto();
        Assert.Equal(1, await db.RegistosAuditoria.CountAsync(a => a.Accao == "pedido.espera" && a.EntidadeId == primeira.Pedido.Id.ToString()));
    }

    [Fact]
    public async Task Junta_a_conta_aberta_uma_so_vez_mesmo_com_repeticoes_ao_mesmo_tempo()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        var chave = CenarioVenda.Chave();
        var dados = Espera(c, conta.Id, (c.Bebida, 3));

        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.Gerente.PostComChave("/api/pedidos/espera", chave, dados)));
        Assert.Contains(respostas, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(respostas, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));

        var final = (await LancarAsync(c.Gerente, chave, dados)).Pedido;
        Assert.Equal((conta.Id, 630.50m), (final.Id, final.Total));
        Assert.Equal(3m, final.Itens.Where(i => i.ProdutoId == c.Bebida.Id).Sum(i => i.Quantidade));
        Assert.DoesNotContain(final.Itens, i => i.EstadoCozinha == EstadoItemCozinha.NaoEnviado);
    }

    [Fact]
    public async Task Conta_fechada_ou_mesa_entretanto_ocupada_recusam_sem_lancar_nada()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        // Anotado com a mesa livre, mas outro já a abriu: não se junta sozinho a uma conta que ninguém viu.
        await c.Gerente.PostComChave("/api/pedidos/espera", CenarioVenda.Chave(), Espera(c, null, (c.Bebida, 1))).Esperar(HttpStatusCode.Conflict);
        await c.PagarAsync(c.Gerente, conta.Id, "DINHEIRO", conta.Total).Esperar(HttpStatusCode.Created);
        var chave = CenarioVenda.Chave();
        await c.Gerente.PostComChave("/api/pedidos/espera", chave, Espera(c, conta.Id, (c.Bebida, 1))).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Equal(conta.Total, (await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{conta.Id}")).Total);
        // Depois de rever: a mesma anotação abre uma conta nova.
        var nova = await LancarAsync(c.Gerente, chave, Espera(c, null, (c.Bebida, 1)));
        Assert.NotEqual(conta.Id, nova.Pedido.Id);
    }

    [Fact]
    public async Task Sem_chave_ou_sem_produtos_e_recusado()
    {
        var c = await CenarioVenda.CriarAsync(app);
        await c.Gerente.Post("/api/pedidos/espera", Espera(c, null, (c.Bebida, 1))).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.PostComChave("/api/pedidos/espera", CenarioVenda.Chave(), Espera(c, null)).Esperar(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Copia_traz_os_produtos_por_conta_e_esconde_as_mesas_de_outros_a_quem_nao_as_pode_ver()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2), (c.Bebida, 1));
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        var dele = await c.AbrirMesaAsync(garcom, c.Mesa2, (c.Bebida, 1));

        var copia = (await c.Gerente.Obter<CopiaPos>("/api/pos/copia")).Contas.Single(x => x.Id == conta.Id);
        Assert.Equal((c.Mesa1.Id, 961m, 961m), (copia.MesaId, copia.Total, copia.EmDivida));
        Assert.Equal([("Frango grelhado", 2m, false), ("Refrigerante", 1m, false)], copia.Itens.Select(i => (i.NomeProduto, i.Quantidade, i.Enviado)));

        var doGarcom = (await garcom.Obter<CopiaPos>("/api/pos/copia")).Contas;
        Assert.Contains(doGarcom, x => x.Id == dele.Id);
        Assert.DoesNotContain(doGarcom, x => x.Id == conta.Id);
        // E também não lança na mesa do gerente.
        await garcom.PostComChave("/api/pedidos/espera", CenarioVenda.Chave(), Espera(c, conta.Id, (c.Bebida, 1))).Esperar(HttpStatusCode.Forbidden);
    }
}
