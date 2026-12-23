using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Despesas;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Api.Controllers;

[ApiController]
[Route("api/clientes")]
public class ClientesController(ServicoClientes clientes) : ControllerBase
{
    /// <summary>Pesquisa também disponível no POS (para associar o cliente ao pedido).</summary>
    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.ClientesVer, Permissoes.PosUsar, Permissoes.ReservasGerir, Permissoes.MarcacoesGerir)]
    public Task<Pagina<ClienteDto>> Listar(string? pesquisa, bool? activo, int pagina = 1, int tamanho = 25, CancellationToken ct = default) =>
        clientes.ListarAsync(pesquisa, activo, pagina, tamanho, ct);

    [HttpGet("{id:int}")]
    [ExigeAlgumaPermissao(Permissoes.ClientesVer, Permissoes.PosUsar)]
    public Task<ClienteDto> Obter(int id) => clientes.ObterAsync(id);

    [HttpPost]
    [ExigePermissao(Permissoes.ClientesGerir)]
    public Task<ClienteDto> Criar(GuardarCliente dados) => clientes.CriarAsync(dados);

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.ClientesGerir)]
    public Task<ClienteDto> Editar(int id, GuardarCliente dados) => clientes.EditarAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.ClientesGerir)]
    public async Task<IActionResult> Activo(int id, AlterarActivo dados)
    {
        await clientes.DefinirActivoAsync(id, dados.Activo);
        return NoContent();
    }

    [HttpGet("{id:int}/notas-saude")]
    [ExigePermissao(Permissoes.ClientesNotasSaude)]
    public Task<NotasSaudeDto> NotasSaude(int id) => clientes.NotasSaudeAsync(id);

    [HttpPut("{id:int}/notas-saude")]
    [ExigePermissao(Permissoes.ClientesNotasSaude)]
    public Task<NotasSaudeDto> GuardarNotasSaude(int id, GuardarNotasSaude dados) => clientes.GuardarNotasSaudeAsync(id, dados);

    [HttpGet("{id:int}/pedidos")]
    [ExigePermissao(Permissoes.ClientesVer)]
    public Task<IReadOnlyList<PedidoCliente>> Pedidos(int id, CancellationToken ct) => clientes.PedidosAsync(id, ct);

    [HttpGet("{id:int}/pontos")]
    [ExigePermissao(Permissoes.ClientesVer)]
    public Task<IReadOnlyList<MovimentoPontosDto>> Pontos(int id, CancellationToken ct) => clientes.PontosAsync(id, ct);

    [HttpPost("{id:int}/pontos")]
    [ExigePermissao(Permissoes.ClientesGerir)]
    public Task<ClienteDto> AjustarPontos(int id, AjustarPontos dados) => clientes.AjustarPontosAsync(id, dados);
}

[ApiController]
[Route("api/reservas")]
[ExigePermissao(Permissoes.ReservasGerir)]
public class ReservasController(ServicoReservas reservas, ServicoSinais sinais, IFilaImpressao fila, IAppDbContext db) : ControllerBase
{
    private const string CabecalhoIdempotencia = "Idempotency-Key";

    [HttpGet]
    public Task<IReadOnlyList<ReservaDto>> Listar(DateOnly desde, DateOnly ate, EstadoReserva? estado, string? pesquisa, CancellationToken ct) =>
        reservas.ListarAsync(desde, ate, estado, pesquisa, ct);

    /// <summary>Regista a reserva; com sinal, recebe-o no caixa aberto do operador na mesma transacção (Idempotency-Key obrigatório).</summary>
    [HttpPost]
    public async Task<ReservaDto> Criar(GuardarReserva dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (reserva, criada) = await reservas.CriarAsync(dados, chave);
        if (criada && dados.Sinal is not null) await GavetaAsync(reserva.Id);
        return reserva;
    }

    [HttpPut("{id:int}")]
    public Task<ReservaDto> Editar(int id, GuardarReserva dados) => reservas.EditarAsync(id, dados);

    [HttpPost("{id:int}/estado")]
    public async Task<ReservaDto> Estado(int id, AlterarEstadoReserva dados)
    {
        var reserva = await reservas.AlterarEstadoAsync(id, dados);
        if (dados.Sinal?.Destino == DestinoSinal.Devolver) await GavetaAsync(id);
        return reserva;
    }

    [HttpGet("{id:int}/sinais")]
    public Task<IReadOnlyList<MovimentoSinalDto>> Sinais(int id, CancellationToken ct) => sinais.MovimentosAsync(id, ct);

    /// <summary>Recebe (mais) um sinal numa reserva já registada. Reenvios com o mesmo Idempotency-Key não duplicam.</summary>
    [HttpPost("{id:int}/sinais")]
    public async Task<ReservaDto> Receber(int id, ReceberSinal dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        if (await sinais.ReceberAsync(id, dados, chave)) await GavetaAsync(id);
        return await reservas.ObterAsync(id);
    }

    /// <summary>Devolve ou retém o sinal que sobrou, sem mudar o estado da reserva.</summary>
    [HttpPost("{id:int}/sinais/acerto")]
    [ExigePermissao(Permissoes.PagamentosAnular)]
    public async Task<ReservaDto> Acertar(int id, AcertarSinal dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        if (await sinais.AcertarAsync(id, dados, chave) && dados.Destino == DestinoSinal.Devolver) await GavetaAsync(id);
        return await reservas.ObterAsync(id);
    }

    /// <summary>
    /// Recibo (com sinal) ou comprovativo da reserva, na impressora e no papel escolhidos em Configurações → Documentos e POS.
    /// Sem impressora no servidor, devolve o documento para o posto o imprimir nesse papel.
    /// </summary>
    [HttpPost("{id:int}/recibo")]
    public async Task<IActionResult> Recibo(int id, ImprimirReciboNoTerminal dados, [FromServices] ServicoImpressao impressao, CancellationToken ct)
    {
        var (documento, terminal) = await sinais.ReciboAsync(id, ct);
        var (impressora, papel) = await impressao.DestinoAsync(Domain.Sistema.ChavesConfiguracao.CopiasReserva, dados.TerminalId ?? terminal, ct: ct);
        if (dados.SemImpressora) impressora = null;
        if (impressora is not null)
            fila.Enfileirar(new ImprimirDocumento(impressora.Id, documento, Domain.Sistema.ChavesConfiguracao.CopiasReserva, papel));
        return Ok(new { impressora = impressora?.Nome, pdf = impressora?.Modo == ModoImpressora.Pdf, larguraPapelMm = papel, documento });
    }

    /// <summary>Entrou ou saiu dinheiro do sinal: abre a gaveta do caixa onde foi.</summary>
    private async Task GavetaAsync(int reservaId)
    {
        var sessao = await db.MovimentosSinal.AsNoTracking().Where(m => m.ReservaId == reservaId && m.MovimentoCaixaId != null)
            .OrderByDescending(m => m.Id).Select(m => m.SessaoCaixaId).FirstOrDefaultAsync();
        if (sessao is int s) fila.Enfileirar(new AbrirGaveta(null, s));
    }
}

/// <summary>Reservas com sinal por usar, para descontar na conta (POS). À parte: quem recebe pagamentos pode não gerir reservas.</summary>
[ApiController]
[Route("api/sinais-reservas")]
[ExigeAlgumaPermissao(Permissoes.ReservasGerir, Permissoes.PagamentosRegistar)]
public class SinaisReservasController(ServicoSinais sinais) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ReservaComSinal>> ComSinal(CancellationToken ct) => sinais.ComSinalAsync(ct);
}

[ApiController]
[Route("api/despesas")]
public class DespesasController(ServicoDespesas despesas) : ControllerBase
{
    [HttpGet("categorias")]
    [ExigeAlgumaPermissao(Permissoes.DespesasRegistar, Permissoes.RelatoriosFinanceiros)]
    public Task<IReadOnlyList<CategoriaDespesaDto>> Categorias(CancellationToken ct) => despesas.CategoriasAsync(ct);

    [HttpPost("categorias")]
    [ExigePermissao(Permissoes.DespesasAnular)]
    public Task<CategoriaDespesaDto> CriarCategoria(GuardarCategoriaDespesa dados) => despesas.GuardarCategoriaAsync(null, dados);

    [HttpPut("categorias/{id:int}")]
    [ExigePermissao(Permissoes.DespesasAnular)]
    public Task<CategoriaDespesaDto> EditarCategoria(int id, GuardarCategoriaDespesa dados) => despesas.GuardarCategoriaAsync(id, dados);

    [HttpPost("categorias/{id:int}/activo")]
    [ExigePermissao(Permissoes.DespesasAnular)]
    public async Task<IActionResult> CategoriaActiva(int id, AlterarActivo dados)
    {
        await despesas.DefinirCategoriaActivaAsync(id, dados.Activo);
        return NoContent();
    }

    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.DespesasRegistar, Permissoes.RelatoriosFinanceiros)]
    public Task<Pagina<DespesaDto>> Listar(DateOnly desde, DateOnly ate, int? categoriaId, EstadoDespesa? estado, int pagina = 1, int tamanho = 50, CancellationToken ct = default) =>
        despesas.ListarAsync(desde, ate, categoriaId, estado, pagina, tamanho, ct);

    [HttpPost]
    [ExigePermissao(Permissoes.DespesasRegistar)]
    public Task<DespesaDto> Registar(NovaDespesa dados) => despesas.RegistarAsync(dados);

    [HttpPost("{id:int}/anular")]
    [ExigePermissao(Permissoes.DespesasAnular)]
    public Task<DespesaDto> Anular(int id, AnularComMotivo dados) => despesas.AnularAsync(id, dados.Motivo, dados.RowVersion);

    [HttpGet("resumo")]
    [ExigeAlgumaPermissao(Permissoes.DespesasRegistar, Permissoes.RelatoriosFinanceiros)]
    public Task<ResumoDespesas> Resumo(DateOnly desde, DateOnly ate, CancellationToken ct) => despesas.ResumoAsync(desde, ate, ct);
}

[ApiController]
[Route("api/funcionarios")]
public class FuncionariosController(ServicoFuncionarios funcionarios) : ControllerBase
{
    [HttpGet]
    [ExigePermissao(Permissoes.FuncionariosVer)]
    public Task<IReadOnlyList<FuncionarioDto>> Listar(bool incluirInactivos = false, CancellationToken ct = default) =>
        funcionarios.ListarAsync(incluirInactivos, ct);

    /// <summary>Nomes por função (ex.: Garcom, Estafeta) para escolher no POS/Delivery, sem dados pessoais.</summary>
    [HttpGet("por-funcao/{funcao}")]
    [ExigeAlgumaPermissao(Permissoes.PosUsar, Permissoes.DeliveryGerir, Permissoes.FuncionariosVer)]
    public Task<IReadOnlyList<Opcao>> PorFuncao(FuncaoFuncionario funcao, CancellationToken ct) => funcionarios.PorFuncaoAsync(funcao, ct);

    /// <summary>Nomes dos funcionários activos (sem dados pessoais), para a refeição do pessoal no POS.</summary>
    [HttpGet("nomes")]
    [ExigeAlgumaPermissao(Permissoes.PosConsumoInterno, Permissoes.FuncionariosVer)]
    public Task<IReadOnlyList<Opcao>> Nomes(CancellationToken ct) => funcionarios.NomesAsync(ct);

    [HttpGet("utilizadores")]
    [ExigePermissao(Permissoes.FuncionariosGerir)]
    public Task<IReadOnlyList<Opcao>> Utilizadores(CancellationToken ct) => funcionarios.UtilizadoresAsync(ct);

    [HttpPost]
    [ExigePermissao(Permissoes.FuncionariosGerir)]
    public Task<FuncionarioDto> Criar(GuardarFuncionario dados) => funcionarios.GuardarAsync(null, dados);

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.FuncionariosGerir)]
    public Task<FuncionarioDto> Editar(int id, GuardarFuncionario dados) => funcionarios.GuardarAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.FuncionariosGerir)]
    public async Task<IActionResult> Activo(int id, AlterarActivo dados)
    {
        await funcionarios.DefinirActivoAsync(id, dados.Activo);
        return NoContent();
    }
}

public record GuardarConfiguracoes(IReadOnlyDictionary<string, string> Valores);

[ApiController]
[Route("api/configuracoes")]
public class ConfiguracoesController(ServicoConfiguracoes configuracoes) : ControllerBase
{
    /// <summary>Qualquer utilizador autenticado (nome do estabelecimento, moeda, fuso).</summary>
    [HttpGet("publicas")]
    public Task<ConfiguracoesPublicas> Publicas(CancellationToken ct) => configuracoes.PublicasAsync(ct);

    [HttpGet]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<IReadOnlyList<ConfiguracaoDto>> Listar(CancellationToken ct) => configuracoes.ListarAsync(ct);

    [HttpPut]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<IReadOnlyList<ConfiguracaoDto>> Guardar(GuardarConfiguracoes dados) => configuracoes.GuardarAsync(dados.Valores);

    [HttpPost("taxas")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<TaxaImpostoDto> CriarTaxa(GuardarTaxa dados)
    {
        var t = await configuracoes.GuardarTaxaAsync(null, dados);
        return new TaxaImpostoDto(t.Id, t.Nome, t.Percentagem, t.Activo);
    }

    [HttpPut("taxas/{id:int}")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<TaxaImpostoDto> EditarTaxa(int id, GuardarTaxa dados)
    {
        var t = await configuracoes.GuardarTaxaAsync(id, dados);
        return new TaxaImpostoDto(t.Id, t.Nome, t.Percentagem, t.Activo);
    }

    [HttpPost("taxas/{id:int}/activo")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<IActionResult> TaxaActiva(int id, AlterarActivo dados)
    {
        await configuracoes.DefinirTaxaActivaAsync(id, dados.Activo);
        return NoContent();
    }

    [HttpPost("metodos-pagamento")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<MetodoPagamentoDto> CriarMetodo(GuardarMetodoPagamento dados) => configuracoes.GuardarMetodoAsync(null, dados);

    [HttpPut("metodos-pagamento/{id:int}")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<MetodoPagamentoDto> EditarMetodo(int id, GuardarMetodoPagamento dados) => configuracoes.GuardarMetodoAsync(id, dados);

    [HttpPost("metodos-pagamento/{id:int}/activo")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public async Task<IActionResult> MetodoActivo(int id, AlterarActivo dados)
    {
        await configuracoes.DefinirMetodoActivoAsync(id, dados.Activo);
        return NoContent();
    }
}

[ApiController]
[Route("api/configuracoes/impressoras")]
[ExigePermissao(Permissoes.ConfiguracoesGerir)]
public class ImpressorasController(ServicoImpressoras impressoras) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ImpressoraDto>> Listar(CancellationToken ct) => impressoras.ListarAsync(ct);

    /// <summary>Impressoras instaladas no Windows do servidor (as únicas que o servidor consegue usar).</summary>
    [HttpGet("instaladas")]
    public IReadOnlyList<string> Instaladas() => impressoras.Instaladas();

    /// <summary>Servidor e postos com o agente de impressão, cada um com as impressoras instaladas no seu Windows.</summary>
    [HttpGet("locais")]
    public Task<IReadOnlyList<LocalImpressoras>> Locais(CancellationToken ct) => impressoras.LocaisAsync(ct);

    [HttpPost]
    public Task<ImpressoraDto> Criar(GuardarImpressora dados) => impressoras.GuardarAsync(null, dados);

    [HttpPut("{id:int}")]
    public Task<ImpressoraDto> Editar(int id, GuardarImpressora dados) => impressoras.GuardarAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    public async Task<IActionResult> DefinirActiva(int id, AlterarActivo dados)
    {
        await impressoras.DefinirActivaAsync(id, dados.Activo);
        return NoContent();
    }

    /// <summary>Envia uma página de teste (em segundo plano; o resultado aparece no estado da impressora).</summary>
    [HttpPost("{id:int}/teste")]
    public async Task<IActionResult> Testar(int id)
    {
        await impressoras.TestarAsync(id);
        return Accepted();
    }

    /// <summary>Só o bip, com o tipo e o número de bips escolhidos na ficha (em segundo plano).</summary>
    [HttpPost("{id:int}/bip")]
    public async Task<IActionResult> TestarBip(int id, TestarBip dados)
    {
        await impressoras.TestarBipAsync(id, dados);
        return Accepted();
    }
}
