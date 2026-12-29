using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Cozinha;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

public record MotivoSimples(
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Indique o motivo.")]
    [System.ComponentModel.DataAnnotations.StringLength(1000, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 1000 caracteres.")]
    string Motivo);

[ApiController]
[Route("api/pedidos")]
public class PedidosController(ServicoPedidos pedidos, ServicoPagamentos pagamentos, ServicoConsumoInterno consumo) : ControllerBase
{
    private const string CabecalhoIdempotencia = "Idempotency-Key";

    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.PosUsar, Permissoes.PagamentosRegistar, Permissoes.DeliveryGerir, Permissoes.RelatoriosVendas)]
    public Task<Pagina<PedidoResumo>> Listar(
        EstadoPedido? estado, TipoPedido? tipo, int? mesaId, DateTime? desdeUtc, DateTime? ateUtc, string? pesquisa,
        bool entregaActiva = false, int pagina = 1, int tamanho = 50, CancellationToken ct = default) =>
        pedidos.ListarAsync(new FiltroPedidos(estado, tipo, mesaId, desdeUtc, ateUtc, pesquisa, entregaActiva, pagina, tamanho), ct);

    [HttpGet("{id:int}")]
    [ExigeAlgumaPermissao(Permissoes.PosUsar, Permissoes.PagamentosRegistar, Permissoes.DeliveryGerir, Permissoes.RelatoriosVendas)]
    public Task<PedidoDto> Obter(int id) => pedidos.ObterParaPosAsync(id);

    /// <summary>Cria o pedido. Reenvios com o mesmo Idempotency-Key devolvem o pedido já criado (200).</summary>
    [HttpPost]
    [ExigePermissao(Permissoes.PosUsar)]
    public async Task<ActionResult<PedidoDto>> Criar(NovoPedido dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (pedido, criado) = await pedidos.CriarAsync(dados, chave);
        return criado ? CreatedAtAction(nameof(Obter), new { id = pedido.Id }, pedido) : Ok(pedido);
    }

    /// <summary>Lança um pedido anotado no tablet sem servidor. Reenvios com o mesmo Idempotency-Key não lançam outra vez.</summary>
    [HttpPost("espera")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<EsperaLancada> LancarEspera(LancarEspera dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave) =>
        pedidos.LancarEsperaAsync(dados, chave);

    [HttpPost("{id:int}/itens")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> AdicionarItens(int id, AdicionarItens dados) => pedidos.AdicionarItensAsync(id, dados);

    [HttpPut("{id:int}/itens/{itemId:int}")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> AlterarItem(int id, int itemId, AlterarItem dados) => pedidos.AlterarItemAsync(id, itemId, dados);

    [HttpPost("{id:int}/itens/{itemId:int}/remover")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> RemoverItem(int id, int itemId, ComVersao dados) => pedidos.RemoverItemAsync(id, itemId, dados.RowVersion);

    /// <summary>Botão «+»: mais uma unidade, mesmo depois de enviado (fica por enviar).</summary>
    [HttpPost("{id:int}/itens/{itemId:int}/mais")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> MaisUm(int id, int itemId, MaisUmItem dados) => pedidos.AumentarItemAsync(id, itemId, dados);

    /// <summary>Botão «−» depois do envio: anula só algumas unidades, com motivo.</summary>
    [HttpPost("{id:int}/itens/anular")]
    [ExigePermissao(Permissoes.PosCancelarItem)]
    public Task<PedidoDto> AnularItens(int id, AnularItens dados) => pedidos.AnularItensAsync(id, dados);

    [HttpPost("{id:int}/itens/{itemId:int}/cancelar")]
    [ExigePermissao(Permissoes.PosCancelarItem)]
    public Task<PedidoDto> CancelarItem(int id, int itemId, ComMotivo dados) => pedidos.CancelarItemAsync(id, itemId, dados);

    [HttpPost("{id:int}/cliente")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> Cliente(int id, AssociarCliente dados) => pedidos.AssociarClienteAsync(id, dados.ClienteId, dados.RowVersion);

    /// <summary>Balcão: muda entre o preço normal e o de retalho e recalcula os itens (só sem pagamentos).</summary>
    [HttpPost("{id:int}/tabela-precos")]
    [ExigePermissao(Permissoes.PosTabelaPrecos)]
    public Task<PedidoDto> TabelaPrecos(int id, MudarTabelaPreco dados) => pedidos.MudarTabelaPrecoAsync(id, dados);

    [HttpPost("{id:int}/desconto")]
    [ExigePermissao(Permissoes.PosDesconto)]
    public Task<PedidoDto> Desconto(int id, AplicarDesconto dados) => pedidos.AplicarDescontoAsync(id, dados);

    [HttpPost("{id:int}/enviar-cozinha")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> EnviarCozinha(int id, ComVersao dados) => pedidos.EnviarCozinhaAsync(id, dados.RowVersion);

    /// <summary>Comentário de um produto (antes ou depois do envio; depois do envio sai um talão de alteração).</summary>
    [HttpPost("{id:int}/itens/{itemId:int}/comentario")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> ComentarItem(int id, int itemId, Comentario dados) => pedidos.ComentarItemAsync(id, itemId, dados);

    /// <summary>Comentário do pedido inteiro.</summary>
    [HttpPost("{id:int}/comentario")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> ComentarPedido(int id, Comentario dados) => pedidos.ComentarPedidoAsync(id, dados);

    /// <summary>Escreve ou corrige o nome do cliente do pedido (mesa, take away ou delivery).</summary>
    [HttpPost("{id:int}/nome-cliente")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> NomeCliente(int id, NomeClientePedido dados) => pedidos.AlterarNomeClienteAsync(id, dados);

    /// <summary>Passa a mesa a outro utilizador responsável (mudança de turno).</summary>
    [HttpPost("{id:int}/responsavel")]
    [ExigePermissao(Permissoes.PosMesasOutros)]
    public Task<PedidoDto> PassarResponsavel(int id, PassarResponsavel dados) => pedidos.PassarResponsavelAsync(id, dados);

    /// <summary>Utilizadores activos a quem se pode passar uma mesa.</summary>
    [HttpGet("responsaveis")]
    [ExigePermissao(Permissoes.PosMesasOutros)]
    public Task<IReadOnlyList<Opcao>> Responsaveis([FromServices] IConsultaUtilizadores utilizadores, CancellationToken ct) => utilizadores.TodosAsync(ct);

    [HttpPost("{id:int}/transferir")]
    [ExigePermissao(Permissoes.PosTransferirMesa)]
    public Task<PedidoDto> Transferir(int id, TransferirMesa dados) => pedidos.TransferirMesaAsync(id, dados);

    /// <summary>Mesa inteira (todas as contas abertas) para outra mesa: as contas continuam separadas ou juntam-se a uma conta dela.</summary>
    [HttpPost("mover-mesa")]
    [ExigePermissao(Permissoes.PosTransferirMesa)]
    public Task<PedidoDto> MoverMesa(MoverMesa dados) => pedidos.MoverMesaAsync(dados);

    /// <summary>
    /// Junta esta conta (mesa, sem pagamentos) a outra conta aberta; esta fica «Junto». Entre mesas diferentes exige transferir mesas (verificado no serviço).
    /// </summary>
    [HttpPost("{id:int}/juntar")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> Juntar(int id, JuntarPedidos dados) => pedidos.JuntarAsync(id, dados);

    /// <summary>
    /// «Separar a conta»: produtos escolhidos (ou parte da quantidade) passam para uma conta separada na mesma mesa,
    /// para outra conta aberta ou para outra mesa (exige transferir mesas). Reenvios com o mesmo Idempotency-Key não criam outra conta.
    /// </summary>
    [HttpPost("{id:int}/separar")]
    [ExigePermissao(Permissoes.PosUsar)]
    public async Task<ActionResult<ResultadoSeparacao>> Separar(int id, SepararConta dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (resultado, criada) = await pedidos.SepararAsync(id, dados, chave);
        return criada ? StatusCode(StatusCodes.Status201Created, resultado) : Ok(resultado);
    }

    /// <summary>«Fechar sem pedido»: conta sem nada enviado nem pago; sem motivo nem anulação (fica «Descartado»).</summary>
    [HttpPost("{id:int}/descartar")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<PedidoDto> Descartar(int id, ComVersao dados) => pedidos.DescartarAsync(id, dados.RowVersion);

    [HttpPost("{id:int}/cancelar")]
    [ExigePermissao(Permissoes.PosCancelarPedido)]
    public Task<PedidoDto> Cancelar(int id, ComMotivo dados) => pedidos.CancelarAsync(id, dados);

    [HttpPost("{id:int}/entrega")]
    [ExigeAlgumaPermissao(Permissoes.DeliveryGerir, Permissoes.PosUsar)]
    public Task<PedidoDto> Entrega(int id, ActualizarEntrega dados) => pedidos.ActualizarEntregaAsync(id, dados);

    /// <summary>Regista um pagamento. Reenvios com o mesmo Idempotency-Key não duplicam o pagamento.</summary>
    [HttpPost("{id:int}/pagamentos")]
    [ExigePermissao(Permissoes.PagamentosRegistar)]
    public async Task<ActionResult<PedidoDto>> Pagar(int id, RegistarPagamento dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (pedido, criado) = await pagamentos.RegistarAsync(id, dados, chave);
        return criado ? StatusCode(StatusCodes.Status201Created, pedido) : Ok(pedido);
    }

    /// <summary>Vários pagamentos (métodos) de uma vez, tudo ou nada. Reenvios com o mesmo Idempotency-Key não duplicam.</summary>
    [HttpPost("{id:int}/pagamentos/multiplos")]
    [ExigePermissao(Permissoes.PagamentosRegistar)]
    public async Task<ActionResult<PedidoDto>> PagarVarios(int id, RegistarPagamentos dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (pedido, criado) = await pagamentos.RegistarVariosAsync(id, dados, chave);
        return criado ? StatusCode(StatusCodes.Status201Created, pedido) : Ok(pedido);
    }

    /// <summary>Fecha o pedido como consumo interno (sem pagamento). Idempotency-Key obrigatório.</summary>
    [HttpPost("{id:int}/consumo-interno")]
    [ExigePermissao(Permissoes.PosConsumoInterno)]
    public async Task<ActionResult<PedidoDto>> ConsumoInterno(int id, RegistarConsumoInterno dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (pedido, criado) = await consumo.RegistarAsync(id, dados, chave);
        return criado ? StatusCode(StatusCodes.Status201Created, pedido) : Ok(pedido);
    }

    [HttpPost("{id:int}/consumo-interno/anular")]
    [ExigePermissao(Permissoes.PosConsumoInterno)]
    public Task<PedidoDto> AnularConsumoInterno(int id, ComMotivo dados) => consumo.AnularAsync(id, dados);

    [HttpPost("{id:int}/estornar")]
    [ExigePermissao(Permissoes.PagamentosAnular)]
    public Task<PedidoDto> Estornar(int id, EstornarPedido dados) => pagamentos.EstornarAsync(id, dados);

    /// <summary>Estorno parcial: devolve alguns produtos do pedido pago. Reenvios com o mesmo Idempotency-Key não devolvem duas vezes.</summary>
    [HttpPost("{id:int}/devolver")]
    [ExigePermissao(Permissoes.PagamentosAnular)]
    public async Task<ActionResult<ResultadoDevolucao>> Devolver(int id, DevolverProdutos dados, [FromHeader(Name = CabecalhoIdempotencia)] string? chave)
    {
        var (resultado, criado) = await pagamentos.DevolverAsync(id, dados, chave);
        return criado ? StatusCode(StatusCodes.Status201Created, resultado) : Ok(resultado);
    }

    [HttpGet("{id:int}/recibo")]
    [ExigeAlgumaPermissao(Permissoes.PagamentosRegistar, Permissoes.PosUsar, Permissoes.RelatoriosVendas)]
    public Task<ReciboDto> Recibo(int id) => pagamentos.ObterReciboAsync(id);

    /// <summary>
    /// Reimprime o recibo na impressora de caixa do terminal indicado (ou do terminal do pagamento).
    /// 422 se não houver impressora de caixa configurada: o posto imprime então pelo navegador.
    /// </summary>
    [HttpPost("{id:int}/recibo/imprimir")]
    [ExigeAlgumaPermissao(Permissoes.PagamentosRegistar, Permissoes.PosUsar, Permissoes.RelatoriosVendas)]
    public async Task<IActionResult> ImprimirRecibo(int id, ImprimirReciboNoTerminal dados,
        [FromServices] ServicoImpressao impressao, [FromServices] IFilaImpressao fila)
    {
        await pagamentos.ObterReciboAsync(id); // 404 se o pedido não tiver recibo
        var impressora = (await impressao.DestinoAsync(Domain.Sistema.ChavesConfiguracao.CopiasVendaDinheiro, dados.TerminalId, id)).Impressora
            ?? throw new RegraNegocioException("Não há impressora de caixa configurada para este terminal (Configurações → Impressoras).");
        fila.Enfileirar(new ImprimirRecibo(id, dados.TerminalId));
        return Accepted(new { impressora = impressora.Nome, pdf = impressora.Modo == ModoImpressora.Pdf });
    }

    /// <summary>
    /// Pedido de conta: compõe a conta e envia-a para a impressora da conta (Configurações → Documentos e POS; automática = a de caixa do terminal).
    /// Sem impressora de caixa, devolve o documento para o posto imprimir pelo navegador.
    /// </summary>
    [HttpPost("{id:int}/conta")]
    [ExigePermissao(Permissoes.PosUsar)]
    public async Task<IActionResult> PedirConta(int id, ImprimirReciboNoTerminal dados,
        [FromServices] ServicoImpressao impressao, [FromServices] IFilaImpressao fila)
    {
        var pedido = await pedidos.PedirContaAsync(id);
        var documento = await impressao.DocumentoContaAsync(pedido);
        var (impressora, papel) = dados.SemImpressora ? new DestinoDocumento(null, null)
            : await impressao.DestinoAsync(Domain.Sistema.ChavesConfiguracao.CopiasConta, dados.TerminalId, id);
        if (impressora is not null)
            fila.Enfileirar(new ImprimirDocumento(impressora.Id, documento, Domain.Sistema.ChavesConfiguracao.CopiasConta, papel));
        return Ok(new { impressora = impressora?.Nome, pdf = impressora?.Modo == ModoImpressora.Pdf, documento });
    }

    /// <summary>
    /// Onde sai o recibo dos pedidos pagos neste terminal: a impressora de caixa do servidor e se a impressão é automática.
    /// Sem impressora de caixa no servidor (ex.: impressora USB ligada ao posto), o posto imprime-o ele próprio.
    /// </summary>
    [HttpGet("recibo/destino")]
    [ExigeAlgumaPermissao(Permissoes.PagamentosRegistar, Permissoes.PosUsar)]
    public async Task<DestinoRecibo> DestinoRecibo(int? terminalId, [FromServices] ServicoImpressao impressao, [FromServices] ConfiguracoesSistema config) =>
        new((await impressao.DestinoAsync(Domain.Sistema.ChavesConfiguracao.CopiasVendaDinheiro, terminalId)).Impressora?.Nome, await config.BoolAsync(Domain.Sistema.ChavesConfiguracao.ImprimirReciboAoPagar, padrao: true));

    /// <summary>Recibo em formato de documento, para imprimir pelo navegador (com o logótipo).</summary>
    [HttpGet("{id:int}/recibo/documento")]
    [ExigeAlgumaPermissao(Permissoes.PagamentosRegistar, Permissoes.PosUsar, Permissoes.RelatoriosVendas)]
    public Task<DocumentoImpressao> ReciboDocumento(int id, [FromServices] ServicoImpressao impressao) => impressao.DocumentoReciboAsync(id);

    /// <summary>Volta a imprimir nos centros de produção os itens já enviados (talão perdido, papel acabado…).</summary>
    [HttpPost("{id:int}/taloes/reimprimir")]
    [ExigePermissao(Permissoes.PosUsar)]
    public async Task<IActionResult> ReimprimirTaloes(int id) => Accepted(new { itens = await pedidos.ReimprimirTaloesAsync(id) });
}

/// <summary><see cref="SemImpressora"/>: a conta sai na impressora do próprio dispositivo (PDA); o servidor só a compõe.</summary>
public record ImprimirReciboNoTerminal(int? TerminalId, bool SemImpressora = false);

/// <summary>Impressora de caixa do servidor para o terminal (null: o posto imprime) e se o recibo sai automaticamente ao pagar.</summary>
public record DestinoRecibo(string? ImpressoraServidor, bool Automatico);

[ApiController]
[Route("api/pagamentos")]
public class PagamentosController(ServicoPagamentos pagamentos) : ControllerBase
{
    [HttpPost("{id:int}/anular")]
    [ExigePermissao(Permissoes.PagamentosAnular)]
    public Task<PedidoDto> Anular(int id, MotivoSimples dados) => pagamentos.AnularAsync(id, dados.Motivo);
}

[ApiController]
[Route("api/cozinha")]
public class CozinhaController(ServicoCozinha cozinha) : ControllerBase
{
    [HttpGet]
    [ExigePermissao(Permissoes.CozinhaVer)]
    public Task<IReadOnlyList<TicketCozinha>> Listar(int? estacaoId, CancellationToken ct) => cozinha.ListarAsync(estacaoId, ct);

    [HttpPost("itens/{itemId:int}/estado")]
    [ExigePermissao(Permissoes.CozinhaActualizar)]
    public async Task<IActionResult> EstadoItem(int itemId, AlterarEstadoCozinha dados)
    {
        await cozinha.AlterarEstadoAsync(itemId, dados);
        return NoContent();
    }

    [HttpPost("pedidos/{pedidoId:int}/estado")]
    [ExigePermissao(Permissoes.CozinhaActualizar)]
    public async Task<IActionResult> EstadoPedido(int pedidoId, AlterarEstadoCozinha dados)
    {
        await cozinha.AlterarEstadoPedidoAsync(pedidoId, dados);
        return NoContent();
    }
}

/// <summary>Cópia que o tablet guarda para consultar as mesas e anotar pedidos se o servidor for abaixo.</summary>
[ApiController]
[Route("api/pos/copia")]
[ExigePermissao(Permissoes.PosUsar)]
public class CopiaPosController(ServicoPedidos pedidos, Application.Catalogo.ServicoAcompanhamentos acompanhamentos) : ControllerBase
{
    [HttpGet]
    public Task<CopiaPos> Contas(CancellationToken ct) => pedidos.CopiaAsync(ct);

    [HttpGet("acompanhamentos")]
    public Task<IReadOnlyList<Application.Catalogo.GruposProduto>> Acompanhamentos(CancellationToken ct) => acompanhamentos.DeTodosAsync(ct);
}

/// <summary>Stock dos produtos para os botões do POS (Configurações → Documentos e POS → «Mostrar o stock»).</summary>
[ApiController]
[Route("api/pos")]
public class StockPosController(ServicoStockPos servico) : ControllerBase
{
    [HttpGet("stock")]
    [ExigePermissao(Permissoes.PosUsar)]
    public Task<IReadOnlyList<StockPos>> Stock(CancellationToken ct) => servico.ListarAsync(ct);
}
