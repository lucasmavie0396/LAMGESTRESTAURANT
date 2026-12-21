using System.Net;
using System.Net.Http.Json;
using System.Text;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Infrastructure.AcessoRemoto;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Acesso remoto pelo link do restaurante (túnel Cloudflare): configuração, regras dos pedidos de fora e o túnel.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class AcessoRemotoTests(AplicacaoTeste app)
{
    private const string Url = "/api/configuracoes/acesso-remoto";
    private const string IpDeFora = "41.220.10.20";

    /// <summary>Token com o formato dos da Cloudflare (base64 de {"a","t","s"}); não liga a nada.</summary>
    private static readonly string Token = Convert.ToBase64String(Encoding.UTF8.GetBytes(
        "{\"a\":\"0123456789abcdef0123456789abcdef\",\"t\":\"11111111-2222-3333-4444-555555555555\",\"s\":\"c2VncmVkby1kZS10ZXN0ZQ==\"}"));

    [Theory]
    [InlineData("Restaurante.LAMGest.co.mz", "restaurante.lamgest.co.mz")]
    [InlineData("https://omeurestaurante.lamgest.co.mz/", "omeurestaurante.lamgest.co.mz")]
    [InlineData("http://x.com", null)]
    [InlineData("so-um-nome", null)]
    [InlineData("a b.com", null)]
    [InlineData("", null)]
    public void Endereco_do_restaurante_e_so_o_nome_do_servidor(string escrito, string? esperado) =>
        Assert.Equal(esperado, ServicoAcessoRemoto.NormalizarEndereco(escrito));

    [Fact]
    public void Token_tem_o_formato_da_Cloudflare()
    {
        Assert.True(ServicoAcessoRemoto.TokenValido(Token));
        Assert.True(ServicoAcessoRemoto.TokenValido(Token.TrimEnd('='))); // o painel por vezes mostra-o sem o «=» final
        Assert.False(ServicoAcessoRemoto.TokenValido("cloudflared service install abc"));
        Assert.False(ServicoAcessoRemoto.TokenValido(Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"a\":\"1\",\"t\":\"2\"} e mais texto para ter tamanho"))));
    }

    private HttpClient DeFora()
    {
        // Quem abre o link está sempre em HTTPS (na Cloudflare): o cookie da sessão remota só segue cifrado.
        var c = app.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Add(PedidoRemoto.CabecalhoIp, IpDeFora);
        return c;
    }

    private async Task<HttpResponseMessage> EntrarDeForaAsync(HttpClient cliente, string nome) =>
        await cliente.PostAsJsonAsync("/api/auth/login", new { nomeUtilizador = nome, palavraPasse = AplicacaoTeste.PalavraPasseTeste });

    private async Task<string> UtilizadorComPermissoesAsync(params string[] permissoes)
    {
        var perfil = $"Remoto {Guid.NewGuid():N}"[..20];
        await app.ComServicos(async s =>
        {
            var rm = s.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<Infrastructure.Identidade.Perfil>>();
            var p = new Infrastructure.Identidade.Perfil(perfil);
            await rm.CreateAsync(p);
            foreach (var x in permissoes)
                await rm.AddClaimAsync(p, new System.Security.Claims.Claim(Permissoes.ClaimType, x));
            return true;
        });
        return await app.CriarUtilizadorAsync(perfil);
    }

    [Fact]
    public async Task Link_do_restaurante_so_para_quem_tem_a_permissao_e_sem_vender_nem_caixa()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        try
        {
            // Configurar: validações; o token nunca volta para o ecrã. (Base partilhada: começa sem token guardado.)
            await using (var db = app.CriarContexto())
                await db.Configuracoes.Where(c => c.Chave == ServicoAcessoRemoto.ChaveToken).ExecuteDeleteAsync();
            await admin.Put(Url, new GuardarAcessoRemoto(false, null, null, ExigirCodigo: false)).Esperar(HttpStatusCode.OK);
            await admin.Put(Url, new GuardarAcessoRemoto(true, "teste.lamgest.co.mz", null)).Esperar(HttpStatusCode.UnprocessableEntity);
            await admin.Put(Url, new GuardarAcessoRemoto(true, "teste.lamgest.co.mz", "isto-nao-e-um-token-valido-mas-e-comprido-o-suficiente")).Esperar(HttpStatusCode.UnprocessableEntity);
            await admin.Put(Url, new GuardarAcessoRemoto(true, "http://teste", Token)).Esperar(HttpStatusCode.UnprocessableEntity);
            var r = await admin.Put(Url, new GuardarAcessoRemoto(false, "https://Teste.LAMGest.co.mz/", Token)).Esperar(HttpStatusCode.OK);
            Assert.DoesNotContain(Token.TrimEnd('='), await r.Content.ReadAsStringAsync());
            var desligado = await r.Ler<AcessoRemotoDto>();
            Assert.Equal(("teste.lamgest.co.mz", true, false), (desligado.Endereco, desligado.TemToken, desligado.Activo));
            Assert.Contains(Permissoes.PosUsar, desligado.PermissoesBloqueadas);
            await (await app.ClienteComPermissoesAsync(Permissoes.RelatoriosVendas)).GetAsync(Url).Esperar(HttpStatusCode.Forbidden);
            await using (var db = app.CriarContexto())
            {
                var guardado = await db.Configuracoes.SingleAsync(c => c.Chave == ServicoAcessoRemoto.ChaveToken);
                Assert.NotEqual(Token, guardado.Valor); // cifrado
            }

            // Desligado: de fora, nada (nem a página).
            var fora = DeFora();
            await fora.GetAsync("/api/saude").Esperar(HttpStatusCode.Forbidden);
            Assert.Contains("desligado", await (await fora.GetAsync("/")).Content.ReadAsStringAsync());

            // Ligado com o código enviado pela LAM Company (endereço e token num só texto; com quebras de linha de copiar/colar).
            await admin.Put(Url, new GuardarAcessoRemoto(true, null, null, "LAMGEST-REMOTO:sem-token")).Esperar(HttpStatusCode.UnprocessableEntity);
            var codigo = LAMGestRestaurant.Licenciamento.CodigoAcessoRemoto.Criar("teste.lamgest.co.mz", Token).Insert(30, "\n");
            var ligado = await (await admin.Put(Url, new GuardarAcessoRemoto(true, null, null, codigo)).Esperar(HttpStatusCode.OK)).Ler<AcessoRemotoDto>();
            Assert.Equal((true, "teste.lamgest.co.mz", true), (ligado.Activo, ligado.Endereco, ligado.TemToken));

            // Sem a permissão do acesso remoto: recusado, mesmo com a palavra-passe certa (o Gerente não a tem por omissão).
            var gerente = await app.CriarUtilizadorAsync(PerfisPadrao.Gerente);
            await EntrarDeForaAsync(fora, gerente).Esperar(HttpStatusCode.Forbidden);
            await fora.GetAsync("/api/auth/me").Esperar(HttpStatusCode.Unauthorized);

            // Com a permissão: entra, mas sem vender, cobrar nem caixa; o resto fica.
            var nome = await UtilizadorComPermissoesAsync(Permissoes.AcessoRemoto, Permissoes.PosUsar, Permissoes.CaixaOperar, Permissoes.RelatoriosVendas, Permissoes.ProdutosVer);
            var sessao = await (await EntrarDeForaAsync(fora, nome).Esperar(HttpStatusCode.OK)).Ler<SessaoUtilizador>();
            Assert.True(sessao.Remoto);
            Assert.Equal([Permissoes.AcessoRemoto, Permissoes.ProdutosVer, Permissoes.RelatoriosVendas], sessao.Permissoes);
            await fora.GetAsync("/api/produtos").Esperar(HttpStatusCode.OK);
            Assert.Equal(sessao.Permissoes, (await fora.Obter<SessaoUtilizador>("/api/auth/me")).Permissoes);

            // O que só serve no restaurante: recusado; o ecrã de entrada não mostra nomes.
            await fora.PostAsJsonAsync("/api/auth/login-pin", new { utilizadorId = 1, pin = "1357" }).Esperar(HttpStatusCode.Forbidden);
            await fora.GetAsync("/api/tablets/ligacao").Esperar(HttpStatusCode.Forbidden);
            await fora.GetAsync("/api/agente/trabalhos").Esperar(HttpStatusCode.Forbidden);
            Assert.Empty(await fora.Obter<List<object>>("/api/auth/tactil"));

            // Uma sessão aberta no restaurante não serve de fora.
            var (local, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
            local.DefaultRequestHeaders.Add(PedidoRemoto.CabecalhoIp, IpDeFora);
            await local.GetAsync("/api/auth/me").Esperar(HttpStatusCode.Unauthorized);

            // Auditoria com o endereço real de quem abriu o link.
            await using (var db = app.CriarContexto())
            {
                var entrada = await db.RegistosAuditoria.Where(a => a.Accao == "login" && a.Detalhes!.Contains(nome)).SingleAsync();
                Assert.Contains("acesso remoto", entrada.Detalhes);
                Assert.Equal(IpDeFora, entrada.EnderecoIp);
                Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "login.falhado" && a.Detalhes!.Contains(gerente) && a.Detalhes.Contains("sem acesso remoto")));
                Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "acesso-remoto.ligar"));
            }

            // «Desligar»: corta já, também a sessão que estava aberta.
            await admin.PostAsync($"{Url}/desligar", null).Esperar(HttpStatusCode.NoContent);
            await fora.GetAsync("/api/produtos").Esperar(HttpStatusCode.Forbidden);
        }
        finally
        {
            await admin.PostAsync($"{Url}/desligar", null);
        }
    }

    private sealed class ProgramaFalso : IProgramaTunel
    {
        public string? Instalado { get; set; } = @"C:\Program Files (x86)\cloudflared\cloudflared.exe";
        public List<string> Tokens { get; } = [];
        public Action<string>? Linha { get; private set; }
        public ProcessoFalso? Ultimo { get; private set; }

        public string? Caminho() => Instalado;

        public IProcessoTunel Iniciar(string caminho, string token, Action<string> linha)
        {
            Tokens.Add(token);
            Linha = linha;
            return Ultimo = new ProcessoFalso();
        }
    }

    private sealed class ProcessoFalso : IProcessoTunel
    {
        public bool Terminou { get; set; }
        public bool Parado { get; private set; }
        public void Parar() => Parado = Terminou = true;
        public void Dispose() { }
    }

    [Fact]
    public async Task Tunel_arranca_com_o_token_guardado_mostra_o_estado_e_para_ao_desligar()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        await admin.Put(Url, new GuardarAcessoRemoto(false, "teste.lamgest.co.mz", Token)).Esperar(HttpStatusCode.OK);
        var config = new ConfigAcessoRemoto();
        var programa = new ProgramaFalso { Instalado = null };
        var tunel = new TunelCloudflare(app.Services.GetRequiredService<IServiceScopeFactory>(), config, programa, NullLogger<TunelCloudflare>.Instance);

        await tunel.VerificarAsync(default);
        Assert.Equal(EstadoTunel.Desligado, config.Estado.Estado);

        config.Definir(true, "teste.lamgest.co.mz");
        await tunel.VerificarAsync(default);
        Assert.Equal(EstadoTunel.SemPrograma, config.Estado.Estado);

        programa.Instalado = @"C:\Program Files (x86)\cloudflared\cloudflared.exe";
        await tunel.VerificarAsync(default);
        Assert.Equal(EstadoTunel.ALigar, config.Estado.Estado);
        Assert.Equal([Token], programa.Tokens);

        programa.Linha!("2026-12-09T10:00:00Z ERR Failed to dial a quic connection error=\"timeout\"");
        await tunel.VerificarAsync(default);
        Assert.Equal((EstadoTunel.Erro, "Failed to dial a quic connection error=\"timeout\""), (config.Estado.Estado, config.Estado.Mensagem));
        programa.Linha!("2026-12-09T10:00:05Z INF Registered tunnel connection connIndex=0 location=jnb01 protocol=quic");
        await tunel.VerificarAsync(default);
        Assert.Equal(EstadoTunel.Ligado, config.Estado.Estado);
        Assert.Single(programa.Tokens); // continua o mesmo processo

        // Configuração gravada de novo: arranca outra vez; desligado: pára.
        var primeiro = programa.Ultimo!;
        config.Definir(true, "teste.lamgest.co.mz");
        await tunel.VerificarAsync(default);
        Assert.True(primeiro.Parado);
        Assert.Equal(2, programa.Tokens.Count);
        config.Definir(false, "teste.lamgest.co.mz");
        await tunel.VerificarAsync(default);
        Assert.True(programa.Ultimo!.Parado);
        Assert.Equal(EstadoTunel.Desligado, config.Estado.Estado);
    }
}
