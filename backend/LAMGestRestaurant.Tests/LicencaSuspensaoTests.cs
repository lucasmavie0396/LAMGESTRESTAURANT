using System.Net;
using System.Text.Json;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Licencas;
using LAMGestRestaurant.Licenciamento;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Estado do cliente publicado pela LAM Company (suspensão pela internet): formato, nome do registo e leitura do DNS.</summary>
public class FormatoEstadoClienteTests
{
    [Fact]
    public void Estado_assinado_le_se_e_de_outra_chave_ou_alterado_e_recusado()
    {
        using var chave = ChavesLicenca.Nova();
        using var outra = ChavesLicenca.Nova();
        var dados = new DadosEstadoCliente("400123456", true, 1765432100000, new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc));
        var texto = FormatoLicenca.CodificarEstado(dados, chave);
        Assert.StartsWith("LAMGESTS1.", texto);
        Assert.True(texto.Length < 255, "Cabe numa só parte de um registo TXT.");
        Assert.Equal(dados, FormatoLicenca.LerEstado(texto, chave, out _));
        Assert.Null(FormatoLicenca.LerEstado(texto, outra, out var erro));
        Assert.Contains("assinado", erro);
        Assert.Null(FormatoLicenca.LerEstado(FormatoLicenca.Codificar(new DadosLicenca(Guid.NewGuid(), "Sol", "400123456",
            new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1)), chave), chave, out _)); // uma licença não é um estado
    }

    [Fact]
    public void Nome_do_registo_nao_mostra_o_NUIT_e_a_licenca_sem_dominio_fica_igual()
    {
        var nome = FormatoLicenca.NomeRegistoEstado("400123456", "LAMGest.co.mz.");
        Assert.Matches("^[0-9a-f]{32}\\._lamgest\\.lamgest\\.co\\.mz$", nome);
        Assert.DoesNotContain("400123456", nome);
        Assert.NotEqual(nome, FormatoLicenca.NomeRegistoEstado("400123457", "lamgest.co.mz"));

        // Sem domínio, o JSON assinado não ganha o campo novo (as licenças antigas e as novas sem Cloudflare são iguais).
        using var chave = ChavesLicenca.Nova();
        var sem = new DadosLicenca(Guid.NewGuid(), "Sol", "400123456", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1));
        Assert.DoesNotContain("verificacao", Json(FormatoLicenca.Codificar(sem, chave)));
        var com = sem with { Verificacao = "lamgest.co.mz" };
        Assert.Equal(com, FormatoLicenca.Ler(FormatoLicenca.Codificar(com, chave), chave, out _));
    }

    [Fact]
    public void Resposta_do_DNS_sobre_HTTPS_junta_as_partes_e_distingue_nome_inexistente_de_erro()
    {
        static IReadOnlyList<string>? Ler(string json) { using var d = JsonDocument.Parse(json); return ConsultaDnsHttps.Ler(d.RootElement); }
        Assert.Equal(["LAMGESTS1.abcdef"], Ler("""{"Status":0,"Answer":[{"name":"x","type":16,"TTL":300,"data":"\"LAMGESTS1.abc\" \"def\""}]}"""));
        Assert.Equal(["sem-aspas"], Ler("""{"Status":0,"Answer":[{"name":"x","type":5,"data":"outro"},{"name":"x","type":16,"data":"sem-aspas"}]}"""));
        Assert.Empty(Ler("""{"Status":3}""")!);   // o nome não existe
        Assert.Empty(Ler("""{"Status":0}""")!);   // existe, sem TXT
        Assert.Null(Ler("""{"Status":2}"""));     // erro do servidor: como sem internet
    }

    private static string Json(string texto)
    {
        var b = texto.Split('.')[1].Replace('-', '+').Replace('_', '/');
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b.PadRight(b.Length + (4 - b.Length % 4) % 4, '=')));
    }
}

/// <summary>Suspensão e reactivação pela internet no sistema do cliente. No fim repõe a licença e apaga o estado recebido.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class LicencaSuspensaoTests(AplicacaoTeste app)
{
    private const string Dominio = "lamgest.test";
    private static DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));
    private static string Registo => FormatoLicenca.NomeRegistoEstado(AplicacaoTeste.NuitTeste, Dominio);

    private void Publicar(bool suspenso, long sequencia, System.Security.Cryptography.ECDsa? chave = null, string nuit = AplicacaoTeste.NuitTeste) =>
        app.Dns.Registos[Registo] = [FormatoLicenca.CodificarEstado(new DadosEstadoCliente(nuit, suspenso, sequencia, DateTime.UtcNow), chave ?? AplicacaoTeste.ChaveLicencasTeste)];

    [Fact]
    public async Task Suspensa_bloqueia_as_gravacoes_ate_a_reactivacao_e_nao_se_desfaz_sem_internet_nem_com_respostas_antigas()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        async Task<VerificacaoRemotaDto> Verificar() => await (await admin.Post("/api/licenca/verificar", new { }).Esperar(HttpStatusCode.OK)).Ler<VerificacaoRemotaDto>();
        Task<HttpResponseMessage> Vender() => c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), new Application.Vendas.NovoPedido(
            Domain.Comum.TipoPedido.TakeAway, null, null, null, 0, null, null, null, false, [new Application.Vendas.NovoItem(c.Bebida.Id, 1, null)]));
        try
        {
            // Licença antiga (sem domínio): não consulta a internet.
            var antiga = await Verificar();
            Assert.False(antiga.Consultado);
            Assert.Contains("sem verificação pela internet", antiga.Mensagem);

            await app.InstalarLicencaAsync(Hoje.AddYears(1), verificacao: Dominio);
            var semRegisto = await Verificar();
            Assert.Equal((true, EstadoLicenca.Valida, true), (semRegisto.Consultado, semRegisto.Estado.Estado, semRegisto.Estado.VerificacaoRemota));
            Assert.NotNull(semRegisto.Estado.VerificadaEmUtc);

            // Publicação assinada por outra chave ou de outro NUIT: ignorada.
            using (var falsa = ChavesLicenca.Nova())
                Publicar(true, 100, falsa);
            Assert.Equal(EstadoLicenca.Valida, (await Verificar()).Estado.Estado);
            Publicar(true, 100, nuit: "400999999");
            Assert.Equal(EstadoLicenca.Valida, (await Verificar()).Estado.Estado);

            // Suspensa: vendas bloqueadas, consultas continuam.
            Publicar(true, 100);
            var suspensa = await Verificar();
            Assert.Equal((EstadoLicenca.Suspensa, true), (suspensa.Estado.Estado, suspensa.Estado.Bloqueada));
            Assert.Contains("suspensa pela LAM Company", suspensa.Estado.Mensagem);
            var recusa = await Vender();
            Assert.Equal(HttpStatusCode.Forbidden, recusa.StatusCode);
            Assert.Contains("licenca-bloqueada", await recusa.Content.ReadAsStringAsync());
            await c.Gerente.GetAsync("/api/pedidos").Esperar(HttpStatusCode.OK);
            Assert.Equal(EstadoLicenca.Suspensa, (await app.CreateClient().Obter<EstadoLicencaDto>("/api/licenca/estado")).Estado); // ecrã de entrada

            // Sem internet, registo apagado ou resposta antiga (repetida): continua suspensa.
            app.Dns.SemInternet = true;
            var semNet = await Verificar();
            Assert.Equal((false, EstadoLicenca.Suspensa), (semNet.Consultado, semNet.Estado.Estado));
            app.Dns.SemInternet = false;
            app.Dns.Registos.TryRemove(Registo, out _);
            Assert.Equal(EstadoLicenca.Suspensa, (await Verificar()).Estado.Estado);
            Publicar(false, 50);
            var antigaResp = await Verificar();
            Assert.Equal(EstadoLicenca.Suspensa, antigaResp.Estado.Estado);
            Assert.Contains("mais antiga", antigaResp.Mensagem);

            // Reactivada (publicação mais recente): vende logo.
            Publicar(false, 200);
            Assert.Equal((EstadoLicenca.Valida, false), ((await Verificar()).Estado.Estado, (await Verificar()).Estado.Bloqueada));
            await Vender().Esperar(HttpStatusCode.Created);

            await using var db = app.CriarContexto();
            var accoes = await db.RegistosAuditoria.Where(a => a.Accao == "licenca.suspensa" || a.Accao == "licenca.reactivada")
                .OrderByDescending(a => a.Id).Select(a => a.Accao).Take(2).ToListAsync();
            Assert.Equal(["licenca.reactivada", "licenca.suspensa"], accoes);
        }
        finally
        {
            app.Dns.SemInternet = false;
            app.Dns.Registos.Clear();
            await using (var db = app.CriarContexto())
                await db.Configuracoes.Where(x => x.Chave == ChavesConfiguracao.LicencaEstadoRemoto || x.Chave == ChavesConfiguracao.LicencaVerificadaEm).ExecuteDeleteAsync();
            await app.InstalarLicencaAsync(Hoje.AddYears(1));
        }
    }
}
