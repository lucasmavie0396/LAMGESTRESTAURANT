using System.Net;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

[Collection(ColeccaoBaseDados.Nome)]
public class MesasSerieTests(AplicacaoTeste app)
{
    private static string Sugestao(int zonaId, string? prefixo = null) =>
        prefixo is null ? $"/api/mesas/serie/sugestao?zonaId={zonaId}"
            : $"/api/mesas/serie/sugestao?zonaId={zonaId}&indicado=true&prefixo={Uri.EscapeDataString(prefixo)}";

    [Fact]
    public async Task Cria_mesas_em_serie_e_guarda_o_ultimo_numero_da_zona()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        var salao = await (await g.Post("/api/zonas", new GuardarZona(Unico("Salão "), 1)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var varanda = await (await g.Post("/api/zonas", new GuardarZona(Unico("Varanda "), 2)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var p = Unico("S", 10) + "-";

        // Zona nova: sem prefixo guardado nem mesas; com o prefixo escrito, começa no 1.
        Assert.Equal(string.Empty, (await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id))).Prefixo);
        var inicial = await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id, p));
        Assert.Equal((p, 1, (string?)null, (string?)null), (inicial.Prefixo, inicial.ProximoNumero, inicial.UltimaMesa, inicial.ZonaDoPrefixo));

        var criadas = await (await g.Post("/api/mesas/serie", new CriarMesasSerie(salao.Id, p, 1, 5, 4)).Esperar(HttpStatusCode.Created)).Ler<List<MesaDto>>();
        Assert.Equal([p + 1, p + 2, p + 3, p + 4, p + 5], criadas.Select(m => m.Nome));
        Assert.All(criadas, m => Assert.Equal((salao.Id, 4), (m.ZonaId, m.Capacidade)));

        // A zona lembra-se do prefixo e do último número.
        var depois = await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id));
        Assert.Equal((p, 6, p + 5), (depois.Prefixo, depois.ProximoNumero, depois.UltimaMesa));

        // Uma mesa criada à mão com número maior também conta.
        await g.Post("/api/mesas", new GuardarMesa(p + 9, salao.Id, 2, null)).Esperar(HttpStatusCode.Created);
        Assert.Equal(10, (await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id))).ProximoNumero);

        // Nomes repetidos: nada é criado (tudo ou nada).
        await g.Post("/api/mesas/serie", new CriarMesasSerie(salao.Id, p, 4, 3, 4)).Esperar(HttpStatusCode.Conflict);
        var doSalao = await g.Obter<List<MesaDto>>($"/api/mesas?zonaId={salao.Id}&incluirInactivas=true");
        Assert.DoesNotContain(doSalao, m => m.Nome == p + 6);

        // Outra zona: o prefixo do Salão é assinalado; com o seu próprio prefixo, conta à parte.
        var alheia = await g.Obter<SugestaoSerieMesas>(Sugestao(varanda.Id, p));
        Assert.Equal((salao.Nome, 10), (alheia.ZonaDoPrefixo, alheia.ProximoNumero));
        var q = Unico("Mesa ", 12) + " ";
        var daVaranda = await (await g.Post("/api/mesas/serie", new CriarMesasSerie(varanda.Id, q, 1, 2, 6)).Esperar(HttpStatusCode.Created)).Ler<List<MesaDto>>();
        Assert.Equal([q + 1, q + 2], daVaranda.Select(m => m.Nome));
        var varandaDepois = await g.Obter<SugestaoSerieMesas>(Sugestao(varanda.Id));
        Assert.Equal((q, 3, (string?)null), (varandaDepois.Prefixo, varandaDepois.ProximoNumero, varandaDepois.ZonaDoPrefixo));
        Assert.Equal((p, 10), ((await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id))).Prefixo, (await g.Obter<SugestaoSerieMesas>(Sugestao(salao.Id))).ProximoNumero));

        // Regras e permissões.
        await g.Post("/api/mesas/serie", new CriarMesasSerie(salao.Id, p, 20, 101, 4)).Esperar(HttpStatusCode.BadRequest);
        await g.Post("/api/mesas/serie", new CriarMesasSerie(int.MaxValue, p, 20, 2, 4)).Esperar(HttpStatusCode.UnprocessableEntity);
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Post("/api/mesas/serie", new CriarMesasSerie(salao.Id, p, 20, 2, 4)).Esperar(HttpStatusCode.Forbidden);

        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "zona.mesas-serie" && r.EntidadeId == salao.Id.ToString()));
        var ids = criadas.Select(m => m.Id.ToString()).ToList();
        Assert.Equal(5, await db.RegistosAuditoria.CountAsync(r => r.Accao == "mesa.criar" && ids.Contains(r.EntidadeId!)));
    }
}
