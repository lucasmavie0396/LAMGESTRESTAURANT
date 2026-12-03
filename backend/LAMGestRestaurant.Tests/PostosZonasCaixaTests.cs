using System.Net;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Zonas só em certos postos, vendas por posto e por zona (relatório e fechos) e «um caixa por posto» partilhado pelos operadores.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PostosZonasCaixaTests(AplicacaoTeste app)
{
    private async Task OpcaoAsync(string chave, bool ligada)
    {
        await using var db = app.CriarContexto();
        var c = await db.Configuracoes.SingleAsync(x => x.Chave == chave);
        c.Valor = ligada ? "true" : "false";
        await db.SaveChangesAsync();
    }

    private static DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));

    [Fact]
    public async Task Zona_so_aparece_nos_postos_escolhidos_e_o_pedido_guarda_a_zona()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var a = await (await g.Post("/api/terminais", new GuardarTerminal(Unico("PA "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        var b = await (await g.Post("/api/terminais", new GuardarTerminal(Unico("PB "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        var esplanada = await (await g.Post("/api/zonas", new GuardarZona(Unico("Esplanada "), 0, null, [a.Id])).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        Assert.Equal([a.Id], esplanada.Postos!);
        var mesa = await (await g.Post("/api/mesas", new GuardarMesa(Unico("E", 8), esplanada.Id, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();

        // Listas do posto: a zona (e as mesas) só aparecem no posto A; a zona sem postos aparece em todos; sem posto, tudo.
        Assert.DoesNotContain(await g.Obter<List<ZonaDto>>($"/api/zonas?terminalId={b.Id}"), z => z.Id == esplanada.Id);
        Assert.Contains(await g.Obter<List<ZonaDto>>($"/api/zonas?terminalId={b.Id}"), z => z.Id == c.Mesa1.ZonaId);
        Assert.Contains(await g.Obter<List<ZonaDto>>($"/api/zonas?terminalId={a.Id}"), z => z.Id == esplanada.Id);
        Assert.Contains(await g.Obter<List<ZonaDto>>("/api/zonas"), z => z.Id == esplanada.Id);
        Assert.DoesNotContain(await g.Obter<List<MesaDto>>($"/api/mesas?terminalId={b.Id}"), m => m.Id == mesa.Id);
        Assert.Contains(await g.Obter<List<MesaDto>>($"/api/mesas?terminalId={a.Id}"), m => m.Id == mesa.Id);

        // O servidor recusa abrir a mesa noutro posto; no posto certo (ou sem posto, ex.: tablets) abre e grava a zona.
        NovoPedido Novo(int? terminal) => new(TipoPedido.Mesa, mesa.Id, null, null, 2, null, null, null, false, [new NovoItem(c.Bebida.Id, 1, null)], TerminalId: terminal);
        var recusa = await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Novo(b.Id)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não está disponível neste posto", await recusa.Content.ReadAsStringAsync());
        var pedido = await (await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Novo(a.Id)).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        await using (var db = app.CriarContexto())
            Assert.Equal(esplanada.Id, (await db.Pedidos.SingleAsync(p => p.Id == pedido.Id)).ZonaId);

        // Transferir para uma mesa de outra zona muda a zona do pedido.
        await g.Post($"/api/pedidos/{pedido.Id}/transferir", new TransferirMesa(c.Mesa2.Id, null, pedido.RowVersion)).Esperar(HttpStatusCode.OK);
        await using (var db = app.CriarContexto())
            Assert.Equal(c.Mesa2.ZonaId, (await db.Pedidos.SingleAsync(p => p.Id == pedido.Id)).ZonaId);

        // Editar sem postos mantém-nos; lista vazia volta a «todos»; posto inexistente é recusado; a mudança fica auditada.
        Assert.Equal([a.Id], (await (await g.Put($"/api/zonas/{esplanada.Id}", new GuardarZona(esplanada.Nome, 0)).Esperar(HttpStatusCode.OK)).Ler<ZonaDto>()).Postos!);
        await g.Put($"/api/zonas/{esplanada.Id}", new GuardarZona(esplanada.Nome, 0, null, [int.MaxValue])).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Empty((await (await g.Put($"/api/zonas/{esplanada.Id}", new GuardarZona(esplanada.Nome, 0, null, [])).Esperar(HttpStatusCode.OK)).Ler<ZonaDto>()).Postos!);
        Assert.Contains(await g.Obter<List<ZonaDto>>($"/api/zonas?terminalId={b.Id}"), z => z.Id == esplanada.Id);
        await using (var db = app.CriarContexto())
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "zona.postos" && r.EntidadeId == esplanada.Id.ToString()));
    }

    [Fact]
    public async Task Relatorio_de_vendas_por_posto_e_por_zona_e_fecho_de_caixa_por_zona()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2), (c.Bebida, 1));
        await c.PagarAsync(c.Gerente, pedido.Id, "DINHEIRO", 961m).Esperar(HttpStatusCode.Created);

        var hoje = Hoje();
        var r = await c.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}");
        var posto = Assert.Single(r.PorPosto!, l => l.Rotulo == c.Sessao.Terminal);
        Assert.Equal((961m, 1), (posto.Valor, posto.Quantidade));
        var zona = Assert.Single(r.PorZona!, l => l.Rotulo == c.Mesa1.ZonaNome);
        Assert.Equal((961m, 1), (zona.Valor, zona.Quantidade));
        var documento = TextoDocumento.De(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=Vendas&desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}"));
        Assert.Contains("POR POSTO", documento.ToUpperInvariant());
        Assert.Contains($"{c.Mesa1.ZonaNome} | 1 | 961,00", documento);

        // Fecho de caixa: as vendas por zona só saem com a opção ligada.
        var dinheiro = c.Metodos["DINHEIRO"];
        var versao = (await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{c.Sessao.Id}")).RowVersion;
        await c.Gerente.Post($"/api/caixa/sessoes/{c.Sessao.Id}/fechar", new FecharCaixa([new ContagemMetodo(dinheiro, 1961m)], null, versao)).Esperar(HttpStatusCode.OK);
        var url = $"/api/relatorios/documento?tipo=FechoCaixa&sessaoId={c.Sessao.Id}";
        Assert.DoesNotContain("Vendas por zona", TextoDocumento.De(await c.Gerente.Obter<DocumentoImpressao>(url)));
        await OpcaoAsync(ChavesConfiguracao.FechoPorZona, true);
        try
        {
            var fecho = TextoDocumento.De(await c.Gerente.Obter<DocumentoImpressao>(url));
            Assert.Contains("VENDAS POR ZONA", fecho.ToUpperInvariant());
            Assert.Contains($"{c.Mesa1.ZonaNome} | 1 | 961,00", fecho);
        }
        finally
        {
            await OpcaoAsync(ChavesConfiguracao.FechoPorZona, false);
        }
    }

    [Fact]
    public async Task Um_caixa_por_posto_e_partilhado_pelos_operadores_desse_posto()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var (op1, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        var (op2, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        var terminal = await (await admin.Post("/api/terminais", new GuardarTerminal(Unico("Partilhado "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        var dinheiro = c.Metodos["DINHEIRO"];

        // Com caixas abertos, a opção não muda (misturaria as duas regras).
        var mudar = await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.SessaoPorPosto] = "true" }))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Feche todos os caixas", await mudar.Content.ReadAsStringAsync());

        // Por operador (o normal): o caixa do op1 é só dele.
        var sessao = await (await op1.Post("/api/caixa/sessoes", new AbrirCaixa(terminal.Id, 100m, null)).Esperar(HttpStatusCode.Created)).Ler<SessaoCaixaDto>();
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Bebida, 1));
        Assert.Equal(HttpStatusCode.NoContent, (await op2.GetAsync($"/api/caixa/terminais/{terminal.Id}/sessao-aberta")).StatusCode);
        await op2.PostComChave($"/api/pedidos/{pedido.Id}/pagamentos", CenarioVenda.Chave(), new RegistarPagamento(sessao.Id, dinheiro, 60m, 60m, null))
            .Esperar(HttpStatusCode.Forbidden);

        await OpcaoAsync(ChavesConfiguracao.SessaoPorPosto, true);
        try
        {
            // Por posto: o op2 não abre outro caixa no mesmo posto, trabalha no do op1, recebe e fecha-o.
            var recusa = await op2.Post("/api/caixa/sessoes", new AbrirCaixa(terminal.Id, 0m, null)).Esperar(HttpStatusCode.Conflict);
            Assert.Contains("já está aberto", await recusa.Content.ReadAsStringAsync());
            var partilhada = await op2.Obter<SessaoCaixaDto>($"/api/caixa/terminais/{terminal.Id}/sessao-aberta");
            Assert.Equal(sessao.Id, partilhada.Id);
            await op2.PostComChave($"/api/pedidos/{pedido.Id}/pagamentos", CenarioVenda.Chave(), new RegistarPagamento(sessao.Id, dinheiro, 60m, 60m, null))
                .Esperar(HttpStatusCode.Created);
            Assert.Contains((await op2.Obter<Application.Comum.Pagina<SessaoCaixaResumo>>("/api/caixa/sessoes?tamanho=200")).Itens, s => s.Id == sessao.Id);
            var versao = (await op2.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{sessao.Id}")).RowVersion;
            var fechada = await (await op2.Post($"/api/caixa/sessoes/{sessao.Id}/fechar", new FecharCaixa([new ContagemMetodo(dinheiro, 160m)], null, versao))
                .Esperar(HttpStatusCode.OK)).Ler<SessaoCaixaDto>();
            Assert.Equal((EstadoSessaoCaixa.Fechada, 0m), (fechada.Estado, fechada.TotalDiferenca));

            // Com o caixa do posto fechado, o op2 abre o seu e o op1 passa a trabalhar nele.
            var novo = await (await op2.Post("/api/caixa/sessoes", new AbrirCaixa(terminal.Id, 0m, null)).Esperar(HttpStatusCode.Created)).Ler<SessaoCaixaDto>();
            Assert.Equal(novo.Id, (await op1.Obter<SessaoCaixaDto>($"/api/caixa/terminais/{terminal.Id}/sessao-aberta")).Id);
            var v2 = (await op1.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{novo.Id}")).RowVersion;
            await op1.Post($"/api/caixa/sessoes/{novo.Id}/fechar", new FecharCaixa([new ContagemMetodo(dinheiro, 0m)], null, v2)).Esperar(HttpStatusCode.OK);
        }
        finally
        {
            await OpcaoAsync(ChavesConfiguracao.SessaoPorPosto, false);
        }
    }
}
