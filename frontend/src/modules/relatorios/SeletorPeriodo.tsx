import { useState } from 'react'
import type { Periodo } from './formato'

const ATALHOS: [Periodo, string][] = [['hoje', 'Hoje'], ['ontem', 'Ontem'], ['semana', 'Esta semana'], ['7dias', 'Últimos 7 dias'],
  ['mes', 'Este mês'], ['mesAnterior', 'Mês anterior'], ['ano', 'Este ano']]

/** Data completa: ao escrever o ano à mão passa-se por «0002», «0020»… que ainda não é para pedir ao servidor. */
const completa = (iso: string) => iso >= '2000-01-01'

/** Período do relatório: as datas «De» e «Até», sempre à vista para escolher à mão, e os atalhos que as preenchem. */
export function SeletorPeriodo({ periodo, desde, ate, aoEscolher, aoMudarDatas }: {
  periodo: Periodo; desde: string; ate: string
  aoEscolher: (p: Periodo) => void
  aoMudarDatas: (datas: { desde: string; ate: string }) => void
}) {
  // Enquanto as duas datas não formam um período válido ficam só aqui, e o relatório mantém-se no anterior.
  const [rascunho, setRascunho] = useState<{ desde: string; ate: string } | null>(null)
  const datas = rascunho ?? { desde, ate }
  const trocadas = completa(datas.desde) && completa(datas.ate) && datas.desde > datas.ate
  const mudar = (alteracao: Partial<typeof datas>) => {
    const novas = { ...datas, ...alteracao }
    const validas = completa(novas.desde) && completa(novas.ate) && novas.desde <= novas.ate
    setRascunho(validas ? null : novas)
    if (validas) aoMudarDatas(novas)
  }
  const manual = periodo === 'personalizado' || rascunho !== null
  return (
    <div className="space-y-2 print:hidden">
      <div className="flex flex-wrap items-end gap-2">
        <div role="group" aria-label="Datas do relatório" className="mr-2 flex items-end gap-2">
          <label className="text-sm">De<input type="date" className={`campo ${manual ? 'border-primaria-600' : ''}`} value={datas.desde} aria-invalid={trocadas}
            onChange={(e) => mudar({ desde: e.target.value })} /></label>
          <label className="text-sm">Até<input type="date" className={`campo ${manual ? 'border-primaria-600' : ''}`} value={datas.ate} aria-invalid={trocadas}
            onChange={(e) => mudar({ ate: e.target.value })} /></label>
        </div>
        {ATALHOS.map(([v, t]) => (
          <button key={v} type="button" aria-pressed={!manual && periodo === v} onClick={() => { setRascunho(null); aoEscolher(v) }}
            className={`min-h-11 rounded-full px-4 text-sm font-medium ${!manual && periodo === v ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>{t}</button>
        ))}
      </div>
      {trocadas && <p role="alert" className="text-sm text-red-700">A data «De» é posterior à data «Até». O relatório muda quando acertar as datas.</p>}
    </div>
  )
}
