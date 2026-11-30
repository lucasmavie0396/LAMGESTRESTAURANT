using System.Text;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace LAMGestRestaurant.Api.Controllers;

public record AnularJustificacao(int FuncionarioId, DateOnly Data, [System.ComponentModel.DataAnnotations.Required] string Motivo);

/// <summary>Assiduidade: estado de hoje, folha de ponto, marcações, horários, justificações e leitores de impressão digital.</summary>
[ApiController]
[Route("api/assiduidade")]
public class AssiduidadeController(ServicoAssiduidade assiduidade) : ControllerBase
{
    public const long BytesMaximos = 20 * 1024 * 1024;

    [HttpGet("hoje")]
    [ExigePermissao(Permissoes.AssiduidadeVer)]
    public Task<IReadOnlyList<EstadoHoje>> Hoje(CancellationToken ct) => assiduidade.HojeAsync(ct);

    [HttpGet("folha")]
    [ExigePermissao(Permissoes.AssiduidadeVer)]
    public Task<FolhaPonto> Folha(DateOnly desde, DateOnly ate, int? funcionarioId, CancellationToken ct) => assiduidade.FolhaAsync(desde, ate, funcionarioId, ct);

    [HttpGet("marcacoes")]
    [ExigePermissao(Permissoes.AssiduidadeVer)]
    public Task<IReadOnlyList<MarcacaoDto>> Marcacoes(DateOnly desde, DateOnly ate, int? funcionarioId, CancellationToken ct) =>
        assiduidade.MarcacoesAsync(desde, ate, funcionarioId, ct);

    [HttpPost("marcacoes")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    public Task<MarcacaoDto> Marcar(NovaMarcacao dados) => assiduidade.MarcarManualAsync(dados);

    [HttpPost("marcacoes/{id:int}/anular")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    public async Task<IActionResult> Anular(int id, AnularMarcacao dados)
    {
        await assiduidade.AnularMarcacaoAsync(id, dados);
        return NoContent();
    }

    /// <summary>Marcações exportadas do leitor (USB): CSV, TXT ou attlog.dat.</summary>
    [HttpPost("importar")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    [RequestSizeLimit(BytesMaximos + 64 * 1024)]
    public async Task<ResultadoImportacaoMarcacoes> Importar(IFormFile ficheiro, CancellationToken ct)
    {
        if (ficheiro.Length is 0 or > BytesMaximos)
            throw new RegraNegocioException("Escolha um ficheiro de marcações (até 20 MB).");
        await using var s = ficheiro.OpenReadStream();
        return await assiduidade.ImportarAsync(s, ct);
    }

    [HttpGet("horarios")]
    [ExigePermissao(Permissoes.AssiduidadeVer)]
    public Task<IReadOnlyList<HorarioDto>> Horarios(CancellationToken ct) => assiduidade.HorariosAsync(ct);

    [HttpPut("horarios/{funcionarioId:int}")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    public Task<HorarioDto> GuardarHorario(int funcionarioId, GuardarHorario dados) => assiduidade.GuardarHorarioAsync(funcionarioId, dados);

    [HttpPost("justificacoes")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    public async Task<IActionResult> Justificar(NovaJustificacao dados) => Ok(new { dias = await assiduidade.JustificarAsync(dados) });

    [HttpPost("justificacoes/anular")]
    [ExigePermissao(Permissoes.AssiduidadeCorrigir)]
    public async Task<IActionResult> AnularJustificacao(AnularJustificacao dados)
    {
        await assiduidade.AnularJustificacoesAsync(dados.FuncionarioId, dados.Data, new AnularMarcacao(dados.Motivo));
        return NoContent();
    }

    [HttpGet("leitores")]
    [ExigeAlgumaPermissao(Permissoes.AssiduidadeVer, Permissoes.ConfiguracoesGerir)]
    public Task<IReadOnlyList<LeitorAssiduidadeDto>> Leitores(CancellationToken ct) => assiduidade.LeitoresAsync(ct);

    [HttpPut("leitores/{id:int}")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<LeitorAssiduidadeDto> AlterarLeitor(int id, AlterarLeitor dados) => assiduidade.AlterarLeitorAsync(id, dados);

    /// <summary>Leitor pela rede: o servidor liga-se ao IP do leitor (ZKTeco, TCP 4370) e lê as marcações de x em x minutos.</summary>
    [HttpPost("leitores/rede")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<LeitorAssiduidadeDto> CriarLeitorRede(GuardarLeitorRede dados, CancellationToken ct) => assiduidade.CriarLeitorRedeAsync(dados, ct);

    [HttpPut("leitores/{id:int}/rede")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<LeitorAssiduidadeDto> EditarLeitorRede(int id, GuardarLeitorRede dados, CancellationToken ct) => assiduidade.EditarLeitorRedeAsync(id, dados, ct);

    [HttpPost("leitores/{id:int}/testar")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<TesteLeitorRede> TestarLeitor(int id, CancellationToken ct) => assiduidade.TestarLeitorRedeAsync(id, ct);

    [HttpPost("leitores/{id:int}/acertar-hora")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<LeitorAssiduidadeDto> AcertarHora(int id, CancellationToken ct) => assiduidade.AcertarHoraLeitorAsync(id, ct);

    [HttpPost("leitores/{id:int}/ler")]
    [ExigeAlgumaPermissao(Permissoes.AssiduidadeCorrigir, Permissoes.ConfiguracoesGerir)]
    public Task<LeituraLeitorRede> LerLeitor(int id, CancellationToken ct) => assiduidade.LerLeitorRedeAsync(id, ct);
}

/// <summary>
/// Protocolo ADMS («Cloud Server» / Push) dos leitores ZKTeco: o leitor pede as opções, envia as marcações (tabela ATTLOG) e
/// pergunta por comandos. Em HTTP, sem sessão (o leitor não a tem); só contam as marcações de leitores activados nas
/// configurações. As outras tabelas (fotografias, utilizadores) são aceites e ignoradas: a impressão digital fica no leitor.
/// </summary>
[ApiController]
[Route("iclock")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class IclockController(ServicoAssiduidade assiduidade, ConfiguracoesSistema config) : ControllerBase
{
    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("cdata")]
    public async Task<IActionResult> Opcoes([FromQuery(Name = "SN")] string? sn)
    {
        if (string.IsNullOrWhiteSpace(sn)) return Texto("ERROR");
        await assiduidade.ContactoAsync(sn, Ip);
        var fuso = await config.FusoAsync();
        var horas = (int)fuso.GetUtcOffset(DateTime.UtcNow).TotalHours;
        return Texto($"GET OPTION FROM: {sn}\nATTLOGStamp=None\nOPERLOGStamp=9999\nATTPHOTOStamp=None\nErrorDelay=30\nDelay=10\n" +
                     $"TransTimes=00:00;14:05\nTransInterval=1\nTransFlag=TransData AttLog\nTimeZone={horas}\nRealtime=1\nEncrypt=None\n");
    }

    [HttpPost("cdata")]
    public async Task<IActionResult> Dados([FromQuery(Name = "SN")] string? sn, [FromQuery] string? table)
    {
        if (string.IsNullOrWhiteSpace(sn)) return Texto("ERROR");
        using var leitor = new StreamReader(Request.Body, Encoding.UTF8);
        var corpo = await leitor.ReadToEndAsync();
        if (!string.Equals(table, "ATTLOG", StringComparison.OrdinalIgnoreCase))
        {
            await assiduidade.ContactoAsync(sn, Ip);
            return Texto("OK");
        }
        var n = await assiduidade.RegistarDoLeitorAsync(sn, Ip, corpo);
        return Texto($"OK: {n}");
    }

    [HttpGet("getrequest")]
    public async Task<IActionResult> Comandos([FromQuery(Name = "SN")] string? sn)
    {
        if (!string.IsNullOrWhiteSpace(sn)) await assiduidade.ContactoAsync(sn, Ip);
        return Texto("OK");
    }

    [HttpPost("devicecmd")]
    public IActionResult ResultadoComando() => Texto("OK");

    private ContentResult Texto(string t) => Content(t, "text/plain", Encoding.ASCII);
}
