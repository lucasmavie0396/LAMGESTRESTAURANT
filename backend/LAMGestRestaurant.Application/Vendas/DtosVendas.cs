using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Application.Vendas;

public record PedidoItemDto(
    int Id,
    int ProdutoId,
    string NomeProduto,
    decimal PrecoUnitario,
    decimal Quantidade,
    decimal Total,
    string? Observacoes,
    bool EnviaCozinha,
    EstadoItemCozinha EstadoCozinha,
    DateTime? EnviadoCozinhaEmUtc,
    bool Cancelado,
    string? MotivoCancelamento,
    string Unidade = "un",
    /// <summary>Acompanhamentos escolhidos («Arroz, Salada fria»): sem preço.</summary>
    string? Acompanhamentos = null,
    /// <summary>Desconto da linha (promoção) e o nome da promoção aplicada.</summary>
    decimal Desconto = 0,
    string? Promocao = null,
    /// <summary>Preço indicado ao lançar (produto de preço livre).</summary>
    bool PrecoIndicado = false);

public record PagamentoDto(
    int Id,
    string Metodo,
    decimal Valor,
    decimal ValorRecebido,
    decimal Troco,
    string? Referencia,
    EstadoPagamento Estado,
    DateTime DataUtc,
    string? Utilizador,
    string? MotivoAnulacao,
    /// <summary>Gorjeta deixada com o pagamento (fora do total do pedido).</summary>
    decimal Gorjeta = 0);

public record PedidoDto(
    int Id,
    string Numero,
    TipoPedido Tipo,
    EstadoPedido Estado,
    EstadoEntrega? EstadoEntrega,
    int? MesaId,
    string? MesaNome,
    int? ClienteId,
    string? ClienteNome,
    int? GarcomId,
    string? GarcomNome,
    int NumeroPessoas,
    string? ContactoEntrega,
    string? EnderecoEntrega,
    string? Observacoes,
    decimal Subtotal,
    decimal Desconto,
    decimal Impostos,
    decimal TaxaEntrega,
    decimal Total,
    decimal TotalPago,
    decimal EmDivida,
    DateTime CriadoEmUtc,
    string? CriadoPor,
    DateTime? FechadoEmUtc,
    string? ReciboNumero,
    string? MotivoCancelamento,
    IReadOnlyList<PedidoItemDto> Itens,
    IReadOnlyList<PagamentoDto> Pagamentos,
    byte[] RowVersion,
    /// <summary>Nome do cliente escrito no pedido (Delivery/Take Away: quem recebe; Mesa: escrito ao abrir).</summary>
    string? NomeEntrega = null,
    /// <summary>Utilizador responsável (quem abriu a mesa, ou a quem foi passada).</summary>
    int? ResponsavelId = null,
    string? Responsavel = null,
    /// <summary>Tabela de preço dos itens novos (zona da mesa ou retalho); vazio = preço normal.</summary>
    int? TabelaPrecoId = null,
    string? TabelaPreco = null,
    /// <summary>Preenchido nos pedidos fechados como consumo interno (e mantido se o consumo for anulado).</summary>
    ConsumoInternoDto? Consumo = null,
    /// <summary>0 = a conta da mesa; 1, 2… = conta separada que continua na mesa.</summary>
    int ContaMesa = 0,
    /// <summary>Pedido pago de onde vieram estes produtos devolvidos (estorno parcial).</summary>
    string? PedidoOrigemNumero = null,
    /// <summary>Valor já devolvido deste pedido em estornos parciais.</summary>
    decimal Devolvido = 0m);

public record PedidoResumo(
    int Id,
    string Numero,
    TipoPedido Tipo,
    EstadoPedido Estado,
    EstadoEntrega? EstadoEntrega,
    int? MesaId,
    string? MesaNome,
    string? ContactoEntrega,
    string? EnderecoEntrega,
    decimal Total,
    decimal TotalPago,
    int NumeroItens,
    int ItensPorEnviar,
    int ItensProntos,
    DateTime CriadoEmUtc,
    string? NomeEntrega = null,
    /// <summary>Observações da conta (ex.: «Separada da mesa 5 (conta P-12)»).</summary>
    string? Observacoes = null,
    /// <summary>0 = a conta da mesa; 1, 2… = conta separada que continua na mesa.</summary>
    int ContaMesa = 0,
    /// <summary>Versão lida (para mover ou juntar contas sem as abrir uma a uma).</summary>
    byte[]? RowVersion = null);

public record NovoItem(
    [Range(1, int.MaxValue, ErrorMessage = "Produto inválido.")] int ProdutoId,
    [Range(typeof(decimal), "0.001", "999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A quantidade deve estar entre 0,001 e 999.")] decimal Quantidade,
    [StringLength(300, ErrorMessage = "As observações não podem exceder 300 caracteres.")] string? Observacoes,
    /// <summary>Opções de acompanhamento escolhidas (ids), validadas contra os grupos do prato.</summary>
    IReadOnlyList<int>? Acompanhamentos = null,
    /// <summary>Preço indicado ao lançar: só em produtos de preço livre e com a permissão pos.preco-livre. Vazio = o preço normal.</summary>
    [Range(typeof(decimal), "0.01", "9999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O preço deve estar entre 0,01 e 9 999 999,99.")] decimal? Preco = null);

public record NovoPedido(
    TipoPedido Tipo,
    int? MesaId,
    int? ClienteId,
    int? GarcomId,
    [Range(0, 200, ErrorMessage = "Número de pessoas inválido.")] int NumeroPessoas,
    [StringLength(200)] string? ContactoEntrega,
    [StringLength(1000)] string? EnderecoEntrega,
    [StringLength(1000)] string? Observacoes,
    /// <summary>Confirma o uso de uma mesa marcada como Reservada.</summary>
    bool ConfirmarMesaReservada,
    IReadOnlyList<NovoItem>? Itens,
    /// <summary>Nome do cliente. Delivery: quem recebe (obrigatório, salvo com cliente associado). Mesa: obrigatório se a configuração o pedir.</summary>
    [StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string? NomeEntrega = null,
    /// <summary>Balcão: vender com a tabela de preço do retalho (permissão pos.tabela-precos).</summary>
    bool Retalho = false,
    /// <summary>Posto onde o pedido é aberto: a mesa tem de ser de uma zona disponível nesse posto (vazio = sem verificação, ex.: tablets).</summary>
    int? TerminalId = null);

/// <summary>Balcão: muda entre o preço normal e o de retalho; os itens do pedido são recalculados (só sem pagamentos).</summary>
public record MudarTabelaPreco(bool Retalho, byte[]? RowVersion);

/// <summary><see cref="TerminalId"/>: posto onde se acrescentam os itens; os produtos têm de ser de categorias que aparecem nesse posto (vazio = o posto do tablet, ou sem verificação).</summary>
public record AdicionarItens([Required, MinLength(1, ErrorMessage = "Indique pelo menos um item.")] IReadOnlyList<NovoItem> Itens, byte[]? RowVersion, int? TerminalId = null);

public record AlterarItem(
    [Range(typeof(decimal), "0.001", "999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A quantidade deve estar entre 0,001 e 999.")] decimal Quantidade,
    [StringLength(300)] string? Observacoes,
    byte[]? RowVersion);

public record ComVersao(byte[]? RowVersion);

/// <summary>Comentário livre (ex.: «sem batata»); vazio retira o comentário.</summary>
public record Comentario([StringLength(300, ErrorMessage = "O comentário tem no máximo 300 caracteres.")] string? Texto, byte[]? RowVersion);

/// <summary>Nome do cliente escrito no pedido (vazio = sem nome, se a regra do tipo de venda o permitir).</summary>
public record NomeClientePedido([StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string? Nome, byte[]? RowVersion);

public record AssociarCliente(int? ClienteId, byte[]? RowVersion);

public record ComMotivo(
    [Required(ErrorMessage = "Indique o motivo.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 1000 caracteres.")]
    string Motivo,
    byte[]? RowVersion);

/// <summary>Mais uma unidade de um produto do pedido (botão «+»), mesmo depois de enviado.</summary>
public record MaisUmItem(byte[]? RowVersion, int? TerminalId = null);

/// <summary>Parte (ou tudo) de uma linha do pedido a anular.</summary>
public record LinhaAnular(
    [Range(1, int.MaxValue, ErrorMessage = "Item inválido.")] int ItemId,
    [Range(typeof(decimal), "0.001", "999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A quantidade deve estar entre 0,001 e 999.")] decimal Quantidade);

/// <summary>Anular só algumas unidades (botão «−» depois do envio), com um motivo para todas.</summary>
public record AnularItens(
    [Required, MinLength(1, ErrorMessage = "Indique pelo menos um item.")] IReadOnlyList<LinhaAnular> Itens,
    [Required(ErrorMessage = "Indique o motivo.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 1000 caracteres.")]
    string Motivo,
    byte[]? RowVersion);

public record AplicarDesconto(
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "Desconto inválido.")] decimal? Valor,
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A percentagem deve estar entre 0 e 100.")] decimal? Percentagem,
    byte[]? RowVersion);

/// <summary>
/// Passar esta conta para outra mesa. <see cref="ManterSeparada"/>: com a mesa de destino ocupada, entra lá como mais uma conta
/// separada (sem isto, a mesa de destino tem de estar livre; para ficar numa só conta usa-se «Juntar»).
/// </summary>
public record TransferirMesa([Range(1, int.MaxValue, ErrorMessage = "Seleccione a mesa de destino.")] int MesaDestinoId, [StringLength(1000)] string? Motivo, byte[]? RowVersion,
    bool ManterSeparada = false);

/// <summary>Conta aberta e a versão lida dela.</summary>
public record VersaoConta([Range(1, int.MaxValue, ErrorMessage = "Conta inválida.")] int PedidoId, byte[]? RowVersion);

/// <summary>
/// Mesa inteira (todas as contas abertas) para outra mesa. Com <see cref="PedidoDestinoId"/>, ficam todas numa só conta (a indicada, da mesa
/// de destino); sem ele, as contas continuam separadas na mesa de destino. <see cref="Contas"/>: todas as contas da mesa de origem, com a versão lida.
/// </summary>
public record MoverMesa(
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a mesa de origem.")] int MesaOrigemId,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a mesa de destino.")] int MesaDestinoId,
    [Required(ErrorMessage = "Indique as contas da mesa.")]
    [MinLength(1, ErrorMessage = "Indique as contas da mesa.")] IReadOnlyList<VersaoConta> Contas,
    int? PedidoDestinoId = null,
    byte[]? RowVersionDestino = null,
    [StringLength(1000)] string? Motivo = null);

/// <summary>Juntar a conta (pedido de mesa sem pagamentos) a outra conta aberta, da mesma mesa ou de outra; versões lidas das duas contas.</summary>
public record JuntarPedidos(
    [Range(1, int.MaxValue, ErrorMessage = "Escolha a conta de destino.")] int PedidoDestinoId,
    byte[]? RowVersion,
    byte[]? RowVersionDestino,
    [StringLength(1000)] string? Motivo);

public record ActualizarEntrega(EstadoEntrega Estado, int? EstafetaId, byte[]? RowVersion);

/// <summary>Passar a mesa (pedido aberto) a outro utilizador responsável, ex.: na mudança de turno.</summary>
public record PassarResponsavel([Range(1, int.MaxValue, ErrorMessage = "Escolha o novo responsável.")] int UtilizadorId, byte[]? RowVersion);

public record RegistarPagamento(
    [Range(1, int.MaxValue, ErrorMessage = "Sessão de caixa inválida.")] int SessaoCaixaId,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione o método de pagamento.")] int MetodoPagamentoId,
    [Range(typeof(decimal), "0.01", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O valor a pagar tem de ser positivo.")] decimal Valor,
    [Range(typeof(decimal), "0.01", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O valor recebido tem de ser positivo.")] decimal ValorRecebido,
    [StringLength(100, ErrorMessage = "A referência não pode exceder 100 caracteres.")] string? Referencia,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A gorjeta não pode ser negativa.")] decimal Gorjeta = 0);

/// <summary>
/// Uma parte de um pagamento com vários métodos (ex.: 500 em numerário + 300 por M-Pesa). <see cref="Gorjeta"/>: parte do recebido
/// que fica como gorjeta (só com as gorjetas ligadas); o troco é recebido − valor − gorjeta.
/// </summary>
public record LinhaPagamento(
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione o método de pagamento.")] int MetodoPagamentoId,
    [Range(typeof(decimal), "0.01", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O valor a pagar tem de ser positivo.")] decimal Valor,
    [Range(typeof(decimal), "0.01", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O valor recebido tem de ser positivo.")] decimal ValorRecebido,
    [StringLength(100, ErrorMessage = "A referência não pode exceder 100 caracteres.")] string? Referencia,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A gorjeta não pode ser negativa.")] decimal Gorjeta = 0);

/// <summary>Vários pagamentos do mesmo pedido confirmados de uma vez (tudo ou nada, uma só Idempotency-Key).</summary>
public record RegistarPagamentos(
    [Range(1, int.MaxValue, ErrorMessage = "Sessão de caixa inválida.")] int SessaoCaixaId,
    [Required(ErrorMessage = "Indique pelo menos um pagamento.")]
    [MinLength(1, ErrorMessage = "Indique pelo menos um pagamento.")]
    [MaxLength(ServicoPagamentos.MaximoLinhas, ErrorMessage = "No máximo 10 pagamentos de uma vez.")]
    IReadOnlyList<LinhaPagamento> Linhas,
    /// <summary>O recibo sai na impressora do próprio dispositivo (PDA): o servidor não o imprime ao fechar o pedido.</summary>
    bool ReciboNoDispositivo = false,
    /// <summary>Fatura a Crédito: cliente da factura (fica associado ao pedido).</summary>
    int? ClienteId = null);

/// <summary>EntregaActiva: só Take Away/Delivery ainda não entregues nem cancelados (ecrã de Delivery).</summary>
public record FiltroPedidos(EstadoPedido? Estado, TipoPedido? Tipo, int? MesaId, DateTime? DesdeUtc, DateTime? AteUtc, string? Pesquisa,
    bool EntregaActiva = false, int Pagina = 1, int Tamanho = 50);

/// <summary>Estorno total de um pedido pago: o valor é devolvido pela sessão de caixa aberta do operador.</summary>
public record EstornarPedido(
    [Range(1, int.MaxValue, ErrorMessage = "Sessão de caixa inválida.")] int SessaoCaixaId,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione o método de reembolso.")] int MetodoPagamentoId,
    [Required(ErrorMessage = "Indique o motivo.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 1000 caracteres.")]
    string Motivo,
    byte[]? RowVersion);

/// <summary>Estorno parcial: produtos (ou parte da quantidade) que o cliente devolve de um pedido pago.</summary>
public record DevolverProdutos(
    [Range(1, int.MaxValue, ErrorMessage = "Sessão de caixa inválida.")] int SessaoCaixaId,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione o método de reembolso.")] int MetodoPagamentoId,
    [Required(ErrorMessage = "Indique o motivo.")]
    [StringLength(1000, MinimumLength = 3, ErrorMessage = "O motivo deve ter entre 3 e 1000 caracteres.")]
    string Motivo,
    byte[]? RowVersion,
    [Required(ErrorMessage = "Escolha os produtos a devolver.")]
    [MinLength(1, ErrorMessage = "Escolha os produtos a devolver.")]
    IReadOnlyList<LinhaSeparar> Linhas,
    /// <summary>Falso quando o produto já não se aproveita (ex.: prato servido): o stock gasto não volta.</summary>
    bool ReporStock = true);

/// <summary>Pedido com o que ficou, número do pedido de devolução, valor devolvido e nota de crédito.</summary>
public record ResultadoDevolucao(PedidoDto Pedido, string Devolucao, decimal Valor, string? NotaCredito);

// ---------- Recibo ----------

public record ReciboLinha(string Produto, decimal Quantidade, decimal PrecoUnitario, decimal Total, string? Acompanhamentos = null);

public record ReciboDto(
    string Numero,
    string PedidoNumero,
    DateTime EmitidoEmUtc,
    string Estabelecimento,
    string? Endereco,
    string? Telefone,
    string? Nuit,
    string? Mesa,
    TipoPedido Tipo,
    string? Operador,
    IReadOnlyList<ReciboLinha> Linhas,
    decimal Subtotal,
    decimal Desconto,
    decimal Impostos,
    decimal TaxaEntrega,
    decimal Total,
    IReadOnlyList<PagamentoDto> Pagamentos,
    string Moeda,
    string? Rodape);

/// <summary>Produto (linha da conta) e quantidade a separar; menos do que a linha tem divide-a em duas.</summary>
public record LinhaSeparar(
    [Range(1, int.MaxValue, ErrorMessage = "Produto inválido.")] int ItemId,
    [Range(typeof(decimal), "0.001", "999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A quantidade deve estar entre 0,001 e 999.")] decimal Quantidade);

/// <summary>
/// «Separar a conta» / «Mover»: os produtos escolhidos saem desta conta de mesa para
/// uma conta separada que fica na mesma mesa (sem destino);
/// uma conta aberta à escolha, da mesma mesa ou de outra (<paramref name="PedidoDestinoId"/>); ou
/// outra mesa (<paramref name="MesaDestinoId"/>: livre, conta nova; ocupada, entram na conta dela ou, com
/// <paramref name="NovaConta"/>, numa conta separada nova nessa mesa). <paramref name="Nome"/>: nome da conta nova.
/// </summary>
public record SepararConta(
    [Required(ErrorMessage = "Escolha os produtos a separar.")]
    [MinLength(1, ErrorMessage = "Escolha os produtos a separar.")] IReadOnlyList<LinhaSeparar> Linhas,
    int? MesaDestinoId,
    [StringLength(1000)] string? Motivo,
    byte[]? RowVersion,
    int? TerminalId = null,
    int? PedidoDestinoId = null,
    bool NovaConta = false,
    [StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string? Nome = null);

/// <summary>As duas contas depois de separar: a de origem (com o que ficou) e a que recebeu os produtos.</summary>
public record ResultadoSeparacao(PedidoDto Origem, PedidoDto Destino);
