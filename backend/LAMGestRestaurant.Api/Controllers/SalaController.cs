using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

[ApiController]
[Route("api/zonas")]
public class ZonasController(ServicoSala servico) : ControllerBase
{
    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.MesasVer, Permissoes.MesasGerir, Permissoes.PosUsar)]
    public Task<IReadOnlyList<ZonaDto>> Listar([FromServices] IAparelhoActual aparelho, bool incluirInactivas = false, int? terminalId = null, CancellationToken ct = default) =>
        // Num tablet (fora da gestão): as zonas próprias do aparelho ou, sem elas, as do posto a que está ligado.
        incluirInactivas || aparelho.Aparelho is not { } a
            ? servico.ListarZonasAsync(incluirInactivas, ct, terminalId)
            : servico.ListarZonasAsync(false, ct, terminalId ?? a.TerminalId, a.Zonas);

    [HttpPost]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<ActionResult<ZonaDto>> Criar(GuardarZona dados)
    {
        var criada = await servico.CriarZonaAsync(dados);
        return Created($"api/zonas/{criada.Id}", criada);
    }

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<ZonaDto> Editar(int id, GuardarZona dados) => servico.EditarZonaAsync(id, dados);

    /// <summary>Plantas das zonas activas: quadrícula, fundo e elementos (paredes, balcão, portas...).</summary>
    [HttpGet("plantas")]
    [ExigeAlgumaPermissao(Permissoes.MesasVer, Permissoes.MesasGerir, Permissoes.PosUsar)]
    public Task<IReadOnlyList<PlantaZonaDto>> Plantas(CancellationToken ct) => servico.ListarPlantasAsync(ct);

    /// <summary>Grava a planta da sala da zona (quadrícula, fundo, elementos e posição das mesas).</summary>
    [HttpPut("{id:int}/planta")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<ZonaDto> GuardarPlanta(int id, GuardarPlanta dados) => servico.GuardarPlantaAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<IActionResult> DefinirActiva(int id, AlterarActivo dados)
    {
        await servico.DefinirZonaActivaAsync(id, dados.Activo);
        return NoContent();
    }

    /// <summary>Apaga a zona (sem mesas); se já foi usada, fica retirada só para o histórico.</summary>
    [HttpDelete("{id:int}")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<ResultadoApagar> Apagar(int id) => new(await servico.ApagarZonaAsync(id));
}

[ApiController]
[Route("api/mesas")]
public class MesasController(ServicoSala servico) : ControllerBase
{
    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.MesasVer, Permissoes.MesasGerir, Permissoes.PosUsar)]
    public Task<IReadOnlyList<MesaDto>> Listar([FromServices] IAparelhoActual aparelho, int? zonaId, bool incluirInactivas = false, int? terminalId = null, CancellationToken ct = default) =>
        incluirInactivas || aparelho.Aparelho is not { } a
            ? servico.ListarMesasAsync(zonaId, incluirInactivas, ct, terminalId)
            : servico.ListarMesasAsync(zonaId, false, ct, terminalId ?? a.TerminalId, a.Zonas);

    [HttpGet("{id:int}")]
    [ExigeAlgumaPermissao(Permissoes.MesasVer, Permissoes.MesasGerir, Permissoes.PosUsar)]
    public Task<MesaDto> Obter(int id) => servico.ObterMesaAsync(id);

    [HttpPost]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<ActionResult<MesaDto>> Criar(GuardarMesa dados)
    {
        var criada = await servico.CriarMesaAsync(dados);
        return CreatedAtAction(nameof(Obter), new { id = criada.Id }, criada);
    }

    /// <summary>Prefixo e número seguinte para criar mesas em série na zona.</summary>
    [HttpGet("serie/sugestao")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<SugestaoSerieMesas> SugerirSerie(int zonaId, string? prefixo = null, bool indicado = false, CancellationToken ct = default) =>
        // Um prefixo vazio chega como null: «indicado» distingue «só números» de «usar o da zona».
        servico.SugerirSerieAsync(zonaId, indicado ? prefixo ?? string.Empty : prefixo, ct);

    /// <summary>Cria várias mesas de uma vez (prefixo + número), tudo ou nada.</summary>
    [HttpPost("serie")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<ActionResult<IReadOnlyList<MesaDto>>> CriarSerie(CriarMesasSerie dados) =>
        StatusCode(StatusCodes.Status201Created, await servico.CriarMesasSerieAsync(dados));

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<MesaDto> Editar(int id, GuardarMesa dados) => servico.EditarMesaAsync(id, dados);

    [HttpPost("{id:int}/estado")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<MesaDto> AlterarEstado(int id, AlterarEstadoMesa dados) => servico.AlterarEstadoAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public Task<MesaDto> DefinirActiva(int id, AlterarActivo dados) => servico.DefinirMesaActivaAsync(id, dados.Activo, dados.RowVersion);

    /// <summary>Apaga a mesa; se já teve pedidos ou reservas, fica retirada só para o histórico. A versão vai no corpo, como nas outras alterações.</summary>
    [HttpPost("{id:int}/apagar")]
    [ExigePermissao(Permissoes.MesasGerir)]
    public async Task<ResultadoApagar> Apagar(int id, ApagarMesa dados) => new(await servico.ApagarMesaAsync(id, dados.RowVersion));
}
