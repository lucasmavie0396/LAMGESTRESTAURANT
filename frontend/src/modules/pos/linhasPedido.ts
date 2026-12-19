import type { PedidoItem } from '../../types/api'

/**
 * Um produto no ecrã do pedido: as linhas iguais (mesmo produto, preço, comentário, acompanhamentos e promoção) juntam-se numa só,
 * para o «+» depois do envio não encher o pedido. No servidor continuam separadas: cada envio tem o seu talão e estado na cozinha.
 */
export interface GrupoLinhas {
  chave: string
  linhas: PedidoItem[]
  /** A última linha ainda por enviar: é nela que o «−» e o «+» mexem primeiro. */
  porEnviar: PedidoItem | undefined
  enviadas: PedidoItem[]
  quantidade: number
  total: number
  desconto: number
}

const arredondar = (v: number, casas: number) => Number(v.toFixed(casas))
export const somaQuantidades = (linhas: PedidoItem[]) => arredondar(linhas.reduce((s, i) => s + i.quantidade, 0), 3)

const chaveLinha = (i: PedidoItem) => JSON.stringify([i.produtoId, i.nomeProduto, i.precoUnitario, i.unidade, i.observacoes ?? '', i.acompanhamentos ?? '', i.promocao ?? ''])

/** Agrupa pela ordem em que apareceram; as canceladas ficam à parte, juntas pelo motivo. */
export function agruparLinhas(itens: PedidoItem[]): GrupoLinhas[] {
  const grupos = new Map<string, PedidoItem[]>()
  for (const i of itens) {
    const chave = (i.cancelado ? `cancelado ${i.motivoCancelamento ?? ''} ` : '') + chaveLinha(i)
    grupos.set(chave, [...(grupos.get(chave) ?? []), i])
  }
  return [...grupos].map(([chave, linhas]) => ({
    chave,
    linhas,
    porEnviar: [...linhas].reverse().find((i) => !i.cancelado && i.estadoCozinha === 'NaoEnviado'),
    enviadas: linhas.filter((i) => !i.cancelado && i.estadoCozinha !== 'NaoEnviado'),
    quantidade: somaQuantidades(linhas),
    total: arredondar(linhas.reduce((s, i) => s + i.total, 0), 2),
    desconto: arredondar(linhas.reduce((s, i) => s + (i.desconto ?? 0), 0), 2),
  }))
}

/** Quanto se anula em cada linha enviada, a começar pela última (a que tem menos hipóteses de já estar feita). */
export function repartirAnulacao(enviadas: PedidoItem[], quantidade: number): { itemId: number; quantidade: number }[] {
  const partes: { itemId: number; quantidade: number }[] = []
  let falta = quantidade
  for (const i of [...enviadas].sort((a, b) => b.id - a.id)) {
    const aqui = arredondar(Math.min(falta, i.quantidade), 3)
    if (aqui <= 0) break
    partes.push({ itemId: i.id, quantidade: aqui })
    falta = arredondar(falta - aqui, 3)
  }
  return partes
}
