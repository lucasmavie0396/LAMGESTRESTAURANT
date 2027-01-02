// Caixa e dia de operação. (reexportados por api.ts)

// ---------- Caixa ----------

export type EstadoSessaoCaixa = 'Aberta' | 'Fechada'
export type TipoMovimentoCaixa = 'Entrada' | 'Saida' | 'Despesa' | 'Reembolso'

export interface Terminal {
  id: number
  nome: string
  descricao: string | null
  activo: boolean
  sessaoAbertaId: number | null
  sessaoAbertaPor: string | null
  /** Número do posto usado pelo instalador do computador (atalho com ?posto=N). */
  numero: number | null
  /** Agente de impressão do posto (instalado com o LAMGest-Setup, modo Posto). */
  agenteRegistado?: boolean
  agenteVistoEmUtc?: string | null
  agenteVersao?: string | null
  agenteImpressoras?: string[] | null
}

export interface PostoPublico { numero: number; terminalId: number; nome: string }

export interface MetodoPagamento {
  id: number
  codigo: string
  nome: string
  permiteTroco: boolean
  exigeReferencia: boolean
  contaNaGaveta: boolean
  activo: boolean
  ordem: number
}

/** Producao = outro centro de produção (pastelaria, grelhados…). */
export type FuncaoImpressora = 'Caixa' | 'Bar' | 'Cozinha' | 'Producao' | 'Etiquetas'
/** Directo: o servidor imprime sem diálogo. Pdf: o documento abre em PDF no ecrã de quem o pediu. */
export type ModoImpressora = 'Directo' | 'Pdf'
/** Talões: pelo driver do Windows ou em ESC/POS directo (imagem ou texto), para impressoras com o driver «Generic / Text Only». */
export type EnvioImpressora = 'Driver' | 'EscPosImagem' | 'EscPosTexto'
export interface Impressora {
  id: number
  nome: string
  funcao: FuncaoImpressora
  /** Nome exacto da impressora no Windows do servidor (vazio em modo PDF sem impressora). */
  nomeWindows: string
  /** 58 ou 80 (talão) ou 210 (A4). */
  larguraPapelMm: number
  modo: ModoImpressora
  estacaoPreparacaoId: number | null
  estacao: string | null
  terminalId: number | null
  terminal: string | null
  activo: boolean
  ultimaImpressaoUtc: string | null
  ultimoErro: string | null
  /** Onde está instalada: null = Windows do servidor; senão o terminal (posto) com o agente de impressão. */
  postoId: number | null
  posto: string | null
  cortarPapel?: boolean
  abrirGaveta?: boolean
  /** Cozinha/Bar/Outro centro em impressão directa: apita ao imprimir um pedido. */
  bipPedido?: boolean
  tipoBip?: TipoBip
  /** 1 a 9. */
  vezesBip?: number
  /** Margens esquerda/direita (mm, 0 a 20); null = as do sistema. */
  margemEsquerdaMm?: number | null
  margemDireitaMm?: number | null
  envio?: EnvioImpressora
  /** ESC/POS directo: caracteres por linha (24 a 64); null = 32 em 58 mm, 48 em 80 mm. */
  colunas?: number | null
}

/** Interno: buzzer da impressora (ESC B). Gaveta: campainha ligada na ficha da gaveta. Star: impressoras Star (BEL). */
export type TipoBip = 'Interno' | 'Gaveta' | 'Star'

/** Servidor (postoId null) ou posto com as impressoras instaladas no seu Windows (enviadas pelo agente de impressão). */
export interface LocalImpressoras {
  postoId: number | null
  numero: number | null
  nome: string
  temAgente: boolean
  ligado: boolean
  vistoEmUtc: string | null
  versao: string | null
  impressoras: string[]
}

export interface ResumoMetodo {
  metodoPagamentoId: number
  metodo: string
  contaNaGaveta: boolean
  /** Tem de ser contado no fecho. */
  contar: boolean
  fundo: number
  // Fecho cego: vazios (null) enquanto a sessão está aberta; o servidor só os revela depois do fecho.
  recebimentos: number | null
  entradas: number | null
  saidas: number | null
  esperado: number | null
  contado: number | null
  diferenca: number | null
  /** Gorjetas recebidas por este método (contam no esperado). Vazio com a sessão aberta. */
  gorjetas?: number | null
}

export interface MovimentoCaixa {
  id: number
  tipo: TipoMovimentoCaixa
  metodo: string
  valor: number
  motivo: string
  utilizador: string | null
  dataUtc: string
}

export interface SessaoCaixa {
  id: number
  terminalId: number
  terminal: string
  estado: EstadoSessaoCaixa
  abertaPor: string
  abertaEmUtc: string
  fundoInicial: number
  observacoesAbertura: string | null
  fechadaPor: string | null
  fechadaEmUtc: string | null
  observacoesFecho: string | null
  pedidosPagos: number
  /** Vazios enquanto a sessão está aberta (fecho cego). */
  totalRecebido: number | null
  totalEsperado: number | null
  totalContado: number | null
  totalDiferenca: number | null
  porMetodo: ResumoMetodo[]
  movimentos: MovimentoCaixa[]
  rowVersion: string
  /** Gorjetas da sessão (todos os métodos). Vazio com a sessão aberta. */
  totalGorjetas?: number | null
}

// ---------- Dia de operação (Abrir Dia / Fechar Dia) ----------

export type EstadoDia = 'Aberto' | 'Fechado' | 'Anulado'
export interface DiaOperacao {
  id: number
  data: string
  estado: EstadoDia
  numero: string | null
  abertoPor: string
  abertoEmUtc: string
  fechadoPor: string | null
  fechadoEmUtc: string | null
  caixas: number
  caixasAbertos: number
  rowVersion: string
  /** Dia anulado por engano (sem caixas): quem, quando e porquê. */
  anuladoPor?: string | null
  anuladoEmUtc?: string | null
  motivoAnulacao?: string | null
  /** Dia criado e fechado depois da data (caixa esquecido aberto). */
  fechadoEmAtraso?: boolean
  /** Reaberto por engano (só o administrador): quantas vezes e a última. */
  reaberturas?: number
  reabertoPor?: string | null
  reabertoEmUtc?: string | null
  motivoReabertura?: string | null
}
/** Caixa aberto desde um dia anterior, fora de qualquer dia de operação; `dataOcupada`: esse dia já existe (fecha-se o caixa normalmente). */
export interface CaixaEmAtraso { sessaoId: number; terminal: string; abertaPor: string; abertaEmUtc: string; data: string; dataOcupada: boolean
  /** Mesas desse dia que passam para o seguinte, a confirmar por quem fecha (só com a opção ligada). */
  mesas?: ContaAbertaDia[] | null }
/** Conta ainda aberta no fecho do dia. `impede`: tem de ser recebida antes; `confirmar`: mesa que passa para o dia seguinte, se quem fecha confirmar. */
export interface ContaAbertaDia {
  pedidoId: number; numero: string; local: string; responsavel: string | null; total: number; pago: number; impede?: boolean; confirmar?: boolean
}
/** Fecho anterior de um dia reaberto. */
export interface FechoAnteriorDia {
  numero: string | null; fechadoEmUtc: string | null; fechadoPor: string | null; vendasLiquidas: number | null
  reabertoEmUtc: string; reabertoPor: string; motivo: string
}
/**
 * `exigir`: os caixas só abrem com o dia aberto. `hoje`: dia comercial em curso no servidor; `agoraUtc`: hora do servidor (para avisar
 * se o relógio estiver errado); `fimDiaComercial`: hora (0 a 8) a que termina o dia comercial.
 */
export interface EstadoDiaOperacao {
  exigir: boolean; aberto: DiaOperacao | null; ultimoFechado: DiaOperacao | null; hoje: string; agoraUtc: string; fimDiaComercial?: number
  caixasEmAtraso?: CaixaEmAtraso[] | null
}

/** Se o posto pode vender agora (dia comercial em curso): `bloqueio` é a razão quando não pode. */
export interface EstadoVendaDia { bloqueio: string | null; hoje: string }
export interface CaixaDoDia {
  sessaoId: number; terminal: string; operador: string; abertaEmUtc: string; fechadaEmUtc: string | null; aberta: boolean
  pedidos: number; recebido: number; fundo: number; esperado: number | null; contado: number | null; diferenca: number | null
  /** Caixa aberto que o utilizador pode contar e fechar a partir de «Fechar Dia». */
  podeFechar?: boolean
}
export interface ResumoDia {
  diaId: number; numero: string | null; data: string; estado: EstadoDia; abertoPor: string; abertoEmUtc: string; fechadoPor: string | null
  fechadoEmUtc: string | null; observacoes: string | null; pedidos: number; vendasBrutas: number; descontos: number; taxasEntrega: number
  vendasLiquidas: number; impostos: number; ticketMedio: number; totalRecebido: number; totalEntrado: number; totalSaido: number; diferenca: number | null
  caixas: CaixaDoDia[]
  metodos: { metodo: string; porCaixa: number[]; total: number }[]
  movimentos: { tipo: TipoMovimentoCaixa; quantidade: number; valor: number }[]
  categorias: { categoria: string; quantidade: number; total: number; produtos: { produto: string; quantidade: number; total: number }[] }[]
  controlo: {
    descontos: number; valorDescontos: number; itensAnulados: number; valorItensAnulados: number; estornos: number; valorEstornos: number
    pagamentosAnulados: number; valorPagamentosAnulados: number; pedidosEmAberto: number
  }
  pendencias: string[]
  /** Contas ainda abertas (no fecho, as que passam para o dia seguinte). */
  pedidosAbertos?: ContaAbertaDia[] | null
  /** Falso: os produtos vendidos estão escondidos pela configuração (Documentos e POS) e `categorias` vem vazia. */
  mostrarProdutos?: boolean
  /** Vendas por posto e por zona: só vêm com as opções do fecho ligadas (Documentos e POS). */
  porPosto?: { rotulo: string; valor: number; quantidade: number }[] | null
  /** Gorjetas do dia (não são vendas) e por empregado (a entregar). */
  gorjetas?: number
  gorjetasPorEmpregado?: { rotulo: string; valor: number; quantidade: number }[] | null
  /** Consumo interno do dia (não é venda). */
  consumoInterno?: { pedidos: number; valor: number; custo: number; porTipo: { rotulo: string; pedidos: number; valor: number; custo: number }[] } | null
  porZona?: { rotulo: string; valor: number; quantidade: number }[] | null
  /** Dia fechado depois da data, a partir de um caixa esquecido aberto. */
  fechadoEmAtraso?: boolean
  /** Fechos anteriores (o dia foi reaberto): este fecho substitui-os. */
  fechosAnteriores?: FechoAnteriorDia[] | null
  /** Sinais de reservas nos caixas do dia (não são vendas). */
  sinais?: { recebidos: number; valorRecebido: number; valorDevolvido: number; valorDescontado: number } | null
}
