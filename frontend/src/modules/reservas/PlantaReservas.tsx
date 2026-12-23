import { useState } from 'react'
import type { Mesa, PlantaZona as Planta, Reserva } from '../../types/api'
import { horaLocal, localParaUtc } from '../../utils/datas'
import { COLUNAS_PADRAO, LINHAS_PADRAO, reservaNaHora } from '../../utils/planta'
import { PlantaZona } from '../mesas/PlantaMesas'

/**
 * Planta das reservas do dia a uma hora: as mesas reservadas (com o cliente e a hora) e as livres para reservar.
 * Tocar numa mesa livre abre uma nova reserva para ela, a essa hora.
 */
export function PlantaReservas({ dia, mesas, plantas, reservas, aoReservar }: {
  dia: string
  mesas: Mesa[]
  plantas: Planta[] | null
  reservas: Reserva[]
  aoReservar: (mesa: Mesa, hora: string) => void
}) {
  const [hora, setHora] = useState('19:00')
  const instante = new Date(localParaUtc(dia, hora)).getTime()
  const desenhadas = mesas.filter((m) => m.activo && m.plantaX != null)
  const zonas = [...new Map(desenhadas.map((m) => [m.zonaId, m.zonaNome])).entries()]

  return (
    <section className="cartao space-y-3 p-4" aria-label="Planta das reservas">
      <div className="flex flex-wrap items-center gap-3">
        <label htmlFor="horaPlanta" className="font-semibold">Mesas reservadas às</label>
        <input id="horaPlanta" type="time" step={900} className="campo w-32" value={hora} onChange={(e) => e.target.value && setHora(e.target.value)} />
        <span className="flex items-center gap-1.5 text-sm text-slate-600"><span className="h-3 w-3 rounded-full bg-amber-500" aria-hidden /> Reservada</span>
        <span className="flex items-center gap-1.5 text-sm text-slate-600"><span className="h-3 w-3 rounded-full bg-green-500" aria-hidden /> Livre (toque para reservar)</span>
      </div>
      {zonas.map(([zonaId, nome]) => {
        const daZona = desenhadas.filter((m) => m.zonaId === zonaId)
        return (
          <div key={zonaId}>
            <h3 className="mb-1 text-sm font-semibold text-slate-600">{nome}</h3>
            <PlantaZona mesas={daZona} colunas={daZona[0].zonaColunas ?? COLUNAS_PADRAO} linhas={daZona[0].zonaLinhas ?? LINHAS_PADRAO}
              planta={plantas?.find((p) => p.zonaId === zonaId)} rotulo={`Reservas em ${nome}`}
              mesa={(m, redonda) => {
                const r = reservaNaHora(reservas, m.id, instante, m.zonaId)
                const forma = redonda ? 'rounded-full' : 'rounded-lg'
                return r ? (
                  <div role="img" aria-label={`Mesa ${m.nome} reservada por ${r.nomeCliente} às ${horaLocal(r.inicioUtc)}`}
                    className={`flex h-full w-full flex-col items-center justify-center overflow-hidden border-2 border-amber-400 bg-amber-50 px-1 ${forma}`}>
                    <span className="font-bold leading-tight">{m.nome}</span>
                    <span className="max-w-full truncate text-xs">{horaLocal(r.inicioUtc)} {r.nomeCliente}</span>
                  </div>
                ) : (
                  <button type="button" aria-label={`Reservar a mesa ${m.nome} às ${hora}`} onClick={() => aoReservar(m, hora)}
                    className={`flex h-full w-full flex-col items-center justify-center overflow-hidden border-2 border-green-300 bg-green-50 px-1 hover:border-green-500 ${forma}`}>
                    <span className="font-bold leading-tight">{m.nome}</span>
                    <span className="text-xs">{m.capacidade} lugares</span>
                  </button>
                )
              }} />
          </div>
        )
      })}
    </section>
  )
}
