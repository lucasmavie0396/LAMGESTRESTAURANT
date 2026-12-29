// Pedidos em espera: anotados no tablet enquanto o servidor não responde e enviados, depois de revistos, quando ele volta.
// Ficam gravados no aparelho a cada toque (na app Android, no armazenamento da própria app; senão, no do navegador).

import { useSyncExternalStore } from 'react'
import { novaChaveIdempotencia } from '../api/cliente'
import { pda } from './pda'

export interface ItemEspera {
  produtoId: number
  nome: string
  quantidade: number
  /** Preço da cópia, só para mostrar um total aproximado: o servidor volta a calcular. */
  preco: number
  observacoes: string
  acompanhamentos: number[]
  acompanhamentosTexto: string
}

export interface PedidoEspera {
  /** Idempotency-Key: o servidor nunca lança a mesma chave duas vezes. */
  chave: string
  mesaId: number
  mesaNome: string
  /** Conta que estava aberta quando se anotou; null = a mesa estava livre. */
  pedidoId: number | null
  conta: string | null
  nomeEntrega: string
  itens: ItemEspera[]
  utilizadorId: number
  utilizador: string
  anotadoEmUtc: string
  /** Enviado sem se saber se entrou (a ligação caiu a meio): já não se altera, só se volta a enviar tal como está. */
  semResposta: boolean
  erro: string | null
}

/** Também lida pela app Android, para dizer quantos pedidos estão guardados enquanto não há servidor. */
export const CHAVE_ESPERA = 'lamgest.pedidos-espera'

function lerGuardados(): PedidoEspera[] {
  try {
    const texto = pda()?.ler?.(CHAVE_ESPERA) || window.localStorage.getItem(CHAVE_ESPERA)
    const lista = texto ? (JSON.parse(texto) as PedidoEspera[]) : []
    return Array.isArray(lista) ? lista : []
  } catch {
    return []
  }
}

let lista: PedidoEspera[] | null = null
const ouvintes = new Set<() => void>()

export const lerEspera = () => (lista ??= lerGuardados())

/** Grava no aparelho e só depois mostra; false = o aparelho não conseguiu gravar (nada muda no ecrã). */
function gravar(nova: PedidoEspera[]): boolean {
  const texto = JSON.stringify(nova)
  try {
    const p = pda()
    if (p?.guardar) {
      if (!p.guardar(CHAVE_ESPERA, texto)) return false
      window.localStorage.removeItem(CHAVE_ESPERA)
    } else window.localStorage.setItem(CHAVE_ESPERA, texto)
  } catch {
    return false
  }
  lista = nova
  ouvintes.forEach((o) => o())
  return true
}

/** Acrescenta ou substitui (mesma chave). Sem produtos, sai da lista. */
export function guardarEspera(p: PedidoEspera) {
  const actual = lerEspera()
  if (p.itens.length === 0) return gravar(actual.filter((x) => x.chave !== p.chave))
  return gravar(actual.some((x) => x.chave === p.chave) ? actual.map((x) => (x.chave === p.chave ? p : x)) : [...actual, p])
}

export const apagarEspera = (chave: string) => gravar(lerEspera().filter((x) => x.chave !== chave))

export function novaEspera(dados: Pick<PedidoEspera, 'mesaId' | 'mesaNome' | 'pedidoId' | 'conta' | 'utilizadorId' | 'utilizador'>): PedidoEspera {
  return { ...dados, chave: novaChaveIdempotencia(), nomeEntrega: '', itens: [], anotadoEmUtc: new Date().toISOString(), semResposta: false, erro: null }
}

/** Soma ao produto igual (sem observações e com os mesmos acompanhamentos) ou acrescenta uma linha. */
export function juntarProduto(itens: ItemEspera[], novo: ItemEspera): ItemEspera[] {
  const igual = itens.findIndex((i) => i.produtoId === novo.produtoId && !i.observacoes && !novo.observacoes
    && i.acompanhamentos.join() === novo.acompanhamentos.join() && i.quantidade + novo.quantidade <= 999)
  return igual < 0 ? [...itens, novo] : itens.map((i, n) => (n === igual ? { ...i, quantidade: i.quantidade + novo.quantidade } : i))
}

export const totalEspera = (p: Pick<PedidoEspera, 'itens'>) => p.itens.reduce((s, i) => s + i.preco * i.quantidade, 0)

function subscrever(ouvinte: () => void) {
  ouvintes.add(ouvinte)
  return () => { ouvintes.delete(ouvinte) }
}

export const usePedidosEspera = () => useSyncExternalStore(subscrever, lerEspera)

/** Só para os testes: volta a ler do armazenamento, como uma app acabada de abrir. */
export function reporEspera() {
  lista = null
}
