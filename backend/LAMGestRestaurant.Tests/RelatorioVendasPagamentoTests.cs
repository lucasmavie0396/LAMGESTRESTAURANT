using System.Net;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>Relatório «Vendas por tipo de pagamento»: o total do resumo de vendas, repartido pelas formas de pagamento.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RelatorioVendasPagamentoTests(AplicacaoTeste app)
{
    /// <summary>Dias antigos, sem vendas dos outros testes (a base é partilhada).</summary>
    private static readonly DateOnly Dia1 = new(2019, 8, 5), Dia2 = Dia1.AddDays(1);

    [Fact]
    public async Task Reparte_as_vendas_pelos_tipos_de_pagamento_e_bate_com_o_resumo()
    {
        var a = await CenarioVenda.CriarAsync(app);
        var b = await CenarioVenda.CriarAsync(app);

        // Dia 1, posto A: uma conta paga de duas formas. Dia 2, posto B: dinheiro e Cartão Evento (não é dinheiro novo). E uma conta estornada.
        var mista = await a.AbrirMesaAsync(a.Gerente, a.Mesa1, (a.Prato, 2), (a.Bebida, 1)); // 961
        await a.PagarAsync(a.Gerente, mista.Id, "DINHEIRO", 900m).Esperar(HttpStatusCode.Created);
        await a.PagarAsync(a.Gerente, mista.Id, "CARTAO", 61m, referencia: "REF-771").Esperar(HttpStatusCode.Created);
        var simples = await b.AbrirMesaAsync(b.Gerente, b.Mesa1, (b.Bebida, 3)); // 180
        await b.PagarAsync(b.Gerente, simples.Id, "DINHEIRO", 180m).Esperar(HttpStatusCode.Created);
        var evento = await b.AbrirMesaAsync(b.Gerente, b.Mesa1, (b.Bebida, 1)); // 60
        await b.PagarAsync(b.Gerente, evento.Id, "DINHEIRO", 60m).Esperar(HttpStatusCode.Created);
        var estornada = await b.AbrirMesaAsync(b.Gerente, b.Mesa1, (b.Bebida, 2)); // 120
        await b.PagarAsync(b.Gerente, estornada.Id, "DINHEIRO", 120m).Esperar(HttpStatusCode.Created);
        var (dinheiro, cartao, cartaoEvento) = (a.Metodos["DINHEIRO"], a.Metodos["CARTAO"], a.Metodos["CARTAO_EVENTO"]);
        await using (var db = app.CriarContexto())
        {
            var ids = new[] { mista.Id, simples.Id, evento.Id, estornada.Id };
            foreach (var p in await db.Pedidos.Where(p => ids.Contains(p.Id)).ToListAsync())
            {
                p.FechadoEmUtc = (p.Id == mista.Id ? Dia1 : Dia2).ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc);
                if (p.Id == estornada.Id) p.Estado = EstadoPedido.Estornado;
            }
            await db.SaveChangesAsync();
            await db.Pagamentos.Where(p => p.PedidoId == evento.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.MetodoPagamentoId, cartaoEvento));
        }

        var periodo = $"desde={Dia1:yyyy-MM-dd}&ate={Dia2:yyyy-MM-dd}";
        Task<RelatorioVendasPagamento> Obter(string extra = "") => a.Gerente.Obter<RelatorioVendasPagamento>($"/api/relatorios/vendas-pagamento?{periodo}{extra}");
        var resumo = await a.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?{periodo}");

        var r = await Obter();
        Assert.Equal((resumo.TotalVendas, 1201m, 4, 300.25m, 60m), (r.Total, r.TotalGeral, r.Pagamentos, r.Media, r.SemEntrada));
        Assert.Equal([(dinheiro, 2, 1080m, false), (cartao, 1, 61m, false), (cartaoEvento, 1, 60m, true)], r.Tipos.Select(t => (t.Id, t.Pagamentos, t.Total, t.SemEntrada)));
        Assert.Equal([new VendaDia(Dia1, 900m, 1), new VendaDia(Dia2, 180m, 1)], r.Tipos[0].Dias);
        Assert.Equal([(a.Sessao.Terminal, 900m), (b.Sessao.Terminal, 180m)], r.Tipos[0].Postos.Select(p => (p.Rotulo, p.Valor)));
        Assert.All(r.Tipos, t => Assert.Equal((t.Total, t.Total), (t.Dias.Sum(d => d.Total), t.Postos.Sum(p => p.Valor))));
        Assert.Equal(("REF-771", mista.Numero, a.Sessao.Terminal), r.Lista.Itens.Where(p => p.Valor == 61m).Select(p => (p.Referencia, p.Pedido, p.Posto)).Single());
        Assert.False(r.Filtrado);

        // Por páginas: os totais continuam a ser de tudo.
        var segunda = await Obter("&pagina=2&tamanho=3");
        Assert.Equal((1, 4, 1201m), (segunda.Lista.Itens.Count, segunda.Lista.Total, segunda.Total));
        Assert.Equal(4, (await Obter("&todas=true&tamanho=1")).Lista.Itens.Count);

        // Só alguns tipos; os que não existem não contam e o escolhido sem pagamentos aparece a zeros.
        var mpesa = a.Metodos["MPESA"];
        var alguns = await Obter($"&tipos={cartao},{mpesa},999999999,x");
        Assert.Equal([(cartao, 61m), (mpesa, 0m)], alguns.Tipos.Select(t => (t.Id, t.Total)));
        Assert.Equal((true, 61m, 1201m, 1), (alguns.Filtrado, alguns.Total, alguns.TotalGeral, alguns.Lista.Total));
        Assert.False((await Obter("&tipos=999999999")).Filtrado);

        // Datas escolhidas à mão: só o dia 1.
        Assert.Equal(961m, (await a.Gerente.Obter<RelatorioVendasPagamento>($"/api/relatorios/vendas-pagamento?desde={Dia1:yyyy-MM-dd}&ate={Dia1:yyyy-MM-dd}")).Total);

        var folha = await a.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=VendasPorPagamento&{periodo}");
        var texto = TextoDocumento.De(folha).Replace('\u00a0', ' ');
        Assert.Contains("VENDAS POR TIPO DE PAGAMENTO", texto);
        Assert.Contains("1 201,00", texto);
        Assert.Contains("sem entrar dinheiro novo", texto);
        Assert.DoesNotContain("REF-771", texto);
        var detalhado = await a.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=VendasPorPagamentoDetalhado&{periodo}");
        Assert.Contains("REF-771", TextoDocumento.De(detalhado));
        var parcial = await a.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=VendasPorPagamentoDetalhado&{periodo}&grupos={cartao}");
        var textoParcial = TextoDocumento.De(parcial).Replace('\u00a0', ' ');
        Assert.Contains("TOTAL DOS ESCOLHIDOS", textoParcial);
        Assert.Contains("5,1% de tudo o que foi pago no período (1 201,00 MT).", textoParcial);
        Assert.DoesNotContain(simples.Numero, textoParcial);
        // PERIODICO_COPIA=pasta: guarda as folhas em PDF para as ver.
        if (Environment.GetEnvironmentVariable("PERIODICO_COPIA") is { Length: > 0 } pasta)
            foreach (var largura in new[] { 210, 80, 58 })
                await File.WriteAllBytesAsync(Path.Combine(pasta, $"pagamento-{largura}.pdf"), new Infrastructure.Impressao.GeradorPdf().Gerar(largura, detalhado));

        // Sem vendas: vazio. E só com permissão de relatórios de vendas.
        Assert.Empty((await a.Gerente.Obter<RelatorioVendasPagamento>("/api/relatorios/vendas-pagamento?desde=2018-01-01&ate=2018-01-31")).Tipos);
        var pos = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        await pos.GetAsync($"/api/relatorios/vendas-pagamento?{periodo}").Esperar(HttpStatusCode.Forbidden);
        await pos.GetAsync($"/api/relatorios/documento?tipo=VendasPorPagamento&{periodo}").Esperar(HttpStatusCode.Forbidden);
    }
}
