using System.Net;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Identidade;
using LAMGestRestaurant.Licenciamento;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LAMGestRestaurant.Tests;

/// <summary>Retirar ou trocar a licença com o código de instalação, só no próprio servidor. No fim repõe a licença dos testes.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class LicencaRetiradaTests(AplicacaoTeste app) : IAsyncLifetime
{
    private const string Dominio = "lamgest.test";
    private const string Motivo = "Data errada";
    private static string Certo => AplicacaoTeste.CodigoInstalacaoTeste;
    private static DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));
    private int ultimaAntes;

    public async Task InitializeAsync()
    {
        await using (var db = app.CriarContexto())
            ultimaAntes = await db.Licencas.MaxAsync(l => l.Id);
        await app.InstalarLicencaAsync(Hoje.AddDays(300), modulosExcluidos: [ModulosLicenca.Todos[0].Codigo]);
    }

    public async Task DisposeAsync()
    {
        app.Dns.Registos.Clear();
        await using (var db = app.CriarContexto())
        {
            await db.Licencas.Where(l => l.Id > ultimaAntes).ExecuteDeleteAsync();
            await db.Configuracoes.Where(x => x.Chave == ChavesConfiguracao.LicencaEstadoRemoto || x.Chave == ChavesConfiguracao.LicencaVerificadaEm).ExecuteDeleteAsync();
            await db.RegistosAuditoria.Where(r => r.Accao == ServicoRecuperacao.AccaoErrado || r.Accao == ServicoLicenca.AccaoCodigoErrado)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.DataUtc, r => r.DataUtc.AddMinutes(-16)));
        }
        await app.InstalarLicencaAsync(Hoje.AddYears(1));
    }

    private async Task<HttpClient> AdminAsync(string ip = "127.0.0.1")
    {
        var (c, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        c.DefaultRequestHeaders.Add(EnderecoTeste.Cabecalho, ip);
        return c;
    }

    private static Task<HttpResponseMessage> Trocar(HttpClient c, string? texto, Guid? id = null, string? codigo = null) =>
        c.Post("/api/licenca/trocar", new TrocarLicenca(codigo ?? Certo, Motivo, texto, id));

    private static Task<EstadoLicencaDto> Estado(HttpClient c) => c.Obter<EstadoLicencaDto>("/api/licenca/estado");

    [Fact]
    public async Task Troca_por_uma_mais_curta_guarda_a_retirada_e_nao_mexe_nos_dados()
    {
        var admin = await AdminAsync();
        var antiga = (await admin.Obter<List<LicencaDto>>("/api/licenca/historico"))[0];
        var curta = AplicacaoTeste.LicencaTeste(Hoje.AddDays(60));
        int utilizadores, produtos, configuracoes;
        await using (var db = app.CriarContexto())
            (utilizadores, produtos, configuracoes) = (await db.Users.CountAsync(), await db.Produtos.CountAsync(), await db.Configuracoes.CountAsync());

        // Sem o código continua recusada; ler só mostra o que ela diz.
        await admin.Post("/api/licenca/activar", new ActivarLicenca(curta)).Esperar(HttpStatusCode.UnprocessableEntity);
        var lida = await (await admin.Post("/api/licenca/ler", new LicencaParaTroca(curta, null)).Esperar(HttpStatusCode.OK)).Ler<LicencaLidaDto>();
        Assert.Equal(Hoje.AddDays(60), lida.ValidaAte);

        // Código errado, licença inválida, expirada ou a mesma: a actual fica como está.
        await Trocar(admin, curta, codigo: "errado").Esperar(HttpStatusCode.Forbidden);
        await Trocar(admin, "LAMGEST1.abc.def").Esperar(HttpStatusCode.UnprocessableEntity);
        await Trocar(admin, AplicacaoTeste.LicencaTeste(Hoje.AddDays(-1), emitidaEm: Hoje.AddDays(-30))).Esperar(HttpStatusCode.UnprocessableEntity);
        await Trocar(admin, null, antiga.LicencaId).Esperar(HttpStatusCode.UnprocessableEntity);
        await admin.Post("/api/licenca/trocar", new TrocarLicenca(Certo, "", curta, null)).Esperar(HttpStatusCode.BadRequest);
        Assert.Equal(Hoje.AddDays(300), (await Estado(admin)).ValidaAte);

        await Trocar(admin, curta).Esperar(HttpStatusCode.OK);
        var estado = await Estado(admin);
        Assert.Equal((EstadoLicenca.Valida, false, (DateOnly?)Hoje.AddDays(60)), (estado.Estado, estado.Bloqueada, estado.ValidaAte));
        var historico = await admin.Obter<List<LicencaDto>>("/api/licenca/historico");
        Assert.Null(historico[0].RetiradaEmUtc);
        var retirada = historico.Single(l => l.LicencaId == antiga.LicencaId);
        Assert.True(retirada.RetiradaEmUtc is not null && retirada.RetiradaPor is not null && retirada.MotivoRetirada == Motivo);

        // Engano: volta a pôr-se a retirada, sem a duplicar. Sem o código não.
        var recusa = await admin.Post("/api/licenca/activar", new ActivarLicenca(await TextoAsync(antiga.LicencaId))).Esperar(HttpStatusCode.Conflict);
        Assert.Contains("retirada", await recusa.Content.ReadAsStringAsync());
        await Trocar(admin, null, antiga.LicencaId).Esperar(HttpStatusCode.OK);
        Assert.Equal(Hoje.AddDays(300), (await Estado(admin)).ValidaAte);
        Assert.Equal(historico.Count, (await admin.Obter<List<LicencaDto>>("/api/licenca/historico")).Count);

        await using var bd = app.CriarContexto();
        Assert.Equal((utilizadores, produtos, configuracoes), (await bd.Users.CountAsync(), await bd.Produtos.CountAsync(), await bd.Configuracoes.CountAsync()));
        var registo = await bd.RegistosAuditoria.Where(r => r.Accao == "licenca.trocar").OrderByDescending(r => r.Id).FirstAsync();
        Assert.Contains(Motivo, registo.Detalhes);
        Assert.False(await bd.RegistosAuditoria.AnyAsync(r => r.Detalhes!.Contains(Certo)));
    }

    [Fact]
    public async Task So_retirar_bloqueia_as_gravacoes_ate_activar_outra_mesmo_mais_curta()
    {
        var admin = await AdminAsync();
        await admin.Post("/api/licenca/retirar", new RetirarLicenca(Certo, Motivo)).Esperar(HttpStatusCode.OK);
        var estado = await Estado(admin);
        Assert.Equal((EstadoLicenca.Inexistente, true), (estado.Estado, estado.Bloqueada)); // a licença anterior não volta sozinha
        Assert.Contains("retirada", estado.Mensagem);
        Assert.Equal([ModulosLicenca.Todos[0].Codigo], estado.ModulosExcluidos!);
        await admin.Post("/api/categorias", new { nome = "X" }).Esperar(HttpStatusCode.Forbidden);
        await admin.Obter<List<object>>("/api/categorias");
        await admin.Post("/api/licenca/retirar", new RetirarLicenca(Certo, Motivo)).Esperar(HttpStatusCode.UnprocessableEntity);

        await admin.Post("/api/licenca/activar", new ActivarLicenca(AplicacaoTeste.LicencaTeste(Hoje.AddDays(20)))).Esperar(HttpStatusCode.OK);
        Assert.Equal(Hoje.AddDays(20), (await Estado(admin)).ValidaAte);
    }

    [Fact]
    public async Task So_no_servidor_por_quem_gere_as_configuracoes_e_com_bloqueio_comum_dos_codigos_errados()
    {
        var curta = AplicacaoTeste.LicencaTeste(Hoje.AddDays(60));
        var posto = await AdminAsync("192.168.1.50");
        await Trocar(posto, curta).Esperar(HttpStatusCode.Forbidden);
        await posto.Post("/api/licenca/retirar", new RetirarLicenca(Certo, Motivo)).Esperar(HttpStatusCode.Forbidden);
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        garcom.DefaultRequestHeaders.Add(EnderecoTeste.Cabecalho, "127.0.0.1");
        await Trocar(garcom, curta).Esperar(HttpStatusCode.Forbidden);

        // Os erros contam em conjunto com os da recuperação do administrador.
        var admin = await AdminAsync();
        await Trocar(admin, "LAMGEST1.abc.def").Esperar(HttpStatusCode.UnprocessableEntity); // código certo: recomeça a contagem
        for (var i = 0; i < 3; i++)
            await Trocar(admin, curta, codigo: "errado").Esperar(HttpStatusCode.Forbidden);
        for (var i = 0; i < 2; i++)
            await admin.Post("/api/auth/recuperar/codigo", new CodigoRecuperacao("errado")).Esperar(HttpStatusCode.Forbidden);
        Assert.Contains("daqui a 15 min", await (await Trocar(admin, curta).Esperar(HttpStatusCode.Forbidden)).Content.ReadAsStringAsync());
        Assert.Equal(Hoje.AddDays(300), (await Estado(admin)).ValidaAte);
    }

    private async Task AdiantarAsync(TimeSpan quanto)
    {
        await using var db = app.CriarContexto();
        var actual = await db.Licencas.OrderByDescending(l => l.ActivadaEmUtc).ThenByDescending(l => l.Id).FirstAsync();
        actual.UltimaVerificacaoUtc = DateTime.UtcNow + quanto;
        await db.SaveChangesAsync();
        app.Services.GetRequiredService<CacheEstadoLicenca>().Invalidar();
    }

    private static Task<HttpResponseMessage> Desbloquear(HttpClient c, string? codigo = null, string motivo = "Relógio em 2040") =>
        c.Post("/api/licenca/desbloquear-relogio/instalacao", new DesbloquearRelogioInstalacao(codigo ?? Certo, motivo));

    [Fact]
    public async Task Relogio_acertado_desbloqueia_se_no_servidor_com_o_codigo_de_instalacao()
    {
        var admin = await AdminAsync();
        Assert.Contains("não está bloqueado", await (await Desbloquear(admin).Esperar(HttpStatusCode.UnprocessableEntity)).Content.ReadAsStringAsync());

        await AdiantarAsync(TimeSpan.FromDays(5000));
        Assert.Equal(EstadoLicenca.Invalida, (await Estado(admin)).Estado);
        await Desbloquear(await AdminAsync("192.168.1.50")).Esperar(HttpStatusCode.Forbidden);
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        gerente.DefaultRequestHeaders.Add(EnderecoTeste.Cabecalho, "127.0.0.1");
        await Desbloquear(gerente).Esperar(HttpStatusCode.Forbidden);
        await Desbloquear(admin, "errado").Esperar(HttpStatusCode.Forbidden);
        await Desbloquear(admin, motivo: "").Esperar(HttpStatusCode.BadRequest);
        Assert.True((await Estado(admin)).Bloqueada);

        var normal = await (await Desbloquear(admin).Esperar(HttpStatusCode.OK)).Ler<EstadoLicencaDto>();
        Assert.Equal((EstadoLicenca.Valida, false, (string?)null, (DateOnly?)Hoje.AddDays(300)), (normal.Estado, normal.Bloqueada, normal.PedidoDesbloqueio, normal.ValidaAte));
        await using var bd = app.CriarContexto();
        var registo = await bd.RegistosAuditoria.Where(r => r.Accao == "licenca.desbloquear-relogio").OrderByDescending(r => r.Id).FirstAsync();
        Assert.Contains("2040", registo.Detalhes);
        Assert.DoesNotContain(Certo, registo.Detalhes);
    }

    [Fact]
    public async Task Desbloquear_o_relogio_nao_aceita_data_anterior_a_licenca_nem_prolonga_uma_expirada()
    {
        var admin = await AdminAsync();
        await app.InstalarLicencaAsync(Hoje.AddDays(300), emitidaEm: Hoje.AddDays(10)); // o relógio ainda está atrasado
        await AdiantarAsync(TimeSpan.FromDays(20));
        Assert.Contains("anterior à emissão", await (await Desbloquear(admin).Esperar(HttpStatusCode.UnprocessableEntity)).Content.ReadAsStringAsync());
        Assert.True((await Estado(admin)).Bloqueada);

        await app.InstalarLicencaAsync(Hoje.AddDays(-30));
        await AdiantarAsync(TimeSpan.FromDays(20));
        var expirada = await (await Desbloquear(admin).Esperar(HttpStatusCode.OK)).Ler<EstadoLicencaDto>();
        Assert.Equal((EstadoLicenca.Expirada, true), (expirada.Estado, expirada.Bloqueada));
    }

    [Fact]
    public async Task Codigos_errados_com_o_relogio_adiantado_nao_bloqueiam_ate_essa_data()
    {
        var admin = await AdminAsync();
        for (var i = 0; i < 5; i++)
            await Trocar(admin, null, codigo: "errado").Esperar(HttpStatusCode.Forbidden);
        await Trocar(admin, "LAMGEST1.abc.def").Esperar(HttpStatusCode.Forbidden); // bloqueado agora
        await using (var db = app.CriarContexto())
            await db.RegistosAuditoria.Where(r => r.Accao == ServicoLicenca.AccaoCodigoErrado)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.DataUtc, r => r.DataUtc.AddYears(14)));
        try
        {
            await AdiantarAsync(TimeSpan.FromDays(5000));
            await Desbloquear(admin).Esperar(HttpStatusCode.OK);
        }
        finally
        {
            await using var db = app.CriarContexto();
            await db.RegistosAuditoria.Where(r => r.Accao == ServicoLicenca.AccaoCodigoErrado && r.DataUtc > DateTime.UtcNow.AddYears(1))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.DataUtc, r => r.DataUtc.AddYears(-14)));
        }
    }

    [Fact]
    public async Task Trocar_ou_retirar_nao_desfaz_a_suspensao()
    {
        var admin = await AdminAsync();
        string Licenca(int dias, string nuit = AplicacaoTeste.NuitTeste) => AplicacaoTeste.LicencaTeste(Hoje.AddDays(dias), nuit: nuit, verificacao: Dominio);
        await Trocar(admin, Licenca(200)).Esperar(HttpStatusCode.OK);
        app.Dns.Registos[FormatoLicenca.NomeRegistoEstado(AplicacaoTeste.NuitTeste, Dominio)] =
            [FormatoLicenca.CodificarEstado(new DadosEstadoCliente(AplicacaoTeste.NuitTeste, true, 5000, DateTime.UtcNow), AplicacaoTeste.ChaveLicencasTeste)];
        await admin.Post("/api/licenca/verificar", new { }).Esperar(HttpStatusCode.OK);
        Assert.Equal(EstadoLicenca.Suspensa, (await Estado(admin)).Estado);

        await Trocar(admin, Licenca(250)).Esperar(HttpStatusCode.OK);
        Assert.Equal(EstadoLicenca.Suspensa, (await Estado(admin)).Estado);
        await Trocar(admin, Licenca(250, "400000009")).Esperar(HttpStatusCode.UnprocessableEntity);

        await admin.Post("/api/licenca/retirar", new RetirarLicenca(Certo, Motivo)).Esperar(HttpStatusCode.OK);
        await admin.Post("/api/licenca/activar", new ActivarLicenca(Licenca(250, "400000009"))).Esperar(HttpStatusCode.UnprocessableEntity);
        await admin.Post("/api/licenca/activar", new ActivarLicenca(Licenca(260))).Esperar(HttpStatusCode.OK);
        Assert.Equal(EstadoLicenca.Suspensa, (await Estado(admin)).Estado);
    }

    private async Task<string> TextoAsync(Guid id)
    {
        await using var db = app.CriarContexto();
        return await db.Licencas.Where(l => l.LicencaId == id).Select(l => l.Texto).SingleAsync();
    }
}
