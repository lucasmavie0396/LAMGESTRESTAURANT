import type { Mesa, PedidoItem, Produto, TipoConsumoInterno, TipoPedido } from '../../types/api'

/** Nome do tipo de pedido no ecrã. */
export function nomeTipo(tipo: TipoPedido, mesa?: string | null) {
  return tipo === 'Mesa' ? `Mesa ${mesa}` : tipo === 'TakeAway' ? 'Take Away' : tipo === 'Balcao' ? 'Balcão' : 'Delivery'
}

/** Pedido novo ainda sem itens: só existe no servidor quando se adiciona o primeiro produto. */
export interface Rascunho {
  tipo: TipoPedido
  mesa?: Mesa
  nome?: string
  contacto?: string
  endereco?: string
  confirmarReservada?: boolean
  /** Chave de idempotência da criação: mantém-se até o pedido ser criado (reenvios não duplicam). */
  chave: string
}

/** Diálogo aberto no POS. */
export type Dialogo =
  | { tipo: 'mesa' }
  | { tipo: 'transferir' }
  /** Com `itens`: «Mover» só desse produto (as suas linhas). */
  | { tipo: 'separar'; itens?: PedidoItem[] }
  | { tipo: 'passar-mesa' }
  | { tipo: 'entrega'; pedido: 'TakeAway' | 'Delivery' }
  | { tipo: 'observacoes'; item: PedidoItem }
  | { tipo: 'comentario-pedido' }
  | { tipo: 'anular-item'; enviadas: PedidoItem[]; inicial: number }
  | { tipo: 'cancelar-pedido' }
  | { tipo: 'consumo-interno' }
  | { tipo: 'anular-consumo' }
  | { tipo: 'desconto' }
  | { tipo: 'pagamento' }
  | { tipo: 'pagamento-fatura' }
  | { tipo: 'abertos' }
  | { tipo: 'estorno' }
  | { tipo: 'cliente' }
  | { tipo: 'reservada'; mesa: Mesa }
  | { tipo: 'nome-mesa'; mesa: Mesa; confirmarReservada: boolean }
  | { tipo: 'nome-cliente' }
  | { tipo: 'quantidade'; produto: Produto }
  | { tipo: 'acompanhamentos'; produto: Produto; quantidade: number; preco?: number }
  | { tipo: 'preco'; produto: Produto; quantidade: number }
  | null

/** Tipos de consumo interno (pedido fechado sem pagamento). */
export const TIPOS_CONSUMO: { tipo: TipoConsumoInterno; texto: string; ajuda: string }[] = [
  { tipo: 'RefeicaoPessoal', texto: 'Refeição do pessoal', ajuda: 'Escolha o funcionário' },
  { tipo: 'OfertaCliente', texto: 'Oferta a cliente', ajuda: 'Indique o motivo' },
  { tipo: 'Gerencia', texto: 'Consumo da gerência', ajuda: 'Dono, gerente, sócios' },
  { tipo: 'Degustacao', texto: 'Degustação / prova', ajuda: 'Provar pratos novos, formação' },
  { tipo: 'Outro', texto: 'Outro', ajuda: 'Indique o motivo' },
]

export const nomeConsumo = (tipo: TipoConsumoInterno) => TIPOS_CONSUMO.find((t) => t.tipo === tipo)?.texto ?? tipo
