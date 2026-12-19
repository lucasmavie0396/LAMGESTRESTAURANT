import type { PedidoItem } from '../../types/api'

/** Valor aproximado da parte escolhida de uma linha (o servidor recalcula com as promoções e o desconto da conta). */
export const valorParte = (item: PedidoItem, q: number) => (item.quantidade > 0 ? (item.total / item.quantidade) * q : 0)
