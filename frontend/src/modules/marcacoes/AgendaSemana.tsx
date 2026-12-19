import { Plus } from 'lucide-react'
import type { MarcacaoAgenda } from '../../types/api'
import { dataCurta, hojeIso, horaLocal, somarDias, utcParaLocal } from '../../utils/datas'
import { BLOCO_ESTADO, DIAS_SEMANA, diaSemana, NOME_ESTADO, ocupaAgenda } from './agenda'

/** Sete dias lado a lado, cada um com as suas marcações por ordem de hora. */
export function AgendaSemana({ inicio, marcacoes, podeMarcar, aoMarcar, aoAbrir, aoVerDia }: {
  inicio: string
  marcacoes: MarcacaoAgenda[]
  podeMarcar: boolean
  aoMarcar: (dia: string) => void
  aoAbrir: (m: MarcacaoAgenda) => void
  aoVerDia: (dia: string) => void
}) {
  const hoje = hojeIso()
  return (
    <div className="grid gap-2 md:grid-cols-7">
      {Array.from({ length: 7 }, (_, i) => somarDias(inicio, i)).map((dia) => {
        const doDia = marcacoes.filter((m) => ocupaAgenda(m) && utcParaLocal(m.inicioUtc).data === dia)
        return (
          <section key={dia} aria-label={`${DIAS_SEMANA[diaSemana(dia)]}, ${dataCurta(dia)}`} className={`cartao flex min-w-0 flex-col p-2 ${dia === hoje ? 'ring-2 ring-primaria-500' : ''}`}>
            <div className="mb-2 flex items-center justify-between">
              <button type="button" className="min-h-9 text-left text-sm hover:underline" onClick={() => aoVerDia(dia)}>
                <span className="font-semibold">{DIAS_SEMANA[diaSemana(dia)]}</span> <span className="block text-xs text-slate-500">{dataCurta(dia)}</span>
              </button>
              {podeMarcar && dia >= hoje && (
                <button type="button" className="btn-icone h-9 w-9" aria-label={`Nova marcação em ${dataCurta(dia)}`} onClick={() => aoMarcar(dia)}><Plus className="h-4 w-4" /></button>
              )}
            </div>
            <ul className="space-y-1">
              {doDia.map((m) => (
                <li key={m.id}>
                  <button type="button" onClick={() => aoAbrir(m)} translate="no" aria-label={`${m.nomeCliente}, ${horaLocal(m.inicioUtc)}, ${NOME_ESTADO[m.estado]}`}
                    className={`w-full overflow-hidden rounded border-l-4 px-2 py-1 text-left text-xs ${BLOCO_ESTADO[m.estado]}`}>
                    <span className="block truncate font-semibold">{horaLocal(m.inicioUtc)} {m.nomeCliente}</span>
                    <span className="block truncate">{m.servicos.map((s) => s.servico).join(', ')}</span>
                    <span className="block truncate opacity-80">{[...new Set(m.servicos.map((s) => s.profissional))].join(', ')}</span>
                  </button>
                </li>
              ))}
            </ul>
            {doDia.length === 0 && <p className="text-xs text-slate-500">Sem marcações.</p>}
          </section>
        )
      })}
    </div>
  )
}
