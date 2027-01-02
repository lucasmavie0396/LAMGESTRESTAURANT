using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

[ApiController]
[Route("api/terminais")]
public class TerminaisController(ServicoCaixa servico) : ControllerBase
{
    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas, Permissoes.ConfiguracoesGerir, Permissoes.MesasGerir, Permissoes.ProdutosGerir, Permissoes.UtilizadoresGerir)] // produtos: postos das categorias; utilizadores: postos de cada um
    public Task<IReadOnlyList<TerminalDto>> Listar(bool incluirInactivos = false, CancellationToken ct = default) =>
        servico.ListarTerminaisAsync(incluirInactivos, ct);

    [HttpPost]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<ActionResult<TerminalDto>> Criar(GuardarTerminal dados)
    {
        var criado = await servico.CriarTerminalAsync(dados);
        return Created($"api/terminais/{criado.Id}", criado);
    }

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<TerminalDto> Editar(int id, GuardarTerminal dados) => servico.EditarTerminalAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<IActionResult> DefinirActivo(int id, AlterarActivo dados)
    {
        await servico.DefinirTerminalActivoAsync(id, dados.Activo);
        return NoContent();
    }

    /// <summary>Sinal do navegador deste posto (a cada minuto, enquanto o sistema está aberto): serve para o ver «online».</summary>
    [HttpPost("{id:int}/presenca")]
    [Authorize]
    public async Task<IActionResult> Presenca(int id, [FromServices] ServicoPostos postos, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        return Ok(await postos.PresencaAsync(id, ip is { IsIPv4MappedToIPv6: true } ? ip.MapToIPv4().ToString() : ip?.ToString(), ct));
    }

    /// <summary>Retira a chave do agente de impressão (ex.: computador do posto substituído ou roubado).</summary>
    [HttpDelete("{id:int}/agente")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<IActionResult> RevogarAgente(int id, [FromServices] ServicoAgentes agentes, CancellationToken ct)
    {
        await agentes.RevogarAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Consulta pública de um posto pelo número: usada pelo instalador dos postos e pelo atalho (?posto=N).</summary>
[ApiController]
[Route("api/postos")]
public class PostosController(ServicoCaixa servico) : ControllerBase
{
    [HttpGet("{numero:int}")]
    [AllowAnonymous]
    public Task<PostoPublico> Obter(int numero, CancellationToken ct) => servico.ObterPostoAsync(numero, ct);

    /// <summary>
    /// Regista o agente de impressão do posto (instalador, com a sessão de um administrador) e devolve a chave do agente.
    /// Registar de novo substitui a chave (a anterior deixa de valer).
    /// </summary>
    [HttpPost("{numero:int}/agente")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<AgenteRegistado> RegistarAgente(int numero, [FromServices] ServicoAgentes agentes, CancellationToken ct) =>
        agentes.RegistarAsync(numero, ct);
}

[ApiController]
[Route("api/caixa")]
public class CaixaController(ServicoCaixa servico) : ControllerBase
{
    [HttpGet("metodos-pagamento")]
    public Task<IReadOnlyList<MetodoPagamentoDto>> Metodos(CancellationToken ct) => servico.ListarMetodosAsync(ct);

    /// <summary>Botão «Abrir gaveta» do POS: abre a gaveta da impressora de pagamentos do terminal (fica na auditoria).</summary>
    [HttpPost("gaveta")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.PagamentosRegistar)]
    public async Task<IActionResult> AbrirGaveta(AbrirGavetaTerminal dados, [FromServices] ServicoImpressao impressao, [FromServices] IFilaImpressao fila,
        [FromServices] IAuditoria auditoria, [FromServices] IAppDbContext db, CancellationToken ct)
    {
        var impressora = await impressao.ImpressoraCaixaAsync(dados.TerminalId, ct);
        if (impressora is null || !impressora.AbrirGaveta || impressora.Modo != ModoImpressora.Directo)
            throw new RegraNegocioException("Este terminal não tem impressora de pagamentos com gaveta (Configurações → Impressoras → «Abrir a gaveta»).");
        auditoria.Registar("caixa.abrir-gaveta", "Terminal", dados.TerminalId, new { Impressora = impressora.Nome });
        await db.SaveChangesAsync(ct);
        fila.Enfileirar(new Application.Impressao.AbrirGaveta(dados.TerminalId));
        return Accepted(new { impressora = impressora.Nome });
    }

    [HttpPost("sessoes")]
    [ExigePermissao(Permissoes.CaixaOperar)]
    public async Task<ActionResult<SessaoCaixaDto>> Abrir(AbrirCaixa dados)
    {
        var sessao = await servico.AbrirAsync(dados);
        return CreatedAtAction(nameof(Obter), new { id = sessao.Id }, sessao);
    }

    /// <summary>Sessão aberta no terminal (204 se não houver).</summary>
    [HttpGet("terminais/{terminalId:int}/sessao-aberta")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas, Permissoes.PagamentosRegistar)]
    public async Task<ActionResult<SessaoCaixaDto>> SessaoAberta(int terminalId)
    {
        var sessao = await servico.ObterAbertaDoTerminalAsync(terminalId);
        return sessao is null ? NoContent() : Ok(sessao);
    }

    /// <summary>Sessões de caixa. «desde» e «ate» (dias comerciais, inclusive) filtram pela abertura; sem eles vêm todas.</summary>
    [HttpGet("sessoes")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas)]
    public Task<Pagina<SessaoCaixaResumo>> Listar(
        DateOnly? desde, DateOnly? ate, int? terminalId, EstadoSessaoCaixa? estado, int pagina = 1, int tamanho = 25, CancellationToken ct = default) =>
        servico.ListarSessoesAsync(new FiltroSessoes(desde, ate, terminalId, estado, pagina, tamanho), ct);

    [HttpGet("sessoes/{id:int}")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas)]
    public Task<SessaoCaixaDto> Obter(int id) => servico.ObterAsync(id);

    [HttpPost("sessoes/{id:int}/movimentos")]
    [ExigePermissao(Permissoes.CaixaMovimentos)]
    public Task<SessaoCaixaDto> Movimento(int id, RegistarMovimentoCaixa dados) => servico.RegistarMovimentoAsync(id, dados);

    [HttpPost("sessoes/{id:int}/fechar")]
    [ExigePermissao(Permissoes.CaixaOperar)]
    public Task<SessaoCaixaDto> Fechar(int id, FecharCaixa dados) => servico.FecharAsync(id, dados);
}
public record AbrirGavetaTerminal(int? TerminalId);

/// <summary>
/// Dia de operação (menu Caixa): «Abrir Dia» liberta a abertura dos caixas; «Fechar Dia» fecha o dia com o resumo de todos os caixas.
/// O estado consulta-se por quem opera ou consulta caixas; abrir e fechar exigem caixa.dia.
/// </summary>
[ApiController]
[Route("api/caixa/dias")]
public class DiasController(ServicoDia servico) : ControllerBase
{
    [HttpGet("estado")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas, Permissoes.CaixaDia)]
    public Task<EstadoDiaDto> Estado(CancellationToken ct) => servico.EstadoAsync(ct);

    /// <summary>Se o posto pode vender agora (dia comercial em curso): o ecrã de venda e os tablets mostram a razão do bloqueio.</summary>
    [HttpGet("venda")]
    [Authorize]
    public Task<EstadoVendaDia> Venda(int? terminalId, [FromServices] IAparelhoActual aparelho, CancellationToken ct) =>
        servico.VendaAsync(terminalId ?? aparelho.Aparelho?.TerminalId, ct);

    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.CaixaDia, Permissoes.CaixaVerTodas)]
    public Task<Pagina<DiaOperacaoDto>> Listar(DateOnly? desde, DateOnly? ate, int pagina = 1, int tamanho = 20, CancellationToken ct = default) =>
        servico.ListarAsync(desde, ate, pagina, tamanho, ct);

    [HttpPost]
    [ExigePermissao(Permissoes.CaixaDia)]
    public async Task<ActionResult<DiaOperacaoDto>> Abrir(AbrirDia dados)
    {
        var dia = await servico.AbrirAsync(dados);
        return CreatedAtAction(nameof(Resumo), new { id = dia.Id }, dia);
    }

    /// <summary>Resumo do dia: o gravado no fecho ou, com o dia aberto, o ponto de situação calculado agora.</summary>
    [HttpGet("{id:int}/resumo")]
    [ExigeAlgumaPermissao(Permissoes.CaixaDia, Permissoes.CaixaVerTodas)]
    public Task<ResumoDia> Resumo(int id, CancellationToken ct) => servico.ResumoAsync(id, ct);

    [HttpPost("{id:int}/fechar")]
    [ExigePermissao(Permissoes.CaixaDia)]
    public Task<ResumoDia> Fechar(int id, FecharDia dados) => servico.FecharAsync(id, dados);

    /// <summary>Anula um dia aberto por engano (sem caixas): deixa de ocupar a data e de impedir as datas seguintes.</summary>
    [HttpPost("{id:int}/anular")]
    [ExigePermissao(Permissoes.CaixaDiaAnular)]
    public Task<DiaOperacaoDto> Anular(int id, AnularDia dados) => servico.AnularAsync(id, dados);

    /// <summary>Fecha o caixa esquecido aberto desde um dia anterior e cria esse dia, já fechado (com número e resumo).</summary>
    [HttpPost("atraso")]
    [ExigePermissao(Permissoes.CaixaDia)]
    public Task<ResumoDia> FecharEmAtraso(FecharDiaEmAtraso dados) => servico.FecharEmAtrasoAsync(dados);

    /// <summary>Reabre o último dia fechado (por engano): o fecho anterior fica guardado. Por omissão só o Administrador.</summary>
    [HttpPost("{id:int}/reabrir")]
    [ExigePermissao(Permissoes.CaixaDiaReabrir)]
    public Task<DiaOperacaoDto> Reabrir(int id, ReabrirDia dados) => servico.ReabrirAsync(id, dados);
}
