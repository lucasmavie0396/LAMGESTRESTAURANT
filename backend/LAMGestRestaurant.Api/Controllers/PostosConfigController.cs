using System.Net.NetworkInformation;
using System.Net.Sockets;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Endereços do servidor na rede local, para os tablets se ligarem.</summary>
/// <summary>
/// <see cref="Enderecos"/>: só os da rede escolhida para os tablets, se houver uma (vazio se essa rede estiver desligada; todos se ficar atrás de um router).
/// <see cref="EnderecosVpn"/>: endereços deste servidor numa VPN privada (Tailscale), para o acesso dos tablets fora do restaurante.
/// <see cref="Redes"/>: redes locais do servidor que se podem escolher; <see cref="RedeTablets"/>: a escolhida (null = automática).
/// <see cref="PorRouter"/>: a escolhida fica atrás de um router e o servidor não está ligado a ela.
/// </summary>
public sealed record RedeServidor(IReadOnlyList<string> Enderecos, int Porta, IReadOnlyList<string>? EnderecosVpn = null,
    IReadOnlyList<RedeLocalServidor>? Redes = null, string? RedeTablets = null, bool PorRouter = false);

/// <summary>Uma rede local do servidor: CIDR, nome da placa no Windows, endereço(s) do servidor nela e se é sem fios.</summary>
public sealed record RedeLocalServidor(string Rede, string Nome, string Endereco, bool SemFios);

/// <summary>APK da app de venda no servidor (<see cref="Disponivel"/>) e os endereços completos de descarga, em HTTP.</summary>
public sealed record AppVendaServidor(bool Disponivel, long? Tamanho, DateTime? ActualizadaEmUtc, IReadOnlyList<string> Enderecos, string? RedeTablets = null,
    IReadOnlyList<RedeLocalServidor>? Redes = null, string? Versao = null, bool ChaveFixa = false);

/// <summary>Configurações → Postos: estado de todos os postos e escolha do posto de ligação dos tablets.</summary>
[ApiController]
[Route("api/configuracoes/postos")]
[ExigePermissao(Permissoes.ConfiguracoesGerir)]
public class PostosConfigController(ServicoPostos postos, ServicoAparelhos aparelhos, Application.Comum.ConfiguracoesSistema config) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<PostoEstadoDto>> Listar(CancellationToken ct) => postos.ListarAsync(ct);

    /// <summary>Tablets e telemóveis com a app de venda (sem os retirados).</summary>
    [HttpGet("aparelhos")]
    public Task<IReadOnlyList<AparelhoDto>> Aparelhos(CancellationToken ct) => aparelhos.ListarAsync(ct);

    [HttpPut("aparelhos/{id:int}")]
    public async Task<IActionResult> GuardarAparelho(int id, GuardarAparelho dados, CancellationToken ct)
    {
        await aparelhos.GuardarAsync(id, dados, ct);
        return NoContent();
    }

    [HttpPost("aparelhos/{id:int}/bloquear")]
    public async Task<IActionResult> Bloquear(int id, MotivoAparelho dados, CancellationToken ct)
    {
        await aparelhos.BloquearAsync(id, dados.Motivo, ct);
        return NoContent();
    }

    [HttpPost("aparelhos/{id:int}/desbloquear")]
    public async Task<IActionResult> Desbloquear(int id, CancellationToken ct)
    {
        await aparelhos.DesbloquearAsync(id, ct);
        return NoContent();
    }

    [HttpPost("aparelhos/{id:int}/remover")]
    public async Task<IActionResult> Remover(int id, CancellationToken ct)
    {
        await aparelhos.RemoverAsync(id, ct);
        return NoContent();
    }

    /// <summary>Pede aos tablets que instalem a app que este servidor tem (sem ids: todos os desactualizados); devolve quantos a vão receber.</summary>
    [HttpPost("aparelhos/actualizar-app")]
    public async Task<int> ActualizarApp(PedirActualizacaoApp dados, [FromServices] ServicoActualizacaoApp actualizacao, CancellationToken ct) =>
        await actualizacao.PedirAsync(dados.Ids, ct);

    [HttpPost("aparelhos/{id:int}/cancelar-actualizacao")]
    public async Task<IActionResult> CancelarActualizacao(int id, [FromServices] ServicoActualizacaoApp actualizacao, CancellationToken ct)
    {
        await actualizacao.CancelarAsync(id, ct);
        return NoContent();
    }

    /// <summary>Bloqueia todos os tablets activos do posto; devolve quantos.</summary>
    [HttpPost("{id:int}/tablets/bloquear-todos")]
    public async Task<int> BloquearTodos(int id, MotivoAparelho dados, CancellationToken ct) => await aparelhos.BloquearTodosAsync(id, dados.Motivo, ct);

    [HttpPut("{id:int}/tablets/maximo")]
    public async Task<IActionResult> Maximo(int id, DefinirMaximoTablets dados, CancellationToken ct)
    {
        await aparelhos.DefinirMaximoAsync(id, dados.Maximo, ct);
        return NoContent();
    }

    /// <summary>
    /// Endereços deste servidor na rede local, com a porta em que ele está à escuta: é o que os tablets vão usar.
    /// Só endereços privados (nunca públicos, que dependeriam da internet); as placas reais vêm antes das virtuais.
    /// Com uma rede escolhida para os tablets, só os endereços dessa rede.
    /// </summary>
    [HttpGet("rede")]
    public async Task<RedeServidor> Rede()
    {
        var (escolhida, porRouter) = await RedeTabletsAsync();
        var porta = PortaActual();
        var esquema = HttpContext.Request.Scheme;
        var vpn = PlacasDeRede.Listar().Where(PlacasDeRede.Vpn).Select(p => $"{esquema}://{p.Subrede.Endereco}:{porta}").Distinct().ToList();
        return new RedeServidor(EnderecosLocais(esquema, porta, porRouter ? null : escolhida), porta, vpn, PlacasDeRede.RedesLocais(), escolhida, porRouter);
    }

    /// <summary>
    /// APK da app de venda neste servidor e os endereços de descarga (sempre em HTTP: um telemóvel novo ainda não confia
    /// no certificado local). Sem APK, o quadro pede para actualizar o servidor com o Setup novo.
    /// </summary>
    [HttpGet("app-venda")]
    public async Task<AppVendaServidor> AppVendaInfo([FromServices] IConfiguration configuracao, [FromServices] Microsoft.AspNetCore.Hosting.Server.IServer servidor,
        [FromServices] IAppVenda appVenda)
    {
        var (escolhida, porRouter) = await RedeTabletsAsync();
        var ficheiro = new FileInfo(AppVenda.Ficheiro(configuracao));
        var portaHttp = servidor.Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()?.Addresses
            .Select(a => Uri.TryCreate(a.Replace("://*", "://localhost").Replace("://+", "://localhost"), UriKind.Absolute, out var u) ? u : null)
            .FirstOrDefault(u => u?.Scheme == Uri.UriSchemeHttp)?.Port
            ?? (HttpContext.Request.IsHttps ? 80 : PortaActual());
        var enderecos = EnderecosLocais(Uri.UriSchemeHttp, portaHttp, porRouter ? null : escolhida).Select(e => e + AppVenda.Rota).ToList();
        var versao = appVenda.Actual();
        return ficheiro.Exists
            ? new AppVendaServidor(true, ficheiro.Length, ficheiro.LastWriteTimeUtc, enderecos, escolhida, PlacasDeRede.RedesLocais(), versao?.Versao, versao?.ChaveFixa ?? false)
            : new AppVendaServidor(false, null, null, enderecos, escolhida);
    }

    private int PortaActual() =>
        HttpContext.Connection.LocalPort > 0 ? HttpContext.Connection.LocalPort : HttpContext.Request.Host.Port ?? (HttpContext.Request.IsHttps ? 443 : 80);

    /// <summary>
    /// Rede escolhida para os tablets (null = automática) e se fica atrás de um router. Se o servidor tiver entretanto uma placa nessa rede, é uma
    /// rede dele como as outras: usa-se o endereço directo.
    /// </summary>
    private async Task<(string? Rede, bool PorRouter)> RedeTabletsAsync()
    {
        var rede = RedeLocal.LerRede(await config.TextoAsync(Domain.Sistema.ChavesConfiguracao.RedeTablets))?.ToString();
        var porRouter = rede is not null && await config.TextoAsync(Domain.Sistema.ChavesConfiguracao.RedeTabletsPorRouter) == "true"
            && PlacasDeRede.Listar().All(p => p.Subrede.Rede != rede);
        return (rede, porRouter);
    }

    private static List<string> EnderecosLocais(string esquema, int porta, string? redeTablets) =>
        [.. PlacasDeRede.Listar()
            .Where(p => RedeLocal.Privado(p.Subrede.Endereco) || RedeLocal.Automatico(p.Subrede.Endereco))
            .Where(p => redeTablets is null || p.Subrede.Rede == redeTablets)
            .OrderBy(p => RedeLocal.Automatico(p.Subrede.Endereco)).ThenBy(p => p.Virtual)
            .Select(p => $"{esquema}://{p.Subrede.Endereco}:{porta}")
            .Distinct()];

    /// <summary>Escolhe (activo) ou retira o posto de ligação dos tablets; ao escolher devolve o código de emparelhamento.</summary>
    [HttpPost("{id:int}/tablets")]
    public async Task<IActionResult> Tablets(int id, DefinirTablets dados, CancellationToken ct) =>
        await postos.DefinirTabletsAsync(id, dados.Activo, ct) is { } codigo ? Ok(codigo) : NoContent();

    /// <summary>Gera um código de emparelhamento novo (o anterior deixa de valer).</summary>
    [HttpPost("{id:int}/tablets/codigo")]
    public Task<CodigoTablets> NovoCodigo(int id, CancellationToken ct) => postos.NovoCodigoTabletsAsync(id, ct);

    /// <summary>Ecrã do posto: modo táctil e tamanho do sistema (o navegador do posto aplica-o no minuto seguinte ou ao recarregar).</summary>
    [HttpPut("{id:int}/ecra")]
    public async Task<IActionResult> Ecra(int id, EcraPostoDto dados, CancellationToken ct)
    {
        await postos.ConfigurarEcraAsync(id, dados, ct);
        return NoContent();
    }

    /// <summary>Visor do cliente do posto: visor de poste (porta COM) ou segundo monitor.</summary>
    [HttpPut("{id:int}/visor")]
    public async Task<IActionResult> Visor(int id, ConfigurarVisor dados, [FromServices] ServicoVisor visor, CancellationToken ct)
    {
        await visor.ConfigurarAsync(id, dados, ct);
        return NoContent();
    }

    /// <summary>Balança ligada ao posto (porta COM), lida pelo agente.</summary>
    [HttpPut("{id:int}/balanca")]
    public async Task<IActionResult> Balanca(int id, ConfigurarBalanca dados, [FromServices] ServicoBalanca balanca, CancellationToken ct)
    {
        await balanca.ConfigurarAsync(id, dados, ct);
        return NoContent();
    }

    /// <summary>Mostra uma mensagem de teste no visor do posto.</summary>
    [HttpPost("{id:int}/visor/testar")]
    public async Task<IActionResult> TestarVisor(int id, [FromServices] ServicoVisor visor, CancellationToken ct)
    {
        await visor.TestarAsync(id, ct);
        return NoContent();
    }

    /// <summary>Endereço novo da página do visor (o anterior deixa de abrir).</summary>
    [HttpPost("{id:int}/visor/endereco")]
    public async Task<IActionResult> NovoEnderecoVisor(int id, [FromServices] ServicoVisor visor, CancellationToken ct)
    {
        await visor.NovoEnderecoAsync(id, ct);
        return NoContent();
    }

    /// <summary>QR code (SVG em JSON) do texto de emparelhamento, para o tablet ler com a câmara. Pedido por POST: o código não vai no endereço.</summary>
    [HttpPost("qr")]
    public IActionResult Qr(TextoQr dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Texto) || dados.Texto.Length > 500)
            throw new Application.Comum.RegraNegocioException("Texto do QR code inválido.");
        return Ok(new { svg = QrSvg.Desenhar(dados.Texto) });
    }
}

public sealed record TextoQr(string Texto);

public sealed record MotivoAparelho(string? Motivo);

/// <summary>Emparelhamento da app de venda (Android). Sem sessão: o operador só entra depois, com o seu utilizador.</summary>
[ApiController]
[Route("api/tablets")]
public class TabletsController(ServicoPostos postos) : ControllerBase
{
    [HttpPost("emparelhar")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public Task<PostoEmparelhado> Emparelhar(Emparelhar dados, CancellationToken ct) =>
        postos.EmparelharAsync(dados, HttpContext.Connection.RemoteIpAddress, [.. PlacasDeRede.Listar().Select(p => p.Subrede)], ct);

    /// <summary>
    /// Estado deste aparelho para a app (token no cabeçalho <c>X-LAMGest-Aparelho</c>): 200 se puder vender; bloqueado ou
    /// desconhecido, o filtro dos aparelhos responde 403 antes de chegar aqui.
    /// </summary>
    [HttpGet("aparelho")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public ActionResult<EstadoAparelhoApp> Aparelho([FromServices] Application.Comum.IAparelhoActual actual) =>
        actual.Aparelho is { } a ? new EstadoAparelhoApp(a.Id, a.Nome, a.TerminalId)
            : Problem(statusCode: StatusCodes.Status400BadRequest, title: "Aparelho", detail: "Pedido sem o token do aparelho.");

    /// <summary>Versão da app deste aparelho (também sem ninguém dentro); responde com a actualização que a gestão pediu, se houver.</summary>
    [HttpPost("aparelho/app")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public async Task<ActionResult<RespostaVersaoApp>> VersaoApp(VersaoAppAparelho dados, [FromServices] Application.Comum.IAparelhoActual actual,
        [FromServices] ServicoActualizacaoApp actualizacao, CancellationToken ct) =>
        actual.Aparelho is { } a ? await actualizacao.ReceberAsync(a.Id, dados, ct)
            : Problem(statusCode: StatusCodes.Status400BadRequest, title: "Aparelho", detail: "Pedido sem o token do aparelho.");

    /// <summary>
    /// Endereço do servidor fora do restaurante (VPN), que a app guarda quando abre no Wi-Fi do restaurante (antes de entrar).
    /// Null = acesso externo desligado. Só um endereço privado da VPN: não dá acesso a nada sem a VPN.
    /// </summary>
    [HttpGet("ligacao")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public async Task<LigacaoTablets> Ligacao([FromServices] Application.Comum.ConfiguracoesSistema config) =>
        new(await config.TextoAsync(Domain.Sistema.ChavesConfiguracao.EnderecoExternoTablets) is { Length: > 0 } e ? e : null);
}

public sealed record LigacaoTablets(string? EnderecoExterno);

/// <summary>Placas de rede IPv4 ligadas neste servidor (funciona com ou sem internet).</summary>
public static class PlacasDeRede
{
    private static readonly string[] Virtuais = ["virtual", "hyper-v", "vethernet", "vmware", "wsl", "tap-", "vpn"];

    /// <summary><c>Radmin</c>: placa da Radmin VPN (endereços 26.x, fora das gamas privadas, só dentro da rede Radmin).</summary>
    public static IReadOnlyList<(Subrede Subrede, bool Virtual, bool Radmin)> Listar() =>
        [.. Ligadas().Select(l => (l.Subrede, Virtual(l.Placa), (l.Placa.Name + " " + l.Placa.Description).Contains("Radmin", StringComparison.OrdinalIgnoreCase)))];

    /// <summary>Redes locais que se podem escolher para os tablets, as reais antes das virtuais; duas placas na mesma rede contam como uma só.</summary>
    public static IReadOnlyList<RedeLocalServidor> RedesLocais() =>
        [.. Ligadas()
            .Where(l => RedeLocal.LerRede(l.Subrede.Rede) is not null)
            .GroupBy(l => l.Subrede.Rede)
            .OrderBy(g => g.All(l => RedeLocal.Automatico(l.Subrede.Endereco))).ThenBy(g => g.All(l => Virtual(l.Placa)))
            .Select(g => new RedeLocalServidor(g.Key, string.Join(" + ", g.Select(l => l.Placa.Name).Distinct()), string.Join(", ", g.Select(l => l.Subrede.Endereco)),
                g.All(l => l.Placa.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)))];

    private static bool Virtual(NetworkInterface n) => Virtuais.Any(v => (n.Name + " " + n.Description).Contains(v, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<(NetworkInterface Placa, Subrede Subrede)> Ligadas() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a.Address))
                .Select(a => (n, new Subrede(a.Address, a.IPv4Mask))));

    /// <summary>Endereço de uma VPN para os tablets fora do restaurante: Tailscale (100.64.0.0/10) ou a placa da Radmin VPN.</summary>
    public static bool Vpn((Subrede Subrede, bool Virtual, bool Radmin) placa) => RedeLocal.Vpn(placa.Subrede.Endereco) || placa.Radmin;
}
