namespace LAMGestRestaurant.Domain.Comum;

// Todos os enums são guardados como texto na BD (ver AppDbContext.ConfigureConventions).

public enum TipoProduto { Restaurante, Bar, Outro }

public enum EstadoMesa { Livre, Ocupada, Reservada, Indisponivel }

public enum TipoPedido { Mesa, TakeAway, Delivery, Balcao }

/// <summary>
/// Estado financeiro/de ciclo de vida do pedido. Estornado = estava pago e foi reembolsado
/// (os campos Cancelado* do pedido registam quem, quando e porquê).
/// </summary>
/// <summary>ConsumoInterno: fechado sem pagamento (refeição do pessoal, oferta, gerência…); baixa o stock mas não é venda.</summary>
/// <summary>Descartado: conta fechada sem pedido (nada enviado nem pago): não é venda nem anulação.</summary>
/// <remarks>Junto: conta passada para a conta de outra mesa («Juntar contas»); fica sem produtos e não é venda nem anulação.</remarks>
public enum EstadoPedido { Aberto, Pago, Cancelado, Estornado, ConsumoInterno, Descartado, Junto }

/// <summary>Tipo de consumo interno (pedido fechado sem pagamento).</summary>
public enum TipoConsumoInterno { RefeicaoPessoal, OfertaCliente, Gerencia, Degustacao, Outro }

/// <summary>Estado de cada item na cozinha (KDS).</summary>
public enum EstadoItemCozinha { NaoEnviado, Pendente, EmPreparacao, Pronto, Entregue }

/// <summary>Estado logístico de pedidos Take Away / Delivery.</summary>
public enum EstadoEntrega { Recebido, EmPreparacao, Pronto, SaiuParaEntrega, Entregue, Cancelado }

public enum EstadoPagamento { Valido, Anulado }

public enum EstadoSessaoCaixa { Aberta, Fechada }
/// <summary>Aparelho (tablet/telemóvel com a app de venda): Removido = esquecido (o registo fica para a auditoria).</summary>
public enum EstadoAparelho { Activo, Bloqueado, Removido }

/// <summary>Anulado: dia aberto por engano (ex.: com a data do servidor errada) e anulado sem movimentos; não conta para as datas seguintes.</summary>
public enum EstadoDia { Aberto, Fechado, Anulado }

/// <summary>Reembolso = devolução ao cliente no estorno de um pedido pago (conta como saída).</summary>
public enum TipoMovimentoCaixa { Entrada, Saida, Despesa, Reembolso }

public enum DimensaoUnidade { Unidade, Massa, Volume }

public enum TipoArtigo { Ingrediente, Revenda, Consumivel }

public enum TipoMovimentoStock
{
    EntradaCompra,
    EstornoCompra,
    SaidaVenda,
    EstornoVenda,
    Ajuste,
    Perda,
    TransferenciaSaida,
    TransferenciaEntrada,
    Inventario,
    /// <summary>Primeira entrada de stock lançada na criação do produto.</summary>
    StockInicial,
    /// <summary>Mudança da unidade do artigo: sai do artigo antigo e entra, convertido, no artigo novo.</summary>
    MudancaUnidade,
    /// <summary>Saída pela ficha técnica de um pedido fechado como consumo interno (não é venda).</summary>
    ConsumoInterno,
    /// <summary>Reposição de um consumo interno anulado.</summary>
    EstornoConsumo
}

public enum EstadoInventario { Aberto, Confirmado, Cancelado }

public enum EstadoCompra { Rascunho, Confirmada, Anulada }

public enum TipoCliente { Particular, Empresa }

public enum TipoMovimentoPontos { Acumulacao, Resgate, Ajuste, Estorno }

public enum EstadoReserva { Pendente, Confirmada, Chegada, Concluida, Cancelada }

public enum AmbitoReserva { Mesa, Zona, Estabelecimento }

/// <summary>Sinal de uma reserva: recebido, descontado na conta (ou o desconto anulado), devolvido ao cliente ou retido pela casa.</summary>
public enum TipoMovimentoSinal { Recebido, Descontado, DescontoAnulado, Devolvido, Retido }

/// <summary>Estado de uma marcação da agenda (salão, spa…). Cancelada e Faltou libertam o horário.</summary>
public enum EstadoMarcacao { Pendente, Confirmada, Chegada, Concluida, Cancelada, Faltou }

/// <summary>Restaurante: mesas com pedidos e reservas. Servicos: cadeiras, salas e cabines da agenda de marcações.</summary>
public enum TipoZona { Restaurante, Servicos }

public enum EstadoDespesa { Confirmada, Anulada }

public enum FuncaoFuncionario { Garcom, Cozinheiro, Caixa, Estafeta, Barman, Gerente, Outro }

/// <summary>Producao = outro centro de produção (pastelaria, grelhados…): só recebe o que categorias, produtos ou estações lhe atribuem.</summary>
public enum FuncaoImpressora { Caixa, Bar, Cozinha, Producao, Etiquetas }

public enum LigacaoImpressora { Rede, Windows }

/// <summary>
/// Comando do bip ao imprimir um pedido. Interno: buzzer da térmica (ESC B, Epson/Xprinter e compatíveis).
/// Gaveta: campainha ligada na ficha da gaveta (impulso ESC p). Star: BEL (impressoras Star).
/// </summary>
public enum TipoBip { Interno, Gaveta, Star }

/// <summary>Directo: o servidor imprime sem diálogo. Pdf: o documento abre em PDF no ecrã de quem o pediu (imprimir ou guardar).</summary>
public enum ModoImpressora { Directo, Pdf }

/// <summary>
/// Como os talões (58/80 mm) chegam à impressora. Driver: pelo driver do Windows. EscPosImagem: ESC/POS directo, o talão como imagem
/// (igual ao do driver). EscPosTexto: ESC/POS directo em texto (impressoras simples ou lentas). Os directos funcionam com «Generic / Text Only».
/// </summary>
public enum EnvioImpressora { Driver, EscPosImagem, EscPosTexto }
