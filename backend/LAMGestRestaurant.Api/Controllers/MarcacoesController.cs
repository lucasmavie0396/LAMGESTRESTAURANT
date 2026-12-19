using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Agenda;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Agenda de marcações do salão ou spa (zonas de serviços).</summary>
[ApiController]
[Route("api/marcacoes")]
public class MarcacoesController(ServicoMarcacoes marcacoes) : ControllerBase
{
    [HttpGet]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<IReadOnlyList<MarcacaoAgendaDto>> Listar(DateOnly desde, DateOnly ate, string? pesquisa, int? profissionalId, CancellationToken ct) =>
        marcacoes.ListarAsync(desde, ate, pesquisa, profissionalId, ct);

    [HttpGet("{id:int}")]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<MarcacaoAgendaDto> Obter(int id) => marcacoes.ObterAsync(id);

    /// <summary>Histórico de marcações do cliente (ficha do cliente).</summary>
    [HttpGet("cliente/{clienteId:int}")]
    [ExigeAlgumaPermissao(Permissoes.MarcacoesGerir, Permissoes.ClientesVer)]
    public Task<IReadOnlyList<MarcacaoAgendaDto>> DoCliente(int clienteId, CancellationToken ct) => marcacoes.DoClienteAsync(clienteId, ct);

    /// <summary>Cria a marcação. Reenvios com o mesmo Idempotency-Key devolvem a já criada (200).</summary>
    [HttpPost]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public async Task<ActionResult<MarcacaoAgendaDto>> Criar(GuardarMarcacao dados, [FromHeader(Name = "Idempotency-Key")] string? chave)
    {
        var (marcacao, criada) = await marcacoes.CriarAsync(dados, chave);
        return criada ? CreatedAtAction(nameof(Obter), new { id = marcacao.Id }, marcacao) : Ok(marcacao);
    }

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<MarcacaoAgendaDto> Editar(int id, GuardarMarcacao dados) => marcacoes.EditarAsync(id, dados);

    [HttpPost("{id:int}/estado")]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<MarcacaoAgendaDto> Estado(int id, AlterarEstadoMarcacao dados) => marcacoes.AlterarEstadoAsync(id, dados);

    /// <summary>O cliente chegou: abre a conta no POS com os serviços (exige também usar o POS). Repetir devolve a mesma conta.</summary>
    [HttpPost("{id:int}/conta")]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<MarcacaoAgendaDto> AbrirConta(int id, AbrirContaMarcacao dados) => marcacoes.AbrirContaAsync(id, dados);

    /// <summary>Horas livres de um dia para os serviços escolhidos.</summary>
    [HttpPost("vagas")]
    [ExigePermissao(Permissoes.MarcacoesGerir)]
    public Task<IReadOnlyList<VagaDto>> Vagas(ProcurarVagas dados) => marcacoes.VagasAsync(dados);
}

/// <summary>Preparação da agenda: lugares, serviços, profissionais e ausências.</summary>
[ApiController]
[Route("api/agenda")]
public class AgendaController(ServicoPreparacaoAgenda agenda) : ControllerBase
{
    [HttpGet("lugares")]
    [ExigeAlgumaPermissao(Permissoes.MarcacoesGerir, Permissoes.MarcacoesPreparar)]
    public Task<IReadOnlyList<LugarAgendaDto>> Lugares(CancellationToken ct) => agenda.LugaresAsync(ct);

    [HttpGet("servicos")]
    [ExigeAlgumaPermissao(Permissoes.MarcacoesGerir, Permissoes.MarcacoesPreparar)]
    public Task<IReadOnlyList<ServicoAgendaDto>> Servicos(bool incluirInactivos = false, CancellationToken ct = default) => agenda.ServicosAsync(incluirInactivos, ct);

    [HttpPut("servicos")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public Task<ServicoAgendaDto> GuardarServico(GuardarServicoAgenda dados) => agenda.GuardarServicoAsync(dados);

    [HttpPost("servicos/{id:int}/retirar")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public async Task<IActionResult> RetirarServico(int id)
    {
        await agenda.RetirarServicoAsync(id);
        return NoContent();
    }

    [HttpGet("profissionais")]
    [ExigeAlgumaPermissao(Permissoes.MarcacoesGerir, Permissoes.MarcacoesPreparar)]
    public Task<IReadOnlyList<ProfissionalDto>> Profissionais(bool incluirInactivos = false, CancellationToken ct = default) =>
        agenda.ProfissionaisAsync(incluirInactivos, ct);

    [HttpGet("funcionarios")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public Task<IReadOnlyList<Opcao>> Funcionarios(CancellationToken ct) => agenda.FuncionariosAsync(ct);

    [HttpPost("profissionais")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public Task<ProfissionalDto> CriarProfissional(GuardarProfissional dados) => agenda.GuardarProfissionalAsync(null, dados);

    [HttpPut("profissionais/{id:int}")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public Task<ProfissionalDto> EditarProfissional(int id, GuardarProfissional dados) => agenda.GuardarProfissionalAsync(id, dados);

    [HttpPost("profissionais/{id:int}/activo")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public async Task<IActionResult> ProfissionalActivo(int id, AlterarActivo dados)
    {
        await agenda.DefinirProfissionalActivoAsync(id, dados.Activo);
        return NoContent();
    }

    [HttpGet("ausencias")]
    [ExigeAlgumaPermissao(Permissoes.MarcacoesGerir, Permissoes.MarcacoesPreparar)]
    public Task<IReadOnlyList<BloqueioAgendaDto>> Ausencias(DateOnly desde, DateOnly ate, CancellationToken ct) => agenda.BloqueiosAsync(desde, ate, ct);

    [HttpPost("ausencias")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public Task<BloqueioAgendaDto> Ausentar(NovoBloqueioAgenda dados) => agenda.BloquearAsync(dados);

    [HttpPost("ausencias/{id:int}/anular")]
    [ExigePermissao(Permissoes.MarcacoesPreparar)]
    public async Task<IActionResult> AnularAusencia(int id)
    {
        await agenda.AnularBloqueioAsync(id);
        return NoContent();
    }
}
