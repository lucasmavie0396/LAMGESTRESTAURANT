import type { CSSProperties } from 'react'
import type { Mesa, Reserva, TipoElementoPlanta } from '../types/api'

/** Quadrícula padrão da planta (igual à do servidor). */
export const COLUNAS_PADRAO = 24
export const LINHAS_PADRAO = 16
export const TAMANHO_PADRAO = 2

/** Retângulo de uma mesa na planta, em casas. */
export interface Retangulo { x: number; y: number; l: number; a: number }

export const sobrepoe = (p: Retangulo, q: Retangulo) => p.x < q.x + q.l && q.x < p.x + p.l && p.y < q.y + q.a && q.y < p.y + p.a

/** Posição e tamanho em percentagem da planta (a planta ajusta-se à largura disponível). */
export function estiloNaPlanta(r: Retangulo, colunas: number, linhas: number): CSSProperties {
  return {
    position: 'absolute',
    left: `${(r.x / colunas) * 100}%`,
    top: `${(r.y / linhas) * 100}%`,
    width: `${(r.l / colunas) * 100}%`,
    height: `${(r.a / linhas) * 100}%`,
  }
}

/** Fundo quadriculado da planta. */
export function estiloQuadricula(colunas: number, linhas: number, comLinhas: boolean): CSSProperties {
  return {
    position: 'relative',
    aspectRatio: `${colunas} / ${linhas}`,
    backgroundImage: comLinhas
      ? 'linear-gradient(to right, rgb(226 232 240) 1px, transparent 1px), linear-gradient(to bottom, rgb(226 232 240) 1px, transparent 1px)'
      : undefined,
    backgroundSize: comLinhas ? `calc(100% / ${colunas}) calc(100% / ${linhas})` : undefined,
  }
}

export const retanguloDe = (m: Mesa): Retangulo | null =>
  m.plantaX == null || m.plantaY == null ? null
    : { x: m.plantaX, y: m.plantaY, l: m.plantaLargura ?? TAMANHO_PADRAO, a: m.plantaAltura ?? TAMANHO_PADRAO }

/** Vista das mesas (lista ou planta da sala): a escolha fica neste aparelho; a lista é a vista por omissão. */
export type VistaMesas = 'lista' | 'planta'
const CHAVE_VISTA_MESAS = 'lamgest.vista-mesas'

export function lerVistaMesas(): VistaMesas {
  try { return window.localStorage.getItem(CHAVE_VISTA_MESAS) === 'planta' ? 'planta' : 'lista' } catch { return 'lista' }
}

export function guardarVistaMesas(v: VistaMesas) {
  try { window.localStorage.setItem(CHAVE_VISTA_MESAS, v) } catch { /* sem armazenamento: só nesta sessão */ }
}

/** Nome, tamanho ao acrescentar (casas) e aspecto de cada tipo de elemento da planta. */
export const TIPOS_ELEMENTO: Record<TipoElementoPlanta, { nome: string; l: number; a: number; rotulo: string; classe: string }> = {
  Parede: { nome: 'Parede', l: 6, a: 1, rotulo: '', classe: 'bg-slate-600' },
  Balcao: { nome: 'Balcão', l: 4, a: 1, rotulo: 'Balcão', classe: 'rounded bg-amber-700 text-white' },
  Porta: { nome: 'Porta', l: 2, a: 1, rotulo: 'Porta', classe: 'border-2 border-dashed border-amber-700 bg-amber-100 text-amber-900' },
  Janela: { nome: 'Janela', l: 3, a: 1, rotulo: '', classe: 'border-2 border-sky-500 bg-sky-100' },
  CasaBanho: { nome: 'Casa de banho', l: 3, a: 3, rotulo: 'WC', classe: 'rounded border-2 border-cyan-500 bg-cyan-50 text-cyan-800' },
  Cozinha: { nome: 'Cozinha', l: 4, a: 3, rotulo: 'Cozinha', classe: 'rounded border-2 border-orange-400 bg-orange-50 text-orange-800' },
  Planta: { nome: 'Planta (vaso)', l: 1, a: 1, rotulo: '', classe: 'rounded-full border-2 border-green-600 bg-green-300' },
  Texto: { nome: 'Texto', l: 4, a: 1, rotulo: '', classe: 'font-semibold text-slate-700' },
}

/** Reserva que ocupa a mesa à hora indicada: a dela, a da sua zona ou a de todo o estabelecimento (as canceladas e concluídas não contam). */
export function reservaNaHora(reservas: Reserva[], mesaId: number, instanteUtc: number, zonaId?: number): Reserva | undefined {
  return reservas.find((r) => {
    const cobre = r.ambito === 'Estabelecimento' || (r.ambito === 'Zona' ? r.zonaId === zonaId : r.mesaId === mesaId)
    if (!cobre || r.estado === 'Cancelada' || r.estado === 'Concluida') return false
    const inicio = new Date(r.inicioUtc).getTime()
    return instanteUtc >= inicio && instanteUtc < inicio + r.duracaoMinutos * 60_000
  })
}

/** Zona com as suas mesas, pela ordem em que as mesas vêm do servidor (ordem das zonas). */
export interface ZonaDasMesas { id: number; nome: string; mesas: Mesa[] }

export function zonasDasMesas(mesas: Mesa[]): ZonaDasMesas[] {
  const zonas = new Map<number, ZonaDasMesas>()
  for (const m of mesas) {
    const z = zonas.get(m.zonaId) ?? { id: m.zonaId, nome: m.zonaNome, mesas: [] }
    z.mesas.push(m)
    zonas.set(m.zonaId, z)
  }
  return [...zonas.values()]
}
