using System.Net;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Planta da sala de cada zona: posição, tamanho e forma das mesas na quadrícula.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PlantaSalaTests(AplicacaoTeste app)
{
    [Fact]
    public async Task Planta_grava_posicoes_e_recusa_sobreposicao_fora_da_quadricula_outra_zona_e_versao_antiga()
    {
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        async Task<ZonaDto> Zona() => await (await gerente.Post("/api/zonas", new GuardarZona(Unico("Planta "), 1)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        async Task<MesaDto> Mesa(int zona) => await (await gerente.Post("/api/mesas", new GuardarMesa(Unico("P", 8), zona, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        var zona = await Zona();
        Assert.Equal((24, 16, 0), (zona.PlantaColunas, zona.PlantaLinhas, zona.PlantaVersao));
        var (a, b, c) = (await Mesa(zona.Id), await Mesa(zona.Id), await Mesa(zona.Id));
        Assert.Null(a.PlantaX); // por desenhar
        Assert.Equal((2, 2, false), (a.PlantaLargura, a.PlantaAltura, a.PlantaRedonda));

        // Sobrepostas, fora da quadrícula, coordenada só uma, mesa de outra zona: recusadas.
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 20, 12, [new(a.Id, 0, 0, 2, 2, false), new(b.Id, 1, 1, 2, 2, false)]))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 20, 12, [new(a.Id, 19, 0, 2, 2, false)]))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 20, 12, [new(a.Id, 3, null, 2, 2, false)]))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        var outra = await Mesa((await Zona()).Id);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 20, 12, [new(outra.Id, 0, 0, 2, 2, false)]))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 5, 12, [])).Esperar(HttpStatusCode.BadRequest);

        // Grava: a e b desenhadas (b redonda e maior), c fica por desenhar.
        var gravada = await (await gerente.Put($"/api/zonas/{zona.Id}/planta",
            new GuardarPlanta(0, 20, 12, [new(a.Id, 0, 0, 2, 2, false), new(b.Id, 2, 0, 3, 2, true), new(c.Id, null, null, 2, 2, false)]))
            .Esperar(HttpStatusCode.OK)).Ler<ZonaDto>();
        Assert.Equal((20, 12, 1), (gravada.PlantaColunas, gravada.PlantaLinhas, gravada.PlantaVersao));
        var mesas = await gerente.Obter<List<MesaDto>>($"/api/mesas?zonaId={zona.Id}");
        var mb = mesas.Single(m => m.Id == b.Id);
        Assert.Equal((2, 0, 3, 2, true, 20, 12), (mb.PlantaX!.Value, mb.PlantaY!.Value, mb.PlantaLargura, mb.PlantaAltura, mb.PlantaRedonda, mb.ZonaColunas, mb.ZonaLinhas));
        Assert.Null(mesas.Single(m => m.Id == c.Id).PlantaX);

        // Outro posto com a versão antiga: 409. Mover só uma mesa mantém as outras (e a sobreposição com elas conta).
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(0, 20, 12, [])).Esperar(HttpStatusCode.Conflict);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(1, 20, 12, [new(c.Id, 3, 1, 2, 2, false)]))
            .Esperar(HttpStatusCode.UnprocessableEntity); // em cima da b
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(1, 20, 12, [new(c.Id, 10, 5, 2, 2, false)])).Esperar(HttpStatusCode.OK);
        Assert.Equal(0, (await gerente.Obter<List<MesaDto>>($"/api/mesas?zonaId={zona.Id}")).Single(m => m.Id == a.Id).PlantaX);

        // Mudar a mesa de zona tira-a da planta (fica por desenhar na zona nova).
        var versaoC = (await gerente.Obter<MesaDto>($"/api/mesas/{c.Id}")).RowVersion;
        var mudada = await (await gerente.Put($"/api/mesas/{c.Id}", new GuardarMesa(c.Nome, outra.ZonaId, 4, versaoC)).Esperar(HttpStatusCode.OK)).Ler<MesaDto>();
        Assert.Null(mudada.PlantaX);

        // Só quem gere mesas desenha a planta.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(2, 20, 12, [])).Esperar(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Elementos_e_fundo_gravam_substituem_e_nao_tapam_mesas()
    {
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        var zona = await (await gerente.Post("/api/zonas", new GuardarZona(Unico("Elementos "), 1)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var mesa = await (await gerente.Post("/api/mesas", new GuardarMesa(Unico("E", 8), zona.Id, 4, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        GuardarPlanta Planta(int versao, string? fundo, params GuardarElementoPlanta[] elementos) =>
            new(versao, 20, 12, [new(mesa.Id, 4, 4, 2, 2, false)], elementos, fundo);

        // Por cima da mesa, fora da planta, texto vazio no tipo Texto, fundo de fora do sistema: recusados.
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(0, null, new GuardarElementoPlanta(TipoElementoPlanta.Balcao, 3, 4, 3, 1, null))).Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(0, null, new GuardarElementoPlanta(TipoElementoPlanta.Parede, 0, 11, 21, 1, null))).Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(0, null, new GuardarElementoPlanta(TipoElementoPlanta.Texto, 0, 0, 3, 1, "  "))).Esperar(HttpStatusCode.UnprocessableEntity);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(0, "https://exemplo.invalid/sala.jpg")).Esperar(HttpStatusCode.UnprocessableEntity);

        // Parede a toda a largura, porta por cima da parede (pode), balcão encostado à mesa, texto.
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(0, "/api/imagens/00000000-0000-0000-0000-000000000001",
            new GuardarElementoPlanta(TipoElementoPlanta.Parede, 0, 0, 20, 1, null), new GuardarElementoPlanta(TipoElementoPlanta.Porta, 9, 0, 2, 1, null),
            new GuardarElementoPlanta(TipoElementoPlanta.Balcao, 6, 4, 4, 2, "Bar"), new GuardarElementoPlanta(TipoElementoPlanta.Texto, 0, 11, 6, 1, " Esplanada "))).Esperar(HttpStatusCode.OK);
        var planta = (await gerente.Obter<List<PlantaZonaDto>>("/api/zonas/plantas")).Single(p => p.ZonaId == zona.Id);
        Assert.Equal((20, 12, 1, "/api/imagens/00000000-0000-0000-0000-000000000001"), (planta.Colunas, planta.Linhas, planta.Versao, planta.FundoUrl));
        Assert.Equal([TipoElementoPlanta.Parede, TipoElementoPlanta.Porta, TipoElementoPlanta.Balcao, TipoElementoPlanta.Texto], planta.Elementos.Select(e => e.Tipo));
        Assert.Equal("Esplanada", planta.Elementos[3].Texto);

        // Sem elementos na gravação: ficam os que estão; com lista: substitui; sem fundo: retira.
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(1, 20, 12, [], null, planta.FundoUrl)).Esperar(HttpStatusCode.OK);
        Assert.Equal(4, (await gerente.Obter<List<PlantaZonaDto>>("/api/zonas/plantas")).Single(p => p.ZonaId == zona.Id).Elementos.Count);
        await gerente.Put($"/api/zonas/{zona.Id}/planta", Planta(2, null, new GuardarElementoPlanta(TipoElementoPlanta.Cozinha, 15, 8, 5, 4, null))).Esperar(HttpStatusCode.OK);
        planta = (await gerente.Obter<List<PlantaZonaDto>>("/api/zonas/plantas")).Single(p => p.ZonaId == zona.Id);
        Assert.Null(planta.FundoUrl);
        Assert.Equal(TipoElementoPlanta.Cozinha, Assert.Single(planta.Elementos).Tipo);
        await using (var db = app.CriarContexto())
            Assert.Equal(1, await db.ElementosPlanta.CountAsync(e => e.ZonaId == zona.Id));

        // Apagar a planta: sem mesas desenhadas, elementos nem fundo; a mesa fica (por desenhar) e a auditoria diz «planta apagada».
        await gerente.Put($"/api/zonas/{zona.Id}/planta", new GuardarPlanta(3, 24, 16, [new(mesa.Id, null, null, 2, 2, false)], [], null)).Esperar(HttpStatusCode.OK);
        Assert.Null((await gerente.Obter<MesaDto>($"/api/mesas/{mesa.Id}")).PlantaX);
        await using (var db = app.CriarContexto())
        {
            Assert.Equal(0, await db.ElementosPlanta.CountAsync(e => e.ZonaId == zona.Id));
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "zona.planta-apagada" && r.EntidadeId == zona.Id.ToString()));
        }

        // O empregado de mesa vê a planta (POS) mas não carrega fotos para ela.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        Assert.Contains(await garcom.Obter<List<PlantaZonaDto>>("/api/zonas/plantas"), p => p.ZonaId == zona.Id);
        using var ficheiro = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "ficheiro", "sala.png" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.PostAsync("/api/imagens/carregar?uso=planta", ficheiro)).StatusCode);
    }

    [Fact]
    public async Task Juntar_contas_passa_os_produtos_e_o_desconto_e_liberta_a_mesa()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2));
        var b = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));

        // Versão antiga da conta de destino: 409. Com a mesma conta: recusado.
        await c.Gerente.Post($"/api/pedidos/{a.Id}/juntar", new JuntarPedidos(a.Id, a.RowVersion, a.RowVersion, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        var bActual = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{b.Id}");
        var junta = await (await c.Gerente.Post($"/api/pedidos/{a.Id}/juntar", new JuntarPedidos(b.Id, a.RowVersion, bActual.RowVersion, "Grupo juntou-se"))
            .Esperar(HttpStatusCode.OK)).Ler<PedidoDto>();
        Assert.Equal(b.Id, junta.Id);
        Assert.Equal(a.Total + b.Total, junta.Total);
        Assert.Equal(2, junta.Itens.Count);

        var origem = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{a.Id}");
        Assert.Equal(EstadoPedido.Junto, origem.Estado);
        Assert.Empty(origem.Itens);
        Assert.Equal(0m, origem.Total);
        var mesas = await c.Gerente.Obter<List<MesaDto>>("/api/mesas");
        Assert.Equal(EstadoMesa.Livre, mesas.Single(m => m.Id == c.Mesa1.Id).Estado);
        Assert.Equal(EstadoMesa.Ocupada, mesas.Single(m => m.Id == c.Mesa2.Id).Estado);
        await using (var db = app.CriarContexto())
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "pedido.juntar" && r.EntidadeId == b.Id.ToString()));

        // A conta junta já não se junta outra vez; uma conta com pagamentos não se junta.
        await c.Gerente.Post($"/api/pedidos/{a.Id}/juntar", new JuntarPedidos(b.Id, origem.RowVersion, junta.RowVersion, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        var d = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 1));
        await c.PagarAsync(c.Gerente, d.Id, "DINHEIRO", 10m).Esperar(HttpStatusCode.Created);
        d = await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{d.Id}");
        var recusa = await c.Gerente.Post($"/api/pedidos/{d.Id}/juntar", new JuntarPedidos(b.Id, d.RowVersion, junta.RowVersion, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("pagamentos", await recusa.Content.ReadAsStringAsync());
    }
}
