// Há uma venda aberta no ecrã POS? Enquanto houver, o tablet não propõe instalar a app nova (a instalação fecha a app).
import { useSyncExternalStore } from 'react'

let emCurso = false
const ouvintes = new Set<() => void>()

export function definirVendaEmCurso(valor: boolean) {
  if (emCurso === valor) return
  emCurso = valor
  ouvintes.forEach((f) => f())
}

const subscrever = (f: () => void) => { ouvintes.add(f); return () => { ouvintes.delete(f) } }
export const useVendaEmCurso = () => useSyncExternalStore(subscrever, () => emCurso)
