// Pedidos, pagamentos e POS. (reexportados por api.ts)

// ---------- Vendas ----------

export type TipoPedido = 'Mesa' | 'TakeAway' | 'Delivery' | 'Balcao'
/** Descartado: conta fechada sem pedido (nada enviado nem pago); não é venda nem anulação. */
/** Junto: conta passada para a conta de outra mesa («Juntar contas»); fica sem produtos. */
export type EstadoPedido = 'Aberto' | 'Pago' | 'Cancelado' | 'Estornado' | 'ConsumoInterno' | 'Descartado' | 'Junto'
export type TipoConsumoInterno = 'RefeicaoPessoal' | 'OfertaCliente' | 'Gerencia' | 'Degustacao' | 'Outro'
/** Pedido fechado como consumo interno (mantém-se se o consumo for anulado). */
export interface ConsumoInterno {
  tipo: TipoConsumoInterno; funcionarioId: number | null; funcionario: string | null; beneficiario: string | null; motivo: string | null
  custo: number; registadoPor: string | null
}
export type EstadoItemCozinha = 'NaoEnviado' | 'Pendente' | 'EmPreparacao' | 'Pronto' | 'Entregue'
export type EstadoEntrega = 'Recebido' | 'EmPreparacao' | 'Pronto' | 'SaiuParaEntrega' | 'Entregue' | 'Cancelado'

export interface PedidoItem {
  unidade: string
  id: number
  produtoId: number
  nomeProduto: string
  precoUnitario: number
  quantidade: number
  total: number
  observacoes: string | null
  enviaCozinha: boolean
  estadoCozinha: EstadoItemCozinha
  enviadoCozinhaEmUtc: string | null
  cancelado: boolean
  motivoCancelamento: string | null
  /** Acompanhamentos escolhidos («Arroz, Salada fria»), sem preço. */
  acompanhamentos?: string | null
  /** Desconto da linha (promoção) e o nome da promoção aplicada. */
  desconto?: number
  promocao?: string | null
}

export interface ResultadoDevolucao { pedido: Pedido; devolucao: string; valor: number; notaCredito: string | null }

export interface Pagamento {
  id: number
  metodo: string
  valor: number
  valorRecebido: number
  troco: number
  referencia: string | null
  estado: 'Valido' | 'Anulado'
  dataUtc: string
  utilizador: string | null
  motivoAnulacao: string | null
  /** Gorjeta deixada com o pagamento (fora do total do pedido). */
  gorjeta?: number
}

export interface Pedido {
  id: number
  numero: string
  tipo: TipoPedido
  estado: EstadoPedido
  estadoEntrega: EstadoEntrega | null
  mesaId: number | null
  mesaNome: string | null
  /** 0 = a conta da mesa; 1, 2… = conta separada que continua na mesa. */
  contaMesa?: number
  /** Devolução de produtos: pedido pago de onde vieram. */
  pedidoOrigemNumero?: string | null
  /** Valor já devolvido em estornos parciais. */
  devolvido?: number
  clienteId: number | null
  clienteNome: string | null
  garcomId: number | null
  garcomNome: string | null
  /** Utilizador responsável (quem abriu a mesa, ou a quem foi passada). */
  responsavelId?: number | null
  responsavel?: string | null
  /** Tabela de preço dos itens novos (zona da mesa ou retalho); vazio = preço normal. */
  tabelaPrecoId?: number | null
  tabelaPreco?: string | null
  consumo?: ConsumoInterno | null
  numeroPessoas: number
  nomeEntrega?: string | null
  contactoEntrega: string | null
  enderecoEntrega: string | null
  observacoes: string | null
  subtotal: number
  desconto: number
  impostos: number
  taxaEntrega: number
  total: number
  totalPago: number
  emDivida: number
  criadoEmUtc: string
  criadoPor: string | null
  fechadoEmUtc: string | null
  reciboNumero: string | null
  motivoCancelamento: string | null
  itens: PedidoItem[]
  pagamentos: Pagamento[]
  rowVersion: string
}

export interface PedidoResumo {
  id: number
  numero: string
  tipo: TipoPedido
  estado: EstadoPedido
  estadoEntrega: EstadoEntrega | null
  mesaId: number | null
  mesaNome: string | null
  nomeEntrega?: string | null
  contactoEntrega: string | null
  enderecoEntrega: string | null
  total: number
  totalPago: number
  numeroItens: number
  itensPorEnviar: number
  itensProntos: number
  criadoEmUtc: string
  /** Observações da conta (ex.: «Separada da mesa 5 (conta P-12)»). */
  observacoes?: string | null
  /** 0 = a conta da mesa; 1, 2… = conta separada que continua na mesa. */
  contaMesa?: number
  rowVersion?: string
}

/** Produto (linha da conta) e quantidade a separar. */
export interface LinhaSeparar {
  itemId: number
  quantidade: number
}

/** As duas contas depois de «Separar a conta»: a de origem e a que recebeu os produtos. */
export interface ResultadoSeparacao {
  origem: Pedido
  destino: Pedido
}

/** Contas de mesa abertas, copiadas para o tablet as poder consultar sem servidor. */
export interface ItemContaCopia {
  nomeProduto: string
  quantidade: number
  total: number
  observacoes: string | null
  acompanhamentos: string | null
  enviado: boolean
}
export interface ContaCopia {
  id: number
  numero: string
  mesaId: number
  mesaNome: string
  contaMesa: number
  nomeEntrega: string | null
  total: number
  emDivida: number
  itens: ItemContaCopia[]
}
export interface CopiaPos {
  geradaEmUtc: string
  contas: ContaCopia[]
}
/** Pedido em espera lançado; aviso = lançado, mas não seguiu para a cozinha/bar. */
export interface EsperaLancada {
  pedido: Pedido
  aviso: string | null
}

export interface ReciboLinha {
  produto: string
  quantidade: number
  precoUnitario: number
  total: number
}

export interface Recibo {
  numero: string
  pedidoNumero: string
  emitidoEmUtc: string
  estabelecimento: string
  endereco: string | null
  telefone: string | null
  nuit: string | null
  mesa: string | null
  tipo: TipoPedido
  operador: string | null
  linhas: ReciboLinha[]
  subtotal: number
  desconto: number
  impostos: number
  taxaEntrega: number
  total: number
  pagamentos: Pagamento[]
  moeda: string
  rodape: string | null
}

export interface ItemCozinha {
  id: number
  produto: string
  quantidade: number
  observacoes: string | null
  estado: EstadoItemCozinha
  enviadoEmUtc: string
  estacaoId: number | null
  estacao: string | null
  acompanhamentos?: string | null
}

export interface TicketCozinha {
  pedidoId: number
  numero: string
  tipo: TipoPedido
  mesa: string | null
  observacoes: string | null
  primeiroEnvioUtc: string
  itens: ItemCozinha[]
}
