import type { BloqueioAgenda, MarcacaoAgenda, Profissional } from '../../types/api'
import { horaLocal, utcParaLocal } from '../../utils/datas'
import { atende, ausenciasDoDia, BLOCO_ESTADO, horaDe, limitesDoDia, minutoNoDia, minutosDe, NOME_ESTADO, ocupaAgenda } from './agenda'

/** Altura de um minuto, em píxeis (meia hora = 39 px: cabe um dedo). */
const PX = 1.3
const PASSO = 30

/** Agenda do dia: uma coluna por profissional. Tocar numa hora livre começa a marcação; tocar numa marcação abre-a. */
export function AgendaDia({ dia, profissionais, marcacoes, ausencias, podeMarcar, aoMarcar, aoAbrir }: {
  dia: string
  profissionais: Profissional[]
  marcacoes: MarcacaoAgenda[]
  ausencias: BloqueioAgenda[]
  podeMarcar: boolean
  aoMarcar: (profissional: Profissional, hora: string) => void
  aoAbrir: (m: MarcacaoAgenda) => void
}) {
  const { inicio, fim } = limitesDoDia(dia, profissionais, marcacoes)
  const passos = Array.from({ length: (fim - inicio) / PASSO }, (_, i) => inicio + i * PASSO)
  const altura = (fim - inicio) * PX
  const agora = utcParaLocal(new Date().toISOString())
  const minutoAgora = dia === agora.data ? minutosDe(agora.hora) : null
  const passou = (m: number) => dia < agora.data || (minutoAgora !== null && m < minutoAgora)

  return (
    <div className="cartao overflow-x-auto">
      <div className="flex min-w-max">
        <div className="sticky left-0 z-20 w-14 shrink-0 border-r border-slate-200 bg-superficie">
          <div className="h-11 border-b border-slate-200" />
          <div className="relative" style={{ height: altura }} aria-hidden>
            {passos.filter((m) => m % 60 === 0).map((m) => (
              <span key={m} className="absolute right-2 text-xs tabular-nums text-slate-500" style={{ top: (m - inicio) * PX + 2 }}>{horaDe(m)}</span>
            ))}
          </div>
        </div>
        {profissionais.map((p) => (
          <section key={p.id} aria-label={`Agenda de ${p.nome}`} className="w-48 min-w-48 flex-1 border-r border-slate-200 last:border-r-0">
            <h2 className="flex h-11 items-center justify-center truncate border-b border-slate-200 px-2 text-sm font-semibold" translate="no">{p.nome}</h2>
            <div className="relative" style={{ height: altura }}>
              {passos.map((m) => {
                const livre = atende(p, dia, m) && !passou(m)
                return (
                  <button key={m} type="button" disabled={!livre || !podeMarcar} onClick={() => aoMarcar(p, horaDe(m))}
                    aria-label={`Marcar com ${p.nome} às ${horaDe(m)}`} style={{ top: (m - inicio) * PX, height: PASSO * PX }}
                    className={`absolute inset-x-0 border-t ${m % 60 === 0 ? 'border-slate-200' : 'border-dashed border-slate-200'} ${livre ? 'hover:bg-primaria-50' : 'bg-slate-100'}`} />
                )
              })}
              {ausenciasDoDia(ausencias, p.id, dia).map((a) => {
                const de = Math.max(a.de, inicio)
                const ate = Math.min(a.ate, fim)
                return ate > de && (
                  <div key={a.id} className="absolute inset-x-1 z-10 overflow-hidden rounded bg-slate-300 px-2 py-1 text-xs text-slate-800" style={{ top: (de - inicio) * PX, height: (ate - de) * PX - 1 }}>
                    <span>Ausente</span> {a.motivo && <span translate="no">· {a.motivo}</span>}
                  </div>
                )
              })}
              {marcacoes.filter(ocupaAgenda).flatMap((m) => m.servicos.filter((s) => s.profissionalId === p.id).map((s) => {
                const de = minutoNoDia(s.inicioUtc, dia)
                const tamanho = (minutoNoDia(s.fimUtc, dia) - de) * PX
                return (
                  <button key={s.id} type="button" onClick={() => aoAbrir(m)} translate="no"
                    aria-label={`${m.nomeCliente}, ${s.servico}, ${horaLocal(s.inicioUtc)}, ${NOME_ESTADO[m.estado]}`}
                    className={`absolute inset-x-1 z-10 flex flex-col justify-start overflow-hidden rounded border-l-4 px-2 py-0.5 text-left text-xs leading-tight shadow-sm ${BLOCO_ESTADO[m.estado]}`}
                    style={{ top: (de - inicio) * PX, height: Math.max(tamanho - 1, 18) }}>
                    <span className="block truncate font-semibold">{horaLocal(s.inicioUtc)} {m.nomeCliente}</span>
                    {tamanho >= 36 && <span className="block truncate">{s.servico}</span>}
                    {tamanho >= 52 && s.lugar && <span className="block truncate opacity-80">{s.lugar}</span>}
                  </button>
                )
              }))}
              {minutoAgora !== null && minutoAgora >= inicio && minutoAgora <= fim && (
                <div className="pointer-events-none absolute inset-x-0 z-10 border-t-2 border-red-500" style={{ top: (minutoAgora - inicio) * PX }} aria-hidden />
              )}
            </div>
          </section>
        ))}
      </div>
    </div>
  )
}
