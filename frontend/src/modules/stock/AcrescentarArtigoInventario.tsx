import { useRef, useState } from 'react'
import { Loader2, Plus } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { useAvisos } from '../../contexts/AvisosContext'
import { useAtraso } from '../../hooks/useAtraso'
import { useDados } from '../../hooks/useDados'
import type { Artigo, Pagina } from '../../types/api'
import { n3 } from './comum'

/** Procura um artigo e acrescenta-o à lista com a quantidade contada (Enter acrescenta e volta à pesquisa). */
export function AcrescentarArtigo({ armazemId, desactivado, aoAcrescentar }: {
  armazemId: number
  desactivado: boolean
  aoAcrescentar: (artigo: Artigo, quantidade: number) => Promise<boolean>
}) {
  const avisos = useAvisos()
  const [pesquisa, setPesquisa] = useState('')
  const [escolhido, setEscolhido] = useState<Artigo | null>(null)
  const [quantidade, setQuantidade] = useState('')
  const [aAcrescentar, setAAcrescentar] = useState(false)
  const campoPesquisa = useRef<HTMLInputElement>(null)
  const campoQuantidade = useRef<HTMLInputElement>(null)
  const atrasada = useAtraso(pesquisa)
  const resultados = useDados(
    () => (atrasada.trim() && !escolhido ? api.get<Pagina<Artigo>>('/api/stock/artigos' + query({ pesquisa: atrasada.trim(), activo: true, tamanho: 8 })) : Promise.resolve(null)),
    [atrasada, escolhido],
  )
  const saldo = (a: Artigo) => a.porArmazem.find((s) => s.armazemId === armazemId)?.quantidade ?? 0

  const escolher = (a: Artigo) => {
    setEscolhido(a)
    setPesquisa(a.nome)
    setTimeout(() => campoQuantidade.current?.focus(), 0)
  }

  const recomecar = () => {
    setEscolhido(null)
    setPesquisa('')
    setQuantidade('')
    setTimeout(() => campoPesquisa.current?.focus(), 0)
  }

  const acrescentar = async () => {
    if (!escolhido) return
    const valor = Number(quantidade.replace(',', '.'))
    if (quantidade.trim() === '' || !(valor >= 0)) {
      avisos.erro('Indique a quantidade contada (zero ou positiva).')
      campoQuantidade.current?.focus()
      return
    }
    setAAcrescentar(true)
    try {
      if (await aoAcrescentar(escolhido, valor)) recomecar()
    } finally {
      setAAcrescentar(false)
    }
  }

  return (
    <div className="flex flex-wrap items-end gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3">
      <div className="relative min-w-60 flex-1">
        <label htmlFor="invPesquisa" className="rotulo">Acrescentar artigo</label>
        <input id="invPesquisa" ref={campoPesquisa} type="search" className="campo" placeholder="Nome ou código…" autoComplete="off" autoFocus
          value={pesquisa} onChange={(e) => { setPesquisa(e.target.value); setEscolhido(null) }}
          onKeyDown={(e) => { if (e.key === 'Enter' && !escolhido && resultados.dados?.itens.length === 1) { e.preventDefault(); escolher(resultados.dados.itens[0]) } }} />
        {pesquisa.trim() && !escolhido && resultados.dados && (
          <ul className="absolute z-10 mt-1 max-h-64 w-full overflow-y-auto rounded-lg border border-slate-200 bg-superficie shadow-lg">
            {resultados.dados.itens.length === 0 && <li className="p-3 text-sm text-slate-500">Sem resultados.</li>}
            {resultados.dados.itens.map((a) => (
              <li key={a.id}>
                <button type="button" className="flex min-h-11 w-full items-center justify-between gap-3 px-3 text-left text-sm hover:bg-slate-50" onClick={() => escolher(a)}>
                  <span>{a.nome} <span className="text-xs text-slate-500">{a.codigo}</span></span>
                  <span className="whitespace-nowrap text-slate-500">{n3.format(saldo(a))} {a.unidade}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
      <div>
        <label htmlFor="invQuantidade" className="rotulo">Contado{escolhido ? ` (${escolhido.unidade})` : ''}</label>
        <input id="invQuantidade" ref={campoQuantidade} type="number" min={0} step="0.001" className="campo w-32 text-right" disabled={!escolhido}
          value={quantidade} onChange={(e) => setQuantidade(e.target.value)}
          onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); void acrescentar() } }} />
      </div>
      <button type="button" className="btn-primario" onClick={() => void acrescentar()} disabled={!escolhido || desactivado || aAcrescentar}>
        {aAcrescentar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Plus className="h-4 w-4" aria-hidden />} Acrescentar
      </button>
    </div>
  )
}
