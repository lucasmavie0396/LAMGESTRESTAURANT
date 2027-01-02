// Relatórios. (reexportados por api.ts)
import type { AmbitoReserva } from './gestao'
import type { EstadoSessaoCaixa } from './caixa'
import type { Pagina } from './comum'
import type { TipoMovimentoStock } from './stock'
import type { EstadoPedido, TipoPedido } from './vendas'

// ---------- Relatórios ----------

export interface LinhaValor { rotulo: string; valor: number; quantidade: number }
export interface VendaDia { dia: string; total: number; pedidos: number }
export interface VendaProduto { produtoId: number; produto: string; categoria: string; quantidade: number; total: number; custoEstimado: number; codigo: string; unidade?: string }
export interface ProdutoSemVenda { produtoId: number; codigo: string; produto: string; categoria: string }
/** Quem registou o pedido: vendas, facturação, descontos concedidos e métodos com que foram pagas. */
export interface VendaOperador { operador: string; vendas: number; total: number; descontos: number; metodos: LinhaValor[] }
export interface VendaCategoria { categoria: string; quantidade: number; total: number }
export interface ResumoCancelamentos {
  pedidosCancelados: number
  valorPedidosCancelados: number
  itensCancelados: number
  valorItensCancelados: number
  pedidosEstornados: number
  valorEstornado: number
}

export interface RelatorioVendas {
  desde: string
  ate: string
  totalVendas: number
  numeroPedidos: number
  ticketMedio: number
  descontos: number
  impostos: number
  taxasEntrega: number
  receitaLiquida: number
  custoEstimado: number
  margemEstimada: number
  margemPercentagem: number | null
  metodologiaMargem: string
  porDia: VendaDia[]
  porMetodo: LinhaValor[]
  porTipo: LinhaValor[]
  /** Vendas por tabela de preço (zona da mesa ou retalho). */
  porTabelaPreco?: LinhaValor[]
  /** Vendas por posto (terminal do caixa onde a conta foi paga; «Sem caixa» quando nenhum). */
  porPosto?: LinhaValor[]
  /** Vendas por zona da mesa; «Sem mesa» para balcão, take away e delivery. */
  porZona?: LinhaValor[]
  /** Vendas com promoção: unidades, valor cobrado e desconto concedido. */
  porPromocao?: { promocao: string; quantidade: number; total: number; desconto: number }[]
  porCategoria: VendaCategoria[]
  produtos: VendaProduto[]
  porUtilizador: LinhaValor[]
  porGarcom: LinhaValor[]
  cancelamentos: ResumoCancelamentos
  produtosSemVendas: ProdutoSemVenda[] | null
  operadores: VendaOperador[] | null
  /** Gorjetas recebidas no período (não são vendas). */
  gorjetas?: number
}

/** Estado do pedido nos relatórios: Pago (vendas), Cancelado ou Estornado. */
export interface LinhaVendaRelatorio {
  id: number
  numero: string
  dataUtc: string
  tipo: TipoPedido
  mesa: string | null
  cliente: string | null
  operador: string | null
  garcom: string | null
  subtotal: number
  desconto: number
  impostos: number
  taxaEntrega: number
  total: number
  recebido: number
  troco: number
  metodos: string
  estado: EstadoPedido
  recibo: string | null
  motivo: string | null
  /** Gorjetas deixadas nos pagamentos (fora do total). */
  gorjeta?: number
}
export interface TotaisListaVendas { vendas: number; subtotal: number; desconto: number; impostos: number; taxaEntrega: number; total: number; recebido: number; troco: number; gorjeta?: number }
export interface OpcaoFiltro { id: number; nome: string }
export interface ListaVendas { vendas: Pagina<LinhaVendaRelatorio>; totais: TotaisListaVendas; operadores: OpcaoFiltro[]; metodos: OpcaoFiltro[] }

export interface VendaCliente { clienteId: number; nome: string; telefone: string | null; cartao: string | null; compras: number; total: number; descontos: number; ultimaCompraUtc: string }
export interface RelatorioClientes {
  desde: string
  ate: string
  clientes: VendaCliente[]
  vendasComCliente: number
  totalComCliente: number
  vendasSemCliente: number
  totalSemCliente: number
}

export interface ImpostoTaxa { percentagem: number; taxa: string; baseSemImposto: number; imposto: number; comImposto: number }
export interface ImpostoPeriodo { periodo: string; vendas: number; descontos: number; baseSemImposto: number; imposto: number; taxasEntrega: number; total: number }
export interface RelatorioImpostos {
  desde: string
  ate: string
  agrupamento: 'dia' | 'mes'
  vendas: number
  subtotal: number
  descontos: number
  baseSemImposto: number
  impostos: number
  taxasEntrega: number
  total: number
  porTaxa: ImpostoTaxa[]
  porPeriodo: ImpostoPeriodo[]
}

export interface PedidoAnulado { id: number; numero: string; dataUtc: string; tipo: TipoPedido; mesa: string | null; por: string | null; motivo: string | null; valor: number; recibo: string | null }
export interface ItemAnulado { pedidoId: number; pedido: string; dataUtc: string; produto: string; quantidade: number; valor: number; por: string | null; motivo: string | null }
export interface PagamentoAnulado { pedidoId: number; pedido: string; dataUtc: string; metodo: string; valor: number; por: string | null; motivo: string | null; gorjeta?: number }
export interface RelatorioAnulacoes {
  desde: string
  ate: string
  pedidosCancelados: PedidoAnulado[]
  estornos: PedidoAnulado[]
  itensCancelados: ItemAnulado[]
  pagamentosAnulados: PagamentoAnulado[]
}

export interface FechoSessao {
  sessaoId: number
  terminal: string
  abertaPor: string
  fechadaPor: string | null
  abertaEmUtc: string
  fechadaEmUtc: string
  esperado: number
  contado: number
  diferenca: number
  observacoes: string | null
}
export interface DiferencaMetodo { metodo: string; esperado: number; contado: number; diferenca: number }
export interface RelatorioFinanceiro {
  desde: string
  ate: string
  totalVendas: number
  numeroPedidos: number
  impostos: number
  vendasSemImpostos: number
  custoEstimadoVendas: number
  despesas: number
  resultadoEstimado: number
  estornos: number
  pedidosEstornados: number
  comprasConfirmadas: number
  numeroCompras: number
  recebimentosPorMetodo: LinhaValor[]
  despesasPorCategoria: LinhaValor[]
  despesasPorMetodo: LinhaValor[]
  sessoesFechadas: FechoSessao[]
  diferencasPorMetodo: DiferencaMetodo[]
  sessoesAbertas: number
  metodologia: string
  /** Gorjetas recebidas (dos empregados; fora do resultado). */
  gorjetas?: number
  /** Consumo interno (fora das vendas): pedidos, valor de venda e custo (descontado do resultado). */
  consumosInternos?: number
  valorConsumoInterno?: number
  custoConsumoInterno?: number
}

export interface LinhaConsumo { rotulo: string; pedidos: number; valor: number; custo: number }
export interface ConsumoPedido {
  pedidoId: number; numero: string; dataUtc: string; tipo: string; quem: string | null; motivo: string | null; mesa: string | null
  registadoPor: string | null; valor: number; custo: number; itens: string
}
/** Consumo interno do período (pela data do fecho): não é venda. */
export interface RelatorioConsumoInterno {
  desde: string; ate: string; pedidos: number; valor: number; custo: number
  porTipo: LinhaConsumo[]; porPessoa: LinhaConsumo[]; porProduto: { produto: string; quantidade: number; valor: number; custo: number }[]
  porDia: LinhaConsumo[]; lista: ConsumoPedido[]; anulados: number; valorAnulado: number; limiteFuncionarioDia: number
}

/** Gorjeta de um pagamento (relatório «Gorjetas»). Empregado = garçom, responsável da conta ou quem recebeu. */
export interface GorjetaPagamento {
  pedidoId: number; pedido: string; dataUtc: string; mesa: string | null; empregado: string; metodo: string
  valorConta: number; gorjeta: number; recebidoPor: string | null; posto: string
}
export interface RelatorioGorjetas {
  desde: string; ate: string; total: number; pagamentos: number
  porEmpregado: LinhaValor[]; porMetodo: LinhaValor[]; porDia: VendaDia[]; lista: GorjetaPagamento[]
  /** Gorjetas ligadas agora nas configurações. */
  activas: boolean
}

/** Pedido pago com desconto dado no POS (relatório «Descontos»). */
export interface PedidoComDesconto {
  pedidoId: number; pedido: string; dataUtc: string; tipo: TipoPedido; mesa: string | null; cliente: string | null
  subtotal: number; desconto: number; percentagem: number; total: number; dadoPor: string | null
  /** Percentagem escrita no POS (ex.: «10%»), se o desconto foi dado em percentagem. */
  percentagemEscrita: string | null
}
export interface RelatorioDescontos {
  desde: string; ate: string; total: number; pedidos: number; vendasAntes: number
  porOperador: LinhaValor[]; lista: PedidoComDesconto[]; promocoes: number; linhasPromocao: number
}

export interface ArtigoValor { artigoId: number; codigo: string; artigo: string; unidade: string; quantidade: number; valor: number; armazem?: string | null }
export interface RelatorioStock {
  desde: string
  ate: string
  valorStockActual: number
  artigosActivos: number
  artigosAbaixoMinimo: number
  valorPorTipo: LinhaValor[]
  valorPorArmazem: LinhaValor[]
  movimentosPorTipo: { tipo: TipoMovimentoStock; movimentos: number; valor: number }[]
  consumo: ArtigoValor[]
  ajustesPerdas: ArtigoValor[]
  entradas: ArtigoValor[]
  comprasPorFornecedor: LinhaValor[]
  metodologia: string
}

export interface Dashboard {
  dia: string
  vendasHoje: number
  pedidosHoje: number
  ticketMedioHoje: number
  vendasOntem: number
  ultimos7Dias: VendaDia[]
  porMetodoHoje: LinhaValor[]
  topProdutosHoje: VendaProduto[]
  pedidosAbertos: number
  valorEmAberto: number
  itensCozinhaPendentes: number
  itensCozinhaEmPreparacao: number
  envioMaisAntigoPendenteUtc: string | null
  caixas: { sessaoId: number; terminal: string; operador: string; abertaEmUtc: string }[] | null
  stockBaixo: { artigoId: number; artigo: string; saldo: number; minimo: number; unidade: string }[] | null
  cancelamentosHoje: ResumoCancelamentos
  vendasMes: number
  pedidosMes: number
  /** Mês anterior, do dia 1 ao mesmo dia do mês. */
  vendasMesAnterior: number
}

export interface SessaoCaixaResumo {
  id: number
  terminal: string
  estado: EstadoSessaoCaixa
  abertaPor: string
  abertaEmUtc: string
  fechadaEmUtc: string | null
  fundoInicial: number
  totalDiferenca: number | null
}

// ---------- Relatórios de operação ----------

export interface LinhaValorQuantidade { nome: string; quantidade: number; valor: number }
export interface RelatorioContasPagar {
  desde: string; ate: string; hoje: string; totalEmDivida: number; totalVencido: number
  dividas: { fornecedorId: number; fornecedor: string; compras: number; emDivida: number; naoVencido: number; ate30: number; de31a60: number; de61a90: number; mais90: number }[]
  comprasEmAberto: { id: number; fornecedor: string; documento: string; data: string; vencimento: string | null; total: number; pago: number; emDivida: number; diasAtraso: number }[]
  pagoNoPeriodo: number
  pagamentos: { dataUtc: string; fornecedor: string; documento: string; metodo: string; referencia: string | null; valor: number; anulado: boolean }[]
  porMetodo: LinhaValorQuantidade[]
}
export interface RelatorioHoras {
  desde: string; ate: string; pedidos: number; valor: number
  porHora: { hora: number; pedidos: number; valor: number; valorMedio: number }[]
  porDiaSemana: { diaSemana: number; nome: string; pedidos: number; valor: number; dias: number; mediaPorDia: number }[]
  celulas: { diaSemana: number; hora: number; pedidos: number; valor: number }[]
  horaPico: number | null; diaPico: string | null
}
export type SituacaoCotacao = 'Aberta' | 'Expirada' | 'Convertida' | 'Anulada'
export interface RelatorioCotacoes {
  desde: string; ate: string; emitidas: number; valorEmitido: number; convertidas: number; valorConvertido: number; abertas: number; valorAberto: number
  expiradas: number; valorExpirado: number; anuladas: number; taxaConversao: number; diasMedioConversao: number | null; cortado: boolean
  linhas: { id: number; numero: string; emitidoEmUtc: string; validaAte: string | null; cliente: string; total: number; situacao: SituacaoCotacao; factura: string | null; diasAteConversao: number | null }[]
}
export interface LinhaTempo { nome: string; estacao: string | null; itens: number; mediaMinutos: number; maximoMinutos: number; atrasados: number }
export interface RelatorioCozinha {
  desde: string; ate: string; limiteMinutos: number; itens: number; mediaMinutos: number; medianaMinutos: number; atrasados: number; porTerminar: number
  porEstacao: LinhaTempo[]; porPrato: LinhaTempo[]
  maisLentos: { enviadoEmUtc: string; pedido: string; mesa: string | null; produto: string; estacao: string | null; minutos: number }[]
}
export interface RelatorioDelivery {
  desde: string; ate: string; pedidos: number; valor: number; taxaEntrega: number; cancelados: number; mediaMinutosEntrega: number | null
  porTipo: { tipo: 'TakeAway' | 'Delivery'; pedidos: number; pagos: number; valor: number; cancelados: number; mediaMinutos: number | null }[]
  porEstafeta: { estafeta: string; entregas: number; valor: number; taxaEntrega: number; mediaMinutos: number | null }[]
}
export interface LinhaMesaRelatorio { mesa: string; zona: string; pedidos: number; pessoas: number; valor: number; mediaMinutos: number; valorPorPessoa: number | null }
export interface RelatorioMesas {
  desde: string; ate: string; pedidos: number; pessoas: number; valor: number; mediaMinutos: number; valorPorPessoa: number | null
  porZona: LinhaMesaRelatorio[]; porMesa: LinhaMesaRelatorio[]
}
export interface RelatorioPontos {
  desde: string; ate: string; ganhos: number; usados: number; ajustes: number; estornos: number; saldoTotal: number; clientesComSaldo: number
  clientes: { clienteId: number; cliente: string; telefone: string | null; ganhos: number; usados: number; ajustes: number; estornos: number; saldo: number }[]
}
export type SituacaoReserva = 'Compareceu' | 'Faltou' | 'Cancelada' | 'PorVir'
export interface RelatorioReservas {
  desde: string; ate: string; reservas: number; pessoas: number; compareceram: number; faltaram: number; canceladas: number; porVir: number
  taxaComparencia: number | null; porDiaSemana: LinhaValorQuantidade[]; cortado: boolean
  linhas: { inicioUtc: string; cliente: string; telefone: string | null; pessoas: number; mesa: string | null; situacao: SituacaoReserva; motivo: string | null
    ambito?: AmbitoReserva; evento?: string | null; valorCombinado?: number | null; sinal?: number }[]
  /** Sem as canceladas. */
  porAmbito?: { ambito: AmbitoReserva; reservas: number; pessoas: number; valorCombinado: number; sinal: number }[] | null
}
export type TipoMovimentoSinal = 'Recebido' | 'Descontado' | 'DescontoAnulado' | 'Devolvido' | 'Retido'
export interface RelatorioSinais {
  desde: string; ate: string; recebido: number; descontado: number; devolvido: number; retido: number; porUsar: number; cortado: boolean
  porMetodo: LinhaValorQuantidade[]; porOperador: LinhaValorQuantidade[]
  reservasPorUsar: { reservaId: number; cliente: string; local: string; inicioUtc: string; estado: string; saldo: number }[]
  linhas: { dataUtc: string; tipo: TipoMovimentoSinal; reservaId: number; cliente: string; local: string; numero: string | null; metodo: string | null; pedido: string | null; motivo: string | null; operador: string; valor: number }[]
}

// ---------- Relatório Periódico (documentos emitidos dia a dia) ----------

/** VD, FT e NC contam na facturação (soma); RC, CT e RR (recibo de reserva) só aparecem. */
export type SeriePeriodica = 'VD' | 'FT' | 'NC' | 'RC' | 'CT' | 'RR'
export interface TotalPeriodico { documentos: number; semIva: number; iva: number; total: number }
export interface LinhaPeriodica {
  serie: SeriePeriodica; soma: boolean; quantidade: number; anulados: number; primeiro: string; ultimo: string; semIva: number; iva: number; total: number
}
export interface DocumentoPeriodico {
  dataUtc: string; serie: SeriePeriodica; numero: string; cliente: string; referencia: string | null; soma: boolean; anulado: boolean; semIva: number; iva: number; total: number
}
export interface DiaPeriodico { dia: string; total: TotalPeriodico; linhas: LinhaPeriodica[]; documentos: DocumentoPeriodico[] }
export interface RelatorioPeriodico { desde: string; ate: string; detalhado: boolean; total: TotalPeriodico; dias: DiaPeriodico[]; cortado: boolean }

// ---------- Vendas por posto e por zona ----------

export type AgrupamentoVendas = 'Posto' | 'Zona'
export interface TotaisGrupo { vendas: number; total: number; semIva: number; iva: number; descontos: number; media: number }
/** cruzado: as zonas vendidas no posto ou, por zona, os postos onde se pagou. */
export interface GrupoVendas {
  id: number; nome: string; totais: TotaisGrupo; metodos: { rotulo: string; valor: number; quantidade: number }[]; cruzado: { rotulo: string; valor: number; quantidade: number }[]
  dias: { dia: string; total: number; pedidos: number }[]; produtos: { codigo: string; produto: string; unidade: string; quantidade: number; total: number }[]
}
/** opcoes: os postos ou zonas que se podem escolher (id 0 = sem mesa); totalGeral: as vendas de todos. */
export interface RelatorioVendasGrupo {
  desde: string; ate: string; agrupamento: AgrupamentoVendas; totais: TotaisGrupo; grupos: GrupoVendas[]
  opcoes: { id: number; nome: string; escolhido: boolean }[]; filtrado: boolean; totalGeral: number
}

/** semEntrada: a conta ficou paga sem entrar dinheiro novo (factura a crédito, sinal de reserva, Cartão Evento). */
export interface RelatorioVendasPagamento {
  desde: string; ate: string; pagamentos: number; total: number; media: number; semEntrada: number
  tipos: {
    id: number; nome: string; semEntrada: boolean; pagamentos: number; total: number; media: number
    dias: { dia: string; total: number; pedidos: number }[]; postos: { rotulo: string; valor: number; quantidade: number }[]
  }[]
  opcoes: { id: number; nome: string; escolhido: boolean }[]; filtrado: boolean; totalGeral: number
  lista: Pagina<{ id: number; pedidoId: number; pedido: string; dataUtc: string; posto: string; tipo: string; referencia: string | null; valor: number }>
}

// ---------- Análise: engenharia do menu, comparação de períodos, custo teórico × real ----------

export type ClasseMenu = 'Estrela' | 'CavaloBatalha' | 'QuebraCabeca' | 'Cao' | 'SemCusto'
export interface ProdutoEngenharia {
  produtoId: number; codigo: string; produto: string; categoria: string; quantidade: number; receita: number; custo: number
  margem: number; margemUnitaria: number; mixPercentagem: number; mixMinimo: number; margemMediaCategoria: number; classe: ClasseMenu
}
export interface ResumoClasseMenu { classe: ClasseMenu; produtos: number; quantidade: number; receita: number; margem: number }
export interface RelatorioEngenhariaMenu {
  desde: string; ate: string; produtos: ProdutoEngenharia[]; porClasse: ResumoClasseMenu[]; receita: number; margem: number; metodologia: string
}

export type BaseComparacao = 'PeriodoAnterior' | 'AnoAnterior'
/** variacaoPercentagem null quando o anterior é zero (ou na margem em %, em que a variação vem em pontos). */
export interface LinhaComparacao {
  rotulo: string; actual: number; anterior: number; variacao: number; variacaoPercentagem: number | null; quantidadeActual: number; quantidadeAnterior: number
}
export interface RelatorioComparacao {
  desde: string; ate: string; desdeAnterior: string; ateAnterior: string; base: BaseComparacao
  indicadores: LinhaComparacao[]; porCategoria: LinhaComparacao[]; porTipo: LinhaComparacao[]; porMetodo: LinhaComparacao[]; produtos: LinhaComparacao[]
  metodologia: string
}

export interface ArtigoCustoReal {
  artigoId: number; codigo: string; artigo: string; unidade: string
  teorico: number; perdas: number; inventario: number; ajustes: number; real: number; desvio: number; desvioPercentagem: number | null
  valorTeorico: number; valorPerdas: number; valorInventario: number; valorAjustes: number; valorReal: number; valorDesvio: number; contado: boolean
}
export interface RelatorioCustoReal {
  desde: string; ate: string; armazem: string | null; receita: number
  custoTeorico: number; custoReal: number; desvio: number; custoTeoricoPercentagem: number | null; custoRealPercentagem: number | null
  inventariosConfirmados: number; artigosContados: number; artigos: ArtigoCustoReal[]; metodologia: string
}
