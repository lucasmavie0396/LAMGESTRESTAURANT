using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using LAMGest.GeradorLicencas;
using LAMGestRestaurant.Licenciamento;

namespace LAMGest.GeradorLicencas.Tests;

/// <summary>API da Cloudflare simulada: regista cada pedido e responde conforme o caminho.</summary>
internal sealed class CloudflareFalsa : HttpMessageHandler
{
    public List<(string Metodo, string Caminho, JsonNode? Corpo)> Pedidos { get; } = [];
    public JsonArray TuneisExistentes { get; set; } = [];
    public JsonArray RegistosDns { get; set; } = [];
    public HttpStatusCode? Recusar { get; set; }
    public string? Autorizacao { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken ct)
    {
        var caminho = pedido.RequestUri!.PathAndQuery.Replace("/client/v4/", "");
        var corpo = pedido.Content is null ? null : JsonNode.Parse(await pedido.Content.ReadAsStringAsync(ct));
        Pedidos.Add((pedido.Method.Method, caminho, corpo));
        Autorizacao = pedido.Headers.Authorization?.ToString();
        if (Recusar is { } codigo)
            return Resposta(codigo, new JsonObject { ["success"] = false, ["errors"] = new JsonArray(new JsonObject { ["code"] = 10000, ["message"] = "Authentication error" }) });
        JsonNode? resultado = (pedido.Method.Method, caminho) switch
        {
            ("GET", var c) when c.StartsWith("zones?name=") => new JsonArray(new JsonObject { ["id"] = "zona1" }),
            ("GET", var c) when c.Contains("/cfd_tunnel?") => TuneisExistentes.DeepClone(),
            ("POST", var c) when c.EndsWith("/cfd_tunnel") => new JsonObject { ["id"] = "tunel-novo" },
            ("GET", var c) when c.EndsWith("/token") => JsonValue.Create("eyJhIjoiY29udGEiLCJ0IjoidHVuZWwiLCJzIjoic2VncmVkbyJ9"),
            ("GET", var c) when c.Contains("/dns_records?") => RegistosDns.DeepClone(),
            _ => new JsonObject(),
        };
        return Resposta(HttpStatusCode.OK, new JsonObject { ["success"] = true, ["errors"] = new JsonArray(), ["result"] = resultado });
    }

    private static HttpResponseMessage Resposta(HttpStatusCode codigo, JsonNode corpo) =>
        new(codigo) { Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json") };
}

public class ApiCloudflareTests
{
    private const string Conta = "0123456789abcdef0123456789abcdef";
    private static readonly ContaCloudflare ContaTeste = new("lamgest.co.mz", Conta, "", 8080);

    private static (ApiCloudflare Api, CloudflareFalsa Falsa) Criar()
    {
        var falsa = new CloudflareFalsa();
        return (new ApiCloudflare(new HttpClient(falsa), ContaTeste, "token-api-de-teste"), falsa);
    }

    [Fact]
    public async Task Cria_o_tunel_aponta_o_ao_LAMGest_e_cria_o_endereco_no_DNS()
    {
        var (api, falsa) = Criar();
        var tunel = await api.CriarAsync("lamgest-400123456", "omeurestaurante");

        Assert.Equal(new TunelRestaurante("tunel-novo", "omeurestaurante.lamgest.co.mz", "eyJhIjoiY29udGEiLCJ0IjoidHVuZWwiLCJzIjoic2VncmVkbyJ9"), tunel);
        Assert.Equal("Bearer token-api-de-teste", falsa.Autorizacao);
        var criar = Assert.Single(falsa.Pedidos, p => p.Metodo == "POST" && p.Caminho == $"accounts/{Conta}/cfd_tunnel");
        Assert.Equal(("lamgest-400123456", "cloudflare"), (criar.Corpo!["name"]!.GetValue<string>(), criar.Corpo["config_src"]!.GetValue<string>()));
        var config = Assert.Single(falsa.Pedidos, p => p.Metodo == "PUT" && p.Caminho.EndsWith("/cfd_tunnel/tunel-novo/configurations"));
        var regras = config.Corpo!["config"]!["ingress"]!.AsArray();
        Assert.Equal(("omeurestaurante.lamgest.co.mz", "http://localhost:8080"), (regras[0]!["hostname"]!.GetValue<string>(), regras[0]!["service"]!.GetValue<string>()));
        Assert.Equal("http_status:404", regras[1]!["service"]!.GetValue<string>()); // nenhum outro endereço chega ao servidor
        var dns = Assert.Single(falsa.Pedidos, p => p.Metodo == "POST" && p.Caminho == "zones/zona1/dns_records");
        Assert.Equal(("CNAME", "tunel-novo.cfargotunnel.com", true),
            (dns.Corpo!["type"]!.GetValue<string>(), dns.Corpo["content"]!.GetValue<string>(), dns.Corpo["proxied"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Repetir_reaproveita_o_tunel_e_o_endereco_ja_criados()
    {
        var (api, falsa) = Criar();
        falsa.TuneisExistentes = [new JsonObject { ["id"] = "tunel-antigo" }];
        falsa.RegistosDns = [new JsonObject { ["id"] = "dns1", ["type"] = "CNAME", ["content"] = "tunel-antigo.cfargotunnel.com" }];

        var tunel = await api.CriarAsync("lamgest-400123456", "omeurestaurante");

        Assert.Equal("tunel-antigo", tunel.TunelId);
        Assert.DoesNotContain(falsa.Pedidos, p => p.Metodo == "POST");
        Assert.Contains(falsa.Pedidos, p => p.Metodo == "PUT" && p.Caminho == "zones/zona1/dns_records/dns1");
    }

    [Fact]
    public async Task Nunca_substitui_um_endereco_do_DNS_que_aponta_para_outro_lado()
    {
        var (api, falsa) = Criar();
        falsa.RegistosDns = [new JsonObject { ["id"] = "dns1", ["type"] = "A", ["content"] = "41.220.10.20" }];

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => api.CriarAsync("lamgest-400123456", "www"));
        Assert.Contains("já existe no DNS", ex.Message);
        Assert.DoesNotContain(falsa.Pedidos, p => p.Caminho.StartsWith("zones/zona1/dns_records/") || (p.Metodo == "POST" && p.Caminho.EndsWith("dns_records")));
    }

    [Fact]
    public async Task Token_recusado_da_uma_mensagem_clara()
    {
        var (api, falsa) = Criar();
        falsa.Recusar = HttpStatusCode.Forbidden;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => api.VerificarAsync());
        Assert.Contains("recusou o token", ex.Message);
        Assert.Contains("Authentication error", ex.Message);
    }

    [Fact]
    public async Task Apagar_tira_o_endereco_do_DNS_e_apaga_o_tunel()
    {
        var (api, falsa) = Criar();
        falsa.RegistosDns = [new JsonObject { ["id"] = "dns1", ["type"] = "CNAME", ["content"] = "tunel-x.cfargotunnel.com" }];

        await api.ApagarAsync("tunel-x", "omeurestaurante.lamgest.co.mz");

        Assert.Equal(["zones/zona1/dns_records/dns1", $"accounts/{Conta}/cfd_tunnel/tunel-x/connections", $"accounts/{Conta}/cfd_tunnel/tunel-x"],
            falsa.Pedidos.Where(p => p.Metodo == "DELETE").Select(p => p.Caminho));
    }

    [Theory]
    [InlineData("Restaurante Sol Nascente", "restaurante-sol-nascente")]
    [InlineData("  Pastelaria Açúcar & Café!  ", "pastelaria-acucar-cafe")]
    public void Sugere_o_subdominio_pelo_nome(string nome, string esperado) => Assert.Equal(esperado, ContaCloudflare.Sugerir(nome));

    [Theory]
    [InlineData("-mau")]
    [InlineData("com espaço")]
    [InlineData("a.b")]
    [InlineData("")]
    public void Recusa_subdominios_invalidos(string sub) => Assert.Throws<ArgumentException>(() => ContaCloudflare.ValidarSubdominio(sub));

    [Fact]
    public void A_conta_guarda_o_token_cifrado_e_valida_os_dados()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "lamgest-cf-" + Guid.NewGuid().ToString("N"));
        try
        {
            ContaCloudflare.Criar(" LAMGest.co.mz ", Conta.ToUpperInvariant(), "token-secreto-da-api-123", 8080).Gravar(pasta);
            Assert.DoesNotContain("token-secreto", File.ReadAllText(Path.Combine(pasta, "cloudflare.json")));
            var lida = ContaCloudflare.Ler(pasta)!;
            Assert.Equal(("lamgest.co.mz", Conta, "token-secreto-da-api-123"), (lida.Dominio, lida.ContaId, lida.TokenApi()));
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        }
        Assert.Throws<ArgumentException>(() => ContaCloudflare.Criar("lamgest", Conta, "token-secreto-da-api-123", 8080));
        Assert.Throws<ArgumentException>(() => ContaCloudflare.Criar("lamgest.co.mz", "123", "token-secreto-da-api-123", 8080));
    }

    [Fact]
    public void O_codigo_leva_o_endereco_e_o_token_e_aguenta_quebras_de_linha()
    {
        var codigo = CodigoAcessoRemoto.Criar("omeurestaurante.lamgest.co.mz", "eyJhIjoiYSJ9");
        Assert.Equal(("omeurestaurante.lamgest.co.mz", "eyJhIjoiYSJ9"), CodigoAcessoRemoto.Ler(codigo.Insert(20, "\r\n ")));
        Assert.Null(CodigoAcessoRemoto.Ler("LAMGEST1.abc"));
        Assert.Null(CodigoAcessoRemoto.Ler("LAMGEST-REMOTO:sotexto"));
    }
}

/// <summary>Links dos clientes na base das licenças (SQL Server de testes, base apagada no fim).</summary>
public sealed class AcessoRemotoBaseTests : IDisposable
{
    private readonly BaseLicencas db = new(new LigacaoBase(Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON",
        $"LicRemoto_{Guid.NewGuid():N}_Testes"), "TESTE\\operador");

    public AcessoRemotoBaseTests() => db.Preparar();

    public void Dispose() => db.ApagarBaseDeTestes();

    [Fact]
    public void Regista_o_link_impede_enderecos_repetidos_e_apagar_fica_no_historico()
    {
        var sol = db.CriarCliente("Restaurante Sol", "400123456", null, Plano.Mensal, 2500m, null);
        var lua = db.CriarCliente("Pizzaria Lua", "400111222", null, Plano.Mensal, 2000m, null);
        Assert.Null(db.AcessoRemoto(sol));

        db.RegistarAcessoRemoto(sol, new TunelRestaurante("t1", "sol.lamgest.co.mz", "segredo"));
        var link = db.AcessoRemoto(sol)!;
        Assert.Equal(("t1", "sol.lamgest.co.mz", "TESTE\\operador"), (link.TunelId, link.Endereco, link.CriadoPor));
        Assert.Equal("Restaurante Sol", db.DonoDoEndereco("sol.lamgest.co.mz", lua));
        Assert.Null(db.DonoDoEndereco("sol.lamgest.co.mz", sol));

        db.RegistarCodigoAcessoRemoto(sol, link.Endereco);
        Assert.Throws<ArgumentException>(() => db.ApagarAcessoRemoto(sol, ""));
        db.ApagarAcessoRemoto(sol, "Cliente saiu");
        Assert.Null(db.AcessoRemoto(sol));
        Assert.Null(db.DonoDoEndereco("sol.lamgest.co.mz", lua));
        Assert.Equal(["acesso-remoto.apagar", "acesso-remoto.codigo", "acesso-remoto.criar"],
            db.Historico(sol).Where(h => h.Accao.StartsWith("acesso-remoto")).Select(h => h.Accao));
        Assert.DoesNotContain(db.Historico(sol), h => h.Detalhe.Contains("segredo")); // o token nunca fica na base
    }
}
