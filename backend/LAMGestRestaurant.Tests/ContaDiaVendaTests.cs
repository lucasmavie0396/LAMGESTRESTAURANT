using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Vendas só no dia comercial em curso; conta sem nada enviado fecha-se sem anulação («Descartado»); retirar ou cancelar o
/// último produto fecha a conta e liberta a mesa.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ContaDiaVendaTests(AplicacaoTeste app)
{
    [Fact]
    public void Dia_comercial_conta_a_hora_de_fim_do_dia()
    {
        var maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo"); // UTC+2
        // 03:00 de 11/12 em Maputo = 01:00 UTC: com o fim às 06:00 ainda é dia 10; à meia-noite já é dia 11.
        var utc = new DateTime(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 12, 10), ConfiguracoesSistema.DiaComercialDe(utc, maputo, 6));
        Assert.Equal(new DateOnly(2026, 12, 11), ConfiguracoesSistema.DiaComercialDe(utc, maputo, 0));
        Assert.Equal(new DateOnly(2026, 12, 11), ConfiguracoesSistema.DiaComercialDe(utc.AddHours(4), maputo, 6)); // 07:00 locais
    }

    [Fact]
    public async Task Fechar_sem_pedido_nao_anula_e_liberta_a_mesa_e_o_ultimo_produto_tambem()
    {
        var c = await CenarioVenda.CriarAsync(app);

        // «Fechar sem pedido»: nada enviado nem pago.
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1), (c.Bebida, 2));
        var fechada = await (await c.Gerente.Post($"/api/pedidos/{conta.Id}/descartar", new ComVersao(conta.RowVersion)).Esperar(HttpStatusCode.OK))
            .Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Descartado, fechada.Estado);
        Assert.Equal(ServicoPedidos.MotivoDescartado, fechada.MotivoCancelamento);
        Assert.All(fechada.Itens, i => Assert.True(i.Cancelado));
        Assert.Equal(EstadoMesa.Livre, (await c.Gerente.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}")).Estado);

        // Com produtos enviados já não se descarta: «Cancelar pedido».
        var enviada = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        enviada = await (await c.Gerente.Post($"/api/pedidos/{enviada.Id}/enviar-cozinha", new ComVersao(enviada.RowVersion)).Esperar(HttpStatusCode.OK))
            .Ler<PedidoDto>();
        var recusa = await c.Gerente.Post($"/api/pedidos/{enviada.Id}/descartar", new ComVersao(enviada.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Cancelar pedido", await recusa.Content.ReadAsStringAsync());

        // Cancelar o último produto enviado fecha a conta como cancelada (com anulação) e liberta a mesa.
        var cancelada = await (await c.Gerente.Post($"/api/pedidos/{enviada.Id}/itens/{enviada.Itens[0].Id}/cancelar",
            new ComMotivo("Cliente desistiu", enviada.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Cancelado, cancelada.Estado);
        Assert.Equal(EstadoMesa.Livre, (await c.Gerente.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}")).Estado);

        // Retirar o último produto por enviar: conta descartada e mesa livre.
        var outra = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));
        var vazia = await (await c.Gerente.Post($"/api/pedidos/{outra.Id}/itens/{outra.Itens[0].Id}/remover", new ComVersao(outra.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Descartado, vazia.Estado);
        Assert.Equal(EstadoMesa.Livre, (await c.Gerente.Obter<MesaDto>($"/api/mesas/{c.Mesa2.Id}")).Estado);

        // Nada disto é anulação: só o cancelamento com produto enviado fica auditado como «pedido.cancelar».
        await using var db = app.CriarContexto();
        var ids = new[] { conta.Id.ToString(), outra.Id.ToString() };
        Assert.False(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "pedido.cancelar" && ids.Contains(a.EntidadeId)));
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "pedido.cancelar" && a.EntidadeId == enviada.Id.ToString()));
    }

    [Fact]
    public async Task Com_o_dia_de_outra_data_nao_abre_contas_nem_junta_produtos()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var aberta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        Assert.Null((await c.Gerente.Obter<EstadoVendaDia>("/api/caixa/dias/venda")).Bloqueio);

        await using var db = app.CriarContexto();
        Assert.False(await db.DiasOperacao.AnyAsync(d => d.Estado == EstadoDia.Aberto), "Outro teste deixou um dia aberto.");
        // Dia esquecido aberto (data antiga e única nesta base): os testes do dia de operação usam a data de hoje.
        var antigo = new DateOnly(2001, 1, 1).AddDays(Random.Shared.Next(0, 3000));
        var dia = new DiaOperacao { Data = antigo, Estado = EstadoDia.Aberto, UtilizadorAberturaId = await db.Users.Select(u => u.Id).FirstAsync(),
            AbertoEmUtc = DateTime.UtcNow.AddDays(-2) };
        db.DiasOperacao.Add(dia);
        await db.SaveChangesAsync();
        try
        {
            var estado = await c.Gerente.Obter<EstadoVendaDia>("/api/caixa/dias/venda");
            Assert.Contains(antigo.ToString("dd/MM/yyyy"), estado.Bloqueio);

            var nova = await c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Mesa, c.Mesa2.Id, null, null, 2, null, null, null,
                false, [new NovoItem(c.Prato.Id, 1, null)])).Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Contains("não pode abrir contas", await nova.Content.ReadAsStringAsync());
            await c.Gerente.Post($"/api/pedidos/{aberta.Id}/itens", new AdicionarItens([new NovoItem(c.Bebida.Id, 1, null)], aberta.RowVersion))
                .Esperar(HttpStatusCode.UnprocessableEntity);
            await c.Gerente.Put($"/api/pedidos/{aberta.Id}/itens/{aberta.Itens[0].Id}", new AlterarItem(3, null, aberta.RowVersion))
                .Esperar(HttpStatusCode.UnprocessableEntity);

            // O que já está na conta envia-se e a conta recebe-se (no caixa antigo, antes de o fechar).
            aberta = await (await c.Gerente.Post($"/api/pedidos/{aberta.Id}/enviar-cozinha", new ComVersao(aberta.RowVersion)).Esperar(HttpStatusCode.OK))
                .Ler<PedidoDto>();
            await c.PagarAsync(c.Gerente, aberta.Id, "DINHEIRO", aberta.Total).Esperar(HttpStatusCode.Created);
        }
        finally
        {
            dia.Estado = EstadoDia.Anulado;
            dia.MotivoAnulacao = "Teste";
            await db.SaveChangesAsync();
        }
        Assert.Null((await c.Gerente.Obter<EstadoVendaDia>("/api/caixa/dias/venda")).Bloqueio);
    }

    [Fact]
    public async Task Caixa_de_outro_dia_diz_quem_o_abriu_e_so_fala_de_contas_quando_as_ha()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        await using var db = app.CriarContexto();
        Assert.False(await db.DiasOperacao.AnyAsync(d => d.Estado == EstadoDia.Aberto), "Outro teste deixou um dia aberto.");
        var sessao = await db.SessoesCaixa.FirstAsync(s => s.Id == c.Sessao.Id);
        var original = sessao.AbertaEmUtc;
        sessao.AbertaEmUtc = DateTime.UtcNow.AddDays(-3);
        await db.SaveChangesAsync();
        var url = $"/api/caixa/dias/venda?terminalId={c.Sessao.TerminalId}";
        try
        {
            // A conta é de hoje: o aviso não fala de contas; diz quem abriu o caixa e o que fazer.
            var bloqueio = (await c.Gerente.Obter<EstadoVendaDia>(url)).Bloqueio!;
            Assert.Contains($"por {c.Sessao.AbertaPor}", bloqueio);
            Assert.DoesNotContain("conta", bloqueio.Replace("contas nem", ""));
            Assert.EndsWith("Feche esse caixa e abra-o de novo (menu Caixa).", bloqueio);

            // Uma conta de há 3 dias ainda aberta: o aviso pede para a receber primeiro.
            await db.Pedidos.Where(p => p.Id == conta.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CriadoEmUtc, DateTime.UtcNow.AddDays(-3)));
            Assert.Contains("Há 1 conta aberta de um dia anterior: receba-a primeiro.", (await c.Gerente.Obter<EstadoVendaDia>(url)).Bloqueio);
        }
        finally
        {
            await db.SessoesCaixa.Where(s => s.Id == c.Sessao.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AbertaEmUtc, original));
        }
        var enviada = await (await c.Gerente.Post($"/api/pedidos/{conta.Id}/enviar-cozinha", new ComVersao((await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{conta.Id}")).RowVersion)).Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        await c.PagarAsync(c.Gerente, enviada.Id, "DINHEIRO", enviada.Total).Esperar(HttpStatusCode.Created);
        Assert.Null((await c.Gerente.Obter<EstadoVendaDia>(url)).Bloqueio);
    }

}
