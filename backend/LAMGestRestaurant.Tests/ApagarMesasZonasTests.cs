using System.Net;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using Microsoft.EntityFrameworkCore;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Apagar mesas e zonas: as nunca usadas saem da base; as usadas ficam retiradas (só histórico) e o nome fica livre.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ApagarMesasZonasTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Mesa_nunca_usada_sai_da_base_e_a_usada_fica_retirada_com_o_nome_livre()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var zona = await (await g.Post("/api/zonas", new GuardarZona(Unico("Apagar "), 1)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        async Task<MesaDto> Mesa(string nome) => await (await g.Post("/api/mesas", new GuardarMesa(nome, zona.Id, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        async Task<MesaDto> Ler(int id) => await g.Obter<MesaDto>($"/api/mesas/{id}");
        var nomeUsada = Unico("U", 10);
        var livre = await Mesa(Unico("L", 10));
        var usada = await Mesa(nomeUsada);

        // Com pedido em aberto não se apaga; depois de paga, fica retirada.
        var pedido = await c.AbrirMesaAsync(g, usada, (c.Prato, 1));
        await g.Post($"/api/mesas/{usada.Id}/apagar", new ApagarMesa((await Ler(usada.Id)).RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);

        // Versão antiga: recusada.
        await g.Post($"/api/mesas/{livre.Id}/apagar", new ApagarMesa(usada.RowVersion)).Esperar(HttpStatusCode.Conflict);

        var r = await (await g.Post($"/api/mesas/{usada.Id}/apagar", new ApagarMesa((await Ler(usada.Id)).RowVersion)).Esperar(HttpStatusCode.OK)).Ler<ResultadoApagar>();
        Assert.False(r.Apagada);
        r = await (await g.Post($"/api/mesas/{livre.Id}/apagar", new ApagarMesa(livre.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<ResultadoApagar>();
        Assert.True(r.Apagada);

        var lista = await g.Obter<List<MesaDto>>($"/api/mesas?zonaId={zona.Id}&incluirInactivas=true");
        Assert.Empty(lista);
        await using (var db = app.CriarContexto())
        {
            Assert.False(await db.Mesas.AnyAsync(m => m.Id == livre.Id));
            var retirada = await db.Mesas.SingleAsync(m => m.Id == usada.Id);
            Assert.True(retirada.Retirada);
            Assert.False(retirada.Activo);
            Assert.True(await db.Pedidos.AnyAsync(p => p.Id == pedido.Id && p.MesaId == usada.Id)); // o histórico continua a apontar para ela
            Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "mesa.retirar" && a.EntidadeId == usada.Id.ToString()));
            Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "mesa.apagar" && a.EntidadeId == livre.Id.ToString()));
        }

        // O nome fica livre; a retirada já não se edita nem se reactiva.
        var nova = await Mesa(nomeUsada);
        await g.Post($"/api/mesas/{usada.Id}/activo", new { activo = true, rowVersion = usada.RowVersion }).Esperar(HttpStatusCode.NotFound);
        await g.Post($"/api/mesas/{usada.Id}/apagar", new ApagarMesa(usada.RowVersion)).Esperar(HttpStatusCode.NotFound);

        // Sem a permissão de gerir mesas: proibido.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Post($"/api/mesas/{nova.Id}/apagar", new ApagarMesa(nova.RowVersion)).Esperar(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Zona_so_se_apaga_sem_mesas_a_usada_fica_retirada_e_o_nome_fica_livre()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        async Task<ZonaDto> Zona(string nome) => await (await g.Post("/api/zonas", new GuardarZona(nome, 1)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var nome = Unico("Esplanada ");
        var zona = await Zona(nome);
        var mesa = await (await g.Post("/api/mesas", new GuardarMesa(Unico("Z", 10), zona.Id, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();

        // Com mesas: recusada.
        await g.DeleteAsync($"/api/zonas/{zona.Id}").Esperar(HttpStatusCode.UnprocessableEntity);

        // A mesa teve uma venda: fica retirada; a zona (já usada) também.
        var pedido = await c.AbrirMesaAsync(g, mesa, (c.Bebida, 1));
        await c.PagarAsync(g, pedido.Id, "DINHEIRO", pedido.Total).Esperar(HttpStatusCode.Created);
        mesa = await g.Obter<MesaDto>($"/api/mesas/{mesa.Id}");
        await g.Post($"/api/mesas/{mesa.Id}/apagar", new ApagarMesa(mesa.RowVersion)).Esperar(HttpStatusCode.OK);
        var r = await (await g.DeleteAsync($"/api/zonas/{zona.Id}").Esperar(HttpStatusCode.OK)).Ler<ResultadoApagar>();
        Assert.False(r.Apagada);
        Assert.DoesNotContain(await g.Obter<List<ZonaDto>>("/api/zonas?incluirInactivas=true"), z => z.Id == zona.Id);
        await g.Put($"/api/zonas/{zona.Id}", new GuardarZona("Outro nome", 1)).Esperar(HttpStatusCode.NotFound);

        // O nome fica livre; uma zona nunca usada sai da base.
        var nova = await Zona(nome);
        r = await (await g.DeleteAsync($"/api/zonas/{nova.Id}").Esperar(HttpStatusCode.OK)).Ler<ResultadoApagar>();
        Assert.True(r.Apagada);
        await using var db = app.CriarContexto();
        Assert.False(await db.Zonas.AnyAsync(z => z.Id == nova.Id));
        Assert.True((await db.Zonas.SingleAsync(z => z.Id == zona.Id)).Retirada);
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "zona.retirar" && a.EntidadeId == zona.Id.ToString()));
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "zona.apagar" && a.EntidadeId == nova.Id.ToString()));
    }

    [Fact]
    public async Task Editar_zona_muda_o_nome_e_a_ordem()
    {
        var (g, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        var zona = await (await g.Post("/api/zonas", new GuardarZona(Unico("Sala "), 3)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var novoNome = Unico("Salão ");
        var editada = await (await g.Put($"/api/zonas/{zona.Id}", new GuardarZona(novoNome, 7)).Esperar(HttpStatusCode.OK)).Ler<ZonaDto>();
        Assert.Equal((novoNome, 7), (editada.Nome, editada.Ordem));
    }
}
