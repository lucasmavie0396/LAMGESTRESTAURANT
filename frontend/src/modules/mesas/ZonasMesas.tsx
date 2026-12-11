import { ArrowLeft, LayoutGrid } from 'lucide-react'
import type { Mesa } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import type { ZonaDasMesas } from '../../utils/planta'

/**
 * Cartões das zonas (primeiro passo antes das mesas): nome, número de mesas e quantas estão livres, ocupadas e reservadas;
 * com <paramref name="mostrarTotal"/>, também o total em aberto.
 */
export function CartoesZonas({ zonas, aoEscolher, mostrarTotal }: {
  zonas: ZonaDasMesas[]
  aoEscolher: (zonaId: number) => void
  mostrarTotal?: boolean
}) {
  const conta = (mesas: Mesa[], estado: Mesa['estado']) => mesas.filter((m) => m.estado === estado).length
  return (
    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3" role="list" aria-label="Zonas">
      {zonas.map((z) => {
        const total = z.mesas.reduce((s, m) => s + (m.totalAberto ?? 0), 0)
        return (
          <button key={z.id} type="button" role="listitem" aria-label={`Zona ${z.nome}`} onClick={() => aoEscolher(z.id)}
            className="flex min-h-28 flex-col gap-2 rounded-xl border-2 border-slate-200 bg-superficie p-4 text-left hover:border-primaria-500">
            <span className="flex items-center gap-2 text-lg font-semibold">
              <LayoutGrid className="h-5 w-5 text-primaria-600" aria-hidden /> {z.nome}
            </span>
            <span className="text-sm text-slate-600">{z.mesas.length} {z.mesas.length === 1 ? 'mesa' : 'mesas'}</span>
            <span className="flex flex-wrap gap-3 text-sm">
              <span className="flex items-center gap-1.5"><span className="h-3 w-3 rounded-full bg-green-500" aria-hidden /> {conta(z.mesas, 'Livre')} livres</span>
              <span className="flex items-center gap-1.5"><span className="h-3 w-3 rounded-full bg-red-500" aria-hidden /> {conta(z.mesas, 'Ocupada')} ocupadas</span>
              {conta(z.mesas, 'Reservada') > 0 && (
                <span className="flex items-center gap-1.5"><span className="h-3 w-3 rounded-full bg-amber-500" aria-hidden /> {conta(z.mesas, 'Reservada')} reservadas</span>
              )}
            </span>
            {mostrarTotal && total > 0 && <span className="text-sm font-semibold tabular-nums">Em aberto: {formatarMoeda(total)}</span>}
          </button>
        )
      })}
    </div>
  )
}

/** Barra da zona escolhida: «← Zonas» para voltar aos cartões e as outras zonas para mudar com um toque. */
export function BarraZona({ zonas, zonaId, aoMudar, aoVoltar }: {
  zonas: ZonaDasMesas[]
  zonaId: number
  aoMudar: (zonaId: number) => void
  aoVoltar: () => void
}) {
  return (
    <div className="mb-3 flex flex-wrap items-center gap-2">
      <button type="button" className="btn-secundario min-h-10 px-3" onClick={aoVoltar}>
        <ArrowLeft className="h-4 w-4" aria-hidden /> Zonas
      </button>
      {zonas.map((z) => (
        <button key={z.id} type="button" aria-pressed={z.id === zonaId} onClick={() => aoMudar(z.id)}
          className={`min-h-10 rounded-full px-4 text-sm font-medium ${z.id === zonaId ? 'bg-primaria-600 text-white' : 'bg-superficie text-slate-700 ring-1 ring-slate-300'}`}>
          {z.nome}
        </button>
      ))}
    </div>
  )
}
