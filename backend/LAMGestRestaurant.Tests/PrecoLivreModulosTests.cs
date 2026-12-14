using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Licenciamento;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Preço indicado ao lançar (produtos de preço livre, com permissão) e módulos escolhidos na licença.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PrecoLivreModulosTests(AplicacaoTeste app)
{
    private static NovoPedido Balcao(params NovoItem[] itens) =>
        new(TipoPedido.Balcao, null, null, null, 0, null, null, null, false, itens);

    [Fact]
    public async Task Preco_livre_so_com_permissao_e_em_produtos_que_o_pedem()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var livre = await (await g.Post("/api/produtos", new GuardarProduto(Unico("PL", 10), null, Unico("Peixe do dia ", 30), null, c.Prato.CategoriaId,
            TipoProduto.Restaurante, 100m, 50m, c.Prato.TaxaImpostoId, null, false, true, null, PedePreco: true)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        Assert.True(livre.PedePreco);

        // Com a permissão (o Administrador tem-na): o preço indicado substitui o da ficha e fica na auditoria.
        var pedido = await (await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Balcao(new NovoItem(livre.Id, 2, null, null, 75.5m)))
            .Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        var item = Assert.Single(pedido.Itens);
        Assert.Equal((75.5m, true, 151m), (item.PrecoUnitario, item.PrecoIndicado, pedido.Total));
        await using (var db = app.CriarContexto())
            Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "pedido.preco-indicado" && a.EntidadeId == livre.Id.ToString()));

        // Produto que não é de preço livre: recusado. Fora dos limites: inválido.
        await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Balcao(new NovoItem(c.Bebida.Id, 1, null, null, 10m)))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        await g.PostComChave("/api/pedidos", CenarioVenda.Chave(), Balcao(new NovoItem(livre.Id, 1, null, null, 0m)))
            .Esperar(HttpStatusCode.BadRequest);

        // Sem a permissão: não indica o preço, mas vende ao preço da ficha.
        var caixa = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        await caixa.PostComChave("/api/pedidos", CenarioVenda.Chave(), Balcao(new NovoItem(livre.Id, 1, null, null, 80m)))
            .Esperar(HttpStatusCode.Forbidden);
        var normal = await (await caixa.PostComChave("/api/pedidos", CenarioVenda.Chave(), Balcao(new NovoItem(livre.Id, 1, null)))
            .Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        Assert.Equal((100m, false), (normal.Itens[0].PrecoUnitario, normal.Itens[0].PrecoIndicado));

        Assert.Contains(Permissoes.PosPrecoLivre, Permissoes.BloqueadasRemoto);
    }

    [Fact]
    public void Licenca_sem_modulos_tem_os_mesmos_bytes_e_a_lista_vai_assinada()
    {
        using var chave = ChavesLicenca.Nova();
        var dados = new DadosLicenca(Guid.NewGuid(), "Sol", "400123456", new DateOnly(2026, 12, 1), new DateOnly(2027, 12, 1));
        var semLista = FormatoLicenca.Codificar(dados, chave);
        var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Base64(semLista.Split('.')[1])));
        Assert.DoesNotContain("modulos", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(semLista.Split('.')[1], FormatoLicenca.Codificar(dados with { ModulosExcluidos = [] }, chave).Split('.')[1]);

        var comLista = FormatoLicenca.Codificar(dados with { ModulosExcluidos = [ModulosLicenca.Stock, ModulosLicenca.Cartoes, ModulosLicenca.Stock] }, chave);
        Assert.Equal(["cartoes", "stock"], FormatoLicenca.Ler(comLista, chave, out _)!.ModulosExcluidos);
        Assert.Throws<ArgumentException>(() => FormatoLicenca.Codificar(dados with { ModulosExcluidos = ["inventado"] }, chave));

        // Mapa dos módulos: Stock leva compras e fichas técnicas; o essencial não pertence a nenhum módulo.
        Assert.Equal(ModulosLicenca.Stock, ModulosPermissoes.ModuloDe(Permissoes.ComprasVer));
        Assert.Equal(ModulosLicenca.Stock, ModulosPermissoes.ModuloDe(Permissoes.ReceitasGerir));
        Assert.Equal(ModulosLicenca.AcessoRemoto, ModulosPermissoes.ModuloDe(Permissoes.AcessoRemoto));
        Assert.Null(ModulosPermissoes.ModuloDe(Permissoes.PosUsar));
        Assert.Null(ModulosPermissoes.ModuloDe(Permissoes.ConfiguracoesGerir));
        Assert.Null(ModulosPermissoes.ModuloDe(Permissoes.FacturacaoEmitir)); // a Facturação vem sempre
        Assert.All(ModulosLicenca.Todos, m => Assert.Contains(Permissoes.Todas.Keys, p => ModulosPermissoes.ModuloDe(p) == m.Codigo));
    }

    private static string Base64(string s) => s.Replace('-', '+').Replace('_', '/').PadRight((s.Length + 3) / 4 * 4, '=');

    [Fact]
    public async Task Modulo_fora_da_licenca_desliga_as_permissoes_para_todos_e_volta_com_a_licenca_seguinte()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        try
        {
            await app.InstalarLicencaAsync(hoje.AddYears(1), modulosExcluidos: [ModulosLicenca.Reservas, ModulosLicenca.Cartoes]);
            var estado = await admin.Obter<EstadoLicencaDto>("/api/licenca/estado");
            Assert.Equal(["cartoes", "reservas"], estado.ModulosExcluidos);

            // A sessão já aberta perde as permissões no pedido seguinte, também o Administrador; o resto continua.
            var permissoes = (await admin.Obter<SessaoUtilizador>("/api/auth/me")).Permissoes;
            Assert.DoesNotContain(permissoes, p => p.StartsWith("reservas.") || p.StartsWith("cartoes."));
            Assert.Contains(Permissoes.PosUsar, permissoes);
            Assert.Contains(Permissoes.StockVer, permissoes);
            await admin.GetAsync($"/api/reservas?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}").Esperar(HttpStatusCode.Forbidden);

            // Nada foi apagado: os perfis continuam com as permissões.
            await using (var db = app.CriarContexto())
                Assert.True(await db.Set<Microsoft.AspNetCore.Identity.IdentityRoleClaim<int>>().AnyAsync(c => c.ClaimValue == Permissoes.ReservasGerir));
        }
        finally
        {
            await app.InstalarLicencaAsync(hoje.AddYears(1));
        }
        Assert.Contains(Permissoes.ReservasGerir, (await admin.Obter<SessaoUtilizador>("/api/auth/me")).Permissoes);
        await admin.GetAsync($"/api/reservas?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}").Esperar(HttpStatusCode.OK);
    }
}
