using System.Net;
using System.Text.Json;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Registo dos tablets (app de venda): token por aparelho, limite por posto, bloqueio, remoção e zonas próprias.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class AparelhosTests(AplicacaoTeste app)
{
    private const string Postos = "/api/configuracoes/postos";

    private static Emparelhar Novo(string codigo, string nome, string? anterior = null) => new(codigo, nome, "Sunmi V2s", "2.0", anterior);

    private HttpClient Anonimo(string token)
    {
        var c = app.CreateClient();
        c.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, token);
        return c;
    }

    private static async Task<string> Tipo(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("type").GetString()!;

    [Fact]
    public async Task Cada_tablet_tem_token_proprio_limite_por_posto_bloqueio_e_zonas()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var posto = c.Sessao.TerminalId;
        var codigo = (await (await c.Gerente.Post($"{Postos}/{posto}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>()).Codigo;
        var anonimo = app.CreateClient();
        try
        {
            // A app antiga (só o código) é recusada: tem de ser actualizada.
            await anonimo.Post("/api/tablets/emparelhar", new Emparelhar(codigo)).Esperar(HttpStatusCode.UnprocessableEntity);

            // Máximo de 1 tablet: o segundo é recusado.
            await c.Gerente.Put($"{Postos}/{posto}/tablets/maximo", new DefinirMaximoTablets(1)).Esperar(HttpStatusCode.NoContent);
            var a = await (await anonimo.Post("/api/tablets/emparelhar", Novo(codigo, "Tablet Sala")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            Assert.Equal(posto, a.TerminalId);
            Assert.False(string.IsNullOrEmpty(a.Token));
            await anonimo.Post("/api/tablets/emparelhar", Novo(codigo, "Tablet Esplanada")).Esperar(HttpStatusCode.UnprocessableEntity);
            await using (var db = app.CriarContexto())
                Assert.DoesNotContain(a.Token!, (await db.Aparelhos.SingleAsync(x => x.Id == a.AparelhoId)).TokenHash); // só o hash

            // Emparelhar de novo o mesmo aparelho reaproveita o registo; o token antigo deixa de valer.
            var a2 = await (await anonimo.Post("/api/tablets/emparelhar", Novo(codigo, "Outro nome", a.Token)).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            Assert.Equal(a.AparelhoId, a2.AparelhoId);
            Assert.Equal("aparelho-bloqueado", await Tipo(await Anonimo(a.Token!).GetAsync("/api/tablets/aparelho").Esperar(HttpStatusCode.Forbidden)));
            var estado = await (await Anonimo(a2.Token!).GetAsync("/api/tablets/aparelho").Esperar(HttpStatusCode.OK)).Ler<EstadoAparelhoApp>();
            Assert.Equal(("Tablet Sala", posto), (estado.Nome, estado.TerminalId)); // mantém o nome dado na lista
            await anonimo.GetAsync("/api/tablets/aparelho").Esperar(HttpStatusCode.BadRequest); // sem token

            // Operador no tablet: a sessão passa a levar o token (o último utilizador aparece na lista).
            var (tablet, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
            tablet.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, a2.Token);
            Assert.Contains(await tablet.Obter<List<MesaDto>>("/api/mesas"), m => m.Id == c.Mesa1.Id);
            var lista = await c.Gerente.Obter<List<AparelhoDto>>($"{Postos}/aparelhos");
            var registo = Assert.Single(lista, x => x.Id == a2.AparelhoId);
            Assert.True(registo.Online);
            Assert.Equal((EstadoAparelho.Activo, "Sunmi V2s"), (registo.Estado, registo.Modelo));
            Assert.NotNull(registo.VistoPor); // o operador que usou o tablet
            Assert.Equal(1, Assert.Single(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == posto).TabletsActivos);

            // Zonas próprias do aparelho: só vê as mesas dessas zonas e não abre conta nas outras.
            var esplanada = await (await c.Gerente.Post("/api/zonas", new GuardarZona(Unico("Esplanada "), 0)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
            await c.Gerente.Put($"{Postos}/aparelhos/{a2.AparelhoId}", new GuardarAparelho("Tablet Esplanada", [esplanada.Id])).Esperar(HttpStatusCode.NoContent);
            Assert.Equal([esplanada.Id], (await tablet.Obter<List<ZonaDto>>("/api/zonas")).Select(z => z.Id));
            Assert.DoesNotContain(await tablet.Obter<List<MesaDto>>("/api/mesas"), m => m.Id == c.Mesa1.Id);
            var recusa = await tablet.PostComChave("/api/pedidos", CenarioVenda.Chave(), new NovoPedido(TipoPedido.Mesa, c.Mesa1.Id, null, null, 2, null, null, null, false,
                [new NovoItem(c.Prato.Id, 1, null)])).Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Contains("neste aparelho (Tablet Esplanada)", await recusa.Content.ReadAsStringAsync());
            Assert.Contains(await c.Gerente.Obter<List<MesaDto>>("/api/mesas"), m => m.Id == c.Mesa1.Id); // no posto (sem token) nada muda
            await c.Gerente.Put($"{Postos}/aparelhos/{a2.AparelhoId}", new GuardarAparelho("Tablet Esplanada", [])).Esperar(HttpStatusCode.NoContent);
            Assert.Contains(await tablet.Obter<List<MesaDto>>("/api/mesas"), m => m.Id == c.Mesa1.Id);

            // Bloqueado: tudo recusado (também a sessão aberta), com o motivo; não volta a emparelhar com o token antigo.
            await c.Gerente.Post($"{Postos}/aparelhos/{a2.AparelhoId}/bloquear", new MotivoAparelho("Perdido")).Esperar(HttpStatusCode.NoContent);
            var bloqueado = await tablet.GetAsync("/api/mesas").Esperar(HttpStatusCode.Forbidden);
            Assert.Equal("bloqueado", bloqueado.Headers.GetValues(AparelhosHttp.Cabecalho).Single());
            Assert.Contains("Perdido", await bloqueado.Content.ReadAsStringAsync());
            await anonimo.Post("/api/tablets/emparelhar", Novo(codigo, "Tablet", a2.Token)).Esperar(HttpStatusCode.UnprocessableEntity);
            await app.CreateClient().GetAsync("/api/saude").Esperar(HttpStatusCode.OK);

            // Desbloquear devolve o acesso; «bloquear todos» bloqueia os activos do posto.
            await c.Gerente.Post($"{Postos}/aparelhos/{a2.AparelhoId}/desbloquear", new { }).Esperar(HttpStatusCode.NoContent);
            await tablet.GetAsync("/api/mesas").Esperar(HttpStatusCode.OK);
            Assert.Equal(1, await (await c.Gerente.Post($"{Postos}/{posto}/tablets/bloquear-todos", new MotivoAparelho("Fim de turno")).Esperar(HttpStatusCode.OK)).Ler<int>());
            await tablet.GetAsync("/api/mesas").Esperar(HttpStatusCode.Forbidden);

            // Retirado: sai da lista e deixa de entrar; abre espaço para outro tablet.
            await c.Gerente.Post($"{Postos}/aparelhos/{a2.AparelhoId}/remover", new { }).Esperar(HttpStatusCode.NoContent);
            Assert.DoesNotContain(await c.Gerente.Obter<List<AparelhoDto>>($"{Postos}/aparelhos"), x => x.Id == a2.AparelhoId);
            Assert.Contains("retirado", await (await tablet.GetAsync("/api/mesas").Esperar(HttpStatusCode.Forbidden)).Content.ReadAsStringAsync());
            var b = await (await anonimo.Post("/api/tablets/emparelhar", Novo(codigo, "Tablet Bar")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            Assert.NotEqual(a2.AparelhoId, b.AparelhoId);

            // Só a gestão (configurações) gere os aparelhos.
            await tablet.GetAsync($"{Postos}/aparelhos").Esperar(HttpStatusCode.Forbidden);
            await using var db2 = app.CriarContexto();
            var accoes = await db2.RegistosAuditoria.Where(r => r.Entidade == "Aparelho" && r.EntidadeId == a2.AparelhoId.ToString()).Select(r => r.Accao).ToListAsync();
            Assert.Superset(new HashSet<string> { "aparelho.emparelhar", "aparelho.alterar", "aparelho.bloquear", "aparelho.desbloquear", "aparelho.remover" }, accoes.ToHashSet());
            Assert.True(await db2.RegistosAuditoria.AnyAsync(r => r.Accao == "aparelho.bloquear-todos" && r.EntidadeId == posto.ToString()));
        }
        finally
        {
            await c.Gerente.Put($"{Postos}/{posto}/tablets/maximo", new DefinirMaximoTablets(0));
            await c.Gerente.Post($"{Postos}/{posto}/tablets", new DefinirTablets(false));
        }
    }
}
