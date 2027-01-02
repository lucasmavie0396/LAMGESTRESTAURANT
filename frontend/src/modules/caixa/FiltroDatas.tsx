import { useState } from 'react'
import { X } from 'lucide-react'
import { dataCurta } from '../../utils/datas'
import { SEM_DATAS, type Datas } from './datasFiltro'

/** Vazia (sem limite desse lado) ou completa: ao escrever o ano à mão passa-se por «0002», «0020»… que ainda não é para pedir. */
const serve = (iso: string) => iso === '' || (iso >= '2000-01-01' && iso <= '2100-12-31')

/** Filtro opcional por datas dos históricos do Caixa. Sem datas mostra tudo; basta uma delas para «desde» ou «até» esse dia. */
export function FiltroDatas({ rotulo, aoMudar }: { rotulo: string; aoMudar: (d: Datas) => void }) {
  const [datas, setDatas] = useState(SEM_DATAS)
  const trocadas = !!datas.desde && !!datas.ate && serve(datas.desde) && serve(datas.ate) && datas.desde > datas.ate
  const mudar = (novas: Datas) => {
    setDatas(novas)
    // Datas a meio ou trocadas: a lista fica como estava até serem acertadas.
    if (serve(novas.desde) && serve(novas.ate) && !(novas.desde && novas.ate && novas.desde > novas.ate)) aoMudar(novas)
  }
  return (
    <div>
      <div role="group" aria-label={rotulo} className="flex flex-wrap items-end gap-2">
        <label className="text-sm">De<input type="date" className="campo" value={datas.desde} aria-invalid={trocadas}
          onChange={(e) => mudar({ ...datas, desde: e.target.value })} /></label>
        <label className="text-sm">Até<input type="date" className="campo" value={datas.ate} aria-invalid={trocadas}
          onChange={(e) => mudar({ ...datas, ate: e.target.value })} /></label>
        {(datas.desde || datas.ate) && (
          <button type="button" className="btn-secundario" onClick={() => mudar(SEM_DATAS)}><X className="h-4 w-4" aria-hidden /> Limpar datas</button>
        )}
      </div>
      {trocadas && <p role="alert" className="mt-1 text-sm text-red-700">{`A data «De» (${dataCurta(datas.desde)}) é posterior à data «Até» (${dataCurta(datas.ate)}).`}</p>}
    </div>
  )
}
