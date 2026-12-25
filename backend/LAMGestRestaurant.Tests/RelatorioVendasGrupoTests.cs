using System.Net;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>Relatórios «Vendas por posto» e «Vendas por zona»: os mesmos totais do resumo de vendas, repartidos.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class RelatorioVendasGrupoTests(AplicacaoTeste app)
{
    /// <summary>Dias antigos, sem vendas dos outros testes (a base é partilhada).</summary>
    private static readonly DateOnly Dia1 = new(2019, 5, 6), Dia2 = Dia1.AddDays(1);

    [Fact]
    public async Task Reparte_as_vendas_por_posto_e_por_zona_e_bate_com_o_resumo()
    {
        // Dois cenários: dois postos (cada um com o seu caixa) e duas zonas.
        var a = await CenarioVenda.CriarAsync(app);
        var b = await CenarioVenda.CriarAsync(app);

        // Posto A: mesa da zona A (com dois métodos) e um take away. Posto B: mesa da zona B e outra da zona A.
        var mesaA = await a.AbrirMesaAsync(a.Gerente, a.Mesa1, (a.Prato, 2), (a.Bebida, 1)); // 961
        await a.PagarAsync(a.Gerente, mesaA.Id, "DINHEIRO", 900m).Esperar(HttpStatusCode.Created);
        await a.PagarAsync(a.Gerente, mesaA.Id, "CARTAO", 61m).Esperar(HttpStatusCode.Created);
        var levar = await (await a.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.TakeAway, null, null, null, 1, null, null, null, false,
            [new NovoItem(a.Bebida.Id, 2, null)])).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>(); // 120
        await a.PagarAsync(a.Gerente, levar.Id, "DINHEIRO", 120m).Esperar(HttpStatusCode.Created);
        var mesaB = await b.AbrirMesaAsync(b.Gerente, b.Mesa1, (b.Bebida, 1)); // 60
        await b.PagarAsync(b.Gerente, mesaB.Id, "DINHEIRO", 60m).Esperar(HttpStatusCode.Created);
        var mesaAnoB = await b.AbrirMesaAsync(b.Gerente, a.Mesa2, (b.Bebida, 3)); // 180
        await b.PagarAsync(b.Gerente, mesaAnoB.Id, "DINHEIRO", 180m).Esperar(HttpStatusCode.Created);
        await using (var db = app.CriarContexto())
        {
            var dia2 = new[] { mesaB.Id, mesaAnoB.Id };
            var ids = new[] { mesaA.Id, levar.Id, mesaB.Id, mesaAnoB.Id };
            foreach (var p in await db.Pedidos.Where(p => ids.Contains(p.Id)).ToListAsync())
                p.FechadoEmUtc = (dia2.Contains(p.Id) ? Dia2 : Dia1).ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc);
            await db.SaveChangesAsync();
        }

        var periodo = $"desde={Dia1:yyyy-MM-dd}&ate={Dia2:yyyy-MM-dd}";
        Task<RelatorioVendasGrupo> Obter(string agrupamento) => a.Gerente.Obter<RelatorioVendasGrupo>($"/api/relatorios/vendas-grupo?agrupamento={agrupamento}&{periodo}");
        var resumo = await a.Gerente.Obter<RelatorioVendas>($"/api/relatorios/vendas?{periodo}");

        var postos = await Obter("Posto");
        Assert.Equal([(a.Sessao.Terminal, 2, 1081m), (b.Sessao.Terminal, 2, 240m)], postos.Grupos.Select(g => (g.Nome, g.Totais.Vendas, g.Totais.Total)));
        var postoA = postos.Grupos[0];
        Assert.Equal([(1020m, 2), (61m, 1)], postoA.Metodos.Select(m => (m.Valor, m.Quantidade)));
        Assert.Equal([(a.Mesa1.ZonaNome, 961m), (ServicoRelatorios.SemZona, 120m)], postoA.Cruzado.Select(z => (z.Rotulo, z.Valor)));
        Assert.Equal([("Frango grelhado", 2m, 901m), ("Refrigerante", 3m, 180m)], postoA.Produtos.Select(p => (p.Produto, p.Quantidade, p.Total)));
        Assert.Equal(new VendaDia(Dia1, 1081m, 2), Assert.Single(postoA.Dias));
        Assert.Equal(540.50m, postoA.Totais.Media);

        var zonas = await Obter("Zona");
        Assert.Equal([(a.Mesa1.ZonaNome, 1141m), (ServicoRelatorios.SemZona, 120m), (b.Mesa1.ZonaNome, 60m)], zonas.Grupos.Select(g => (g.Nome, g.Totais.Total)));
        Assert.Equal([(a.Sessao.Terminal, 961m), (b.Sessao.Terminal, 180m)], zonas.Grupos[0].Cruzado.Select(p => (p.Rotulo, p.Valor)));
        Assert.Equal([Dia1, Dia2], zonas.Grupos[0].Dias.Select(d => d.Dia));

        // Os totais batem com o resumo de vendas e com a soma dos grupos.
        foreach (var r in new[] { postos, zonas })
        {
            Assert.Equal((resumo.NumeroPedidos, resumo.TotalVendas, resumo.Impostos), (r.Totais.Vendas, r.Totais.Total, r.Totais.Iva));
            Assert.Equal((r.Totais.Total, r.Totais.Iva, r.Totais.SemIva), (r.Grupos.Sum(g => g.Totais.Total), r.Grupos.Sum(g => g.Totais.Iva), r.Grupos.Sum(g => g.Totais.SemIva)));
            Assert.All(r.Grupos, g => Assert.Equal((g.Totais.Total, g.Totais.Total, g.Totais.Total), (g.Metodos.Sum(m => m.Valor), g.Cruzado.Sum(m => m.Valor), g.Dias.Sum(d => d.Total))));
        }

        foreach (var (tipo, titulo) in new[] { ("VendasPorPosto", "VENDAS POR POSTO"), ("VendasPorZona", "VENDAS POR ZONA") })
        {
            var folha = await a.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={tipo}&{periodo}");
            var texto = TextoDocumento.De(folha);
            Assert.Contains(titulo, texto);
            Assert.Contains("1 321,00", texto.Replace('\u00a0', ' '));
            Assert.Contains(a.Sessao.Terminal, texto);
            Assert.Contains(a.Mesa1.ZonaNome, texto);
            // PERIODICO_COPIA=pasta: guarda as folhas em PDF para as ver.
            if (Environment.GetEnvironmentVariable("PERIODICO_COPIA") is { Length: > 0 } pasta)
                foreach (var largura in new[] { 210, 80, 58 })
                    await File.WriteAllBytesAsync(Path.Combine(pasta, $"{tipo}-{largura}.pdf"), new Infrastructure.Impressao.GeradorPdf().Gerar(largura, folha));
        }

        // Escolher zonas: só essas, com o total de todas para comparar; a escolhida sem vendas aparece a zeros.
        var semVendas = await (await a.Gerente.Post("/api/zonas", new Application.Sala.GuardarZona(ExtensoesHttp.Unico("Vazia "), 0)).Esperar(HttpStatusCode.Created)).Ler<Application.Sala.ZonaDto>();
        var grupos = $"{b.Mesa1.ZonaId},0,{semVendas.Id},999999999,x";
        var algumas = await a.Gerente.Obter<RelatorioVendasGrupo>($"/api/relatorios/vendas-grupo?agrupamento=Zona&{periodo}&grupos={grupos}");
        Assert.Equal([(ServicoRelatorios.SemZona, 120m), (b.Mesa1.ZonaNome, 60m), (semVendas.Nome, 0m)], algumas.Grupos.Select(g => (g.Nome, g.Totais.Total)));
        Assert.Equal((true, 2, 180m, 1321m), (algumas.Filtrado, algumas.Totais.Vendas, algumas.Totais.Total, algumas.TotalGeral));
        Assert.Equal(3, algumas.Opcoes.Count(o => o.Escolhido));
        Assert.Equal(0, algumas.Opcoes[^1].Id);
        Assert.Equal((false, 1321m, 1321m), (zonas.Filtrado, zonas.Totais.Total, zonas.TotalGeral));
        var umPosto = await a.Gerente.Obter<RelatorioVendasGrupo>($"/api/relatorios/vendas-grupo?agrupamento=Posto&{periodo}&grupos={a.Sessao.TerminalId}");
        Assert.Equal((a.Sessao.Terminal, 1081m), (Assert.Single(umPosto.Grupos).Nome, umPosto.Totais.Total));
        // Só ids que não existem: todos, sem dizer que está filtrado.
        Assert.False((await a.Gerente.Obter<RelatorioVendasGrupo>($"/api/relatorios/vendas-grupo?agrupamento=Zona&{periodo}&grupos=999999999")).Filtrado);
        // Uma zona desactivada continua a poder escolher-se quando tem vendas no período.
        await using (var db = app.CriarContexto())
            await db.Zonas.Where(z => z.Id == b.Mesa1.ZonaId).ExecuteUpdateAsync(s => s.SetProperty(z => z.Activo, false));
        Assert.Contains((await Obter("Zona")).Opcoes, o => o.Id == b.Mesa1.ZonaId);

        var parcial = await a.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=VendasPorZona&{periodo}&grupos={grupos}");
        var textoParcial = TextoDocumento.De(parcial).Replace('\u00a0', ' ');
        Assert.Contains("Zonas: ", textoParcial);
        Assert.Contains("TOTAL DAS ESCOLHIDAS", textoParcial);
        Assert.Contains("13,6% das vendas do restaurante no período (1 321,00 MT).", textoParcial);
        Assert.DoesNotContain(a.Mesa1.ZonaNome, textoParcial);
        if (Environment.GetEnvironmentVariable("PERIODICO_COPIA") is { Length: > 0 } copia)
            foreach (var largura in new[] { 210, 58 })
                await File.WriteAllBytesAsync(Path.Combine(copia, $"escolhidas-{largura}.pdf"), new Infrastructure.Impressao.GeradorPdf().Gerar(largura, parcial));

        // Sem vendas: relatório vazio. E só com permissão de relatórios de vendas.
        Assert.Empty((await a.Gerente.Obter<RelatorioVendasGrupo>("/api/relatorios/vendas-grupo?agrupamento=Zona&desde=2018-01-01&ate=2018-01-31")).Grupos);
        var pos = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        await pos.GetAsync($"/api/relatorios/vendas-grupo?agrupamento=Posto&{periodo}").Esperar(HttpStatusCode.Forbidden);
        await pos.GetAsync($"/api/relatorios/documento?tipo=VendasPorZona&{periodo}").Esperar(HttpStatusCode.Forbidden);
    }
}
