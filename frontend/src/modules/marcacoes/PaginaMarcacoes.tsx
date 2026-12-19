import { useState } from 'react'
import { ChevronLeft, ChevronRight, Plus, Settings2 } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { ExportarLista } from '../../components/ExportarLista'
import { Alerta, Carregando, Etiqueta, Vazio } from '../../components/ui'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useEvento } from '../../contexts/TempoRealContext'
import { useDados } from '../../hooks/useDados'
import type { BloqueioAgenda, LugarAgenda, MarcacaoAgenda, Profissional, ServicoAgenda } from '../../types/api'
import { COLUNAS_MARCACOES } from '../../utils/colunasListas'
import { dataCurta, hojeIso, horaLocal, somarDias, utcParaLocal } from '../../utils/datas'
import { montarLista } from '../../utils/exportarLista'
import { formatarMoeda } from '../../utils/formatar'
import { COR_ESTADO, DIAS_SEMANA, diaSemana, inicioSemana, NOME_ESTADO, ocupaAgenda } from './agenda'
import { AgendaDia } from './AgendaDia'
import { AgendaSemana } from './AgendaSemana'
import { DetalheMarcacao } from './DetalheMarcacao'
import { FormMarcacao, type InicioMarcacao } from './FormMarcacao'
import { PrepararAgenda } from './PrepararAgenda'

type Vista = 'dia' | 'semana' | 'lista' | 'preparar'
const classeVista = (activa: boolean) => `flex min-h-11 items-center gap-2 rounded-full px-4 text-sm font-medium ${activa ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`

/** Agenda de marcações do salão ou spa. */
export function PaginaMarcacoes() {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const podeUsar = tem('marcacoes.gerir')
  const podePreparar = tem('marcacoes.preparar')
  const [vista, setVista] = useState<Vista>(podeUsar ? 'dia' : 'preparar')
  const [dia, setDia] = useState(hojeIso)
  const [profissionalId, setProfissionalId] = useState<number | null>(null)
  const [form, setForm] = useState<{ inicio: InicioMarcacao; marcacao?: MarcacaoAgenda } | null>(null)
  const [aberta, setAberta] = useState<MarcacaoAgenda | null>(null)

  const aPreparar = vista === 'preparar'
  const desde = vista === 'dia' ? dia : inicioSemana(dia)
  const ate = vista === 'dia' ? dia : somarDias(desde, 6)
  const servicos = useDados(() => api.get<ServicoAgenda[]>('/api/agenda/servicos'), [])
  const profissionais = useDados(() => api.get<Profissional[]>('/api/agenda/profissionais' + query({ incluirInactivos: true })), [])
  const lugares = useDados(() => api.get<LugarAgenda[]>('/api/agenda/lugares'), [])
  const lista = useDados(() => (podeUsar && !aPreparar ? api.get<MarcacaoAgenda[]>('/api/marcacoes' + query({ desde, ate, profissionalId })) : Promise.resolve(null)),
    [podeUsar, aPreparar, desde, ate, profissionalId])
  const ausencias = useDados(() => api.get<BloqueioAgenda[]>('/api/agenda/ausencias' + query({ desde: dia, ate: dia })), [dia, aPreparar])
  // Outro posto marcou, remarcou ou recebeu um cliente.
  useEvento('mesasAlteradas', () => void lista.recarregar())

  const marcacoes = lista.dados ?? []
  const validas = marcacoes.filter(ocupaAgenda)
  const activos = (profissionais.dados ?? []).filter((p) => p.activo)
  // Um profissional desactivado continua na coluna enquanto tiver serviços nesse dia.
  const colunas = (profissionais.dados ?? []).filter((p) => (profissionalId === null || p.id === profissionalId)
    && (p.activo || validas.some((m) => m.servicos.some((s) => s.profissionalId === p.id))))
  const pronto = servicos.dados && profissionais.dados && lugares.dados ? { servicos: servicos.dados, profissionais: profissionais.dados, lugares: lugares.dados } : null
  const porPreparar = !!pronto && (pronto.servicos.length === 0 || activos.length === 0)
  const podeMarcar = podeGravar && !!pronto && !porPreparar
  const erro = servicos.erro ?? profissionais.erro ?? lugares.erro ?? lista.erro
  const passo = vista === 'dia' ? 1 : 7

  return (
    <div className="mx-auto max-w-7xl space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">Marcações</h1>
        <div className="flex flex-wrap gap-2">
          {podeUsar && ([['dia', 'Dia'], ['semana', 'Semana'], ['lista', 'Lista']] as const).map(([v, t]) => (
            <button key={v} type="button" aria-pressed={vista === v} onClick={() => setVista(v)} className={classeVista(vista === v)}>{t}</button>
          ))}
          {podePreparar && (
            <button type="button" aria-pressed={aPreparar} onClick={() => setVista('preparar')} className={classeVista(aPreparar)}><Settings2 className="h-4 w-4" aria-hidden /> Serviços e profissionais</button>
          )}
          {podeUsar && !aPreparar && (
            <button type="button" className="btn-primario" disabled={!podeMarcar} onClick={() => setForm({ inicio: { dia: dia >= hojeIso() ? dia : hojeIso() } })}><Plus className="h-4 w-4" aria-hidden /> Nova marcação</button>
          )}
        </div>
      </div>
      {erro && <Alerta tipo="erro">{erro}</Alerta>}
      {porPreparar && !aPreparar && (
        <Alerta tipo="info" titulo="A agenda ainda não está preparada">Acrescente pelo menos um serviço e um profissional em «Serviços e profissionais» (precisa da permissão para preparar a agenda).</Alerta>
      )}
      {aPreparar && pronto && <PrepararAgenda {...pronto} aoMudar={() => Promise.all([servicos.recarregar(), profissionais.recarregar()])} />}
      {aPreparar && !pronto && !erro && <Carregando />}
      {!aPreparar && (
        <>
          <div className="flex flex-wrap items-center gap-2">
            <button type="button" className="btn-icone" aria-label={vista === 'dia' ? 'Dia anterior' : 'Semana anterior'} onClick={() => setDia((d) => somarDias(d, -passo))}><ChevronLeft className="h-5 w-5" /></button>
            <input type="date" className="campo w-44" value={dia} onChange={(e) => e.target.value && setDia(e.target.value)} aria-label="Dia" />
            <button type="button" className="btn-icone" aria-label={vista === 'dia' ? 'Dia seguinte' : 'Semana seguinte'} onClick={() => setDia((d) => somarDias(d, passo))}><ChevronRight className="h-5 w-5" /></button>
            {dia !== hojeIso() && <button type="button" className="btn-secundario min-h-9 px-3" onClick={() => setDia(hojeIso())}>Hoje</button>}
            <p className="flex gap-1 text-sm text-slate-600">
              <span>{vista === 'dia' ? DIAS_SEMANA[diaSemana(dia)] : `${dataCurta(desde)} – ${dataCurta(ate)}`}</span>·<span>{validas.length === 1 ? '1 marcação' : `${validas.length} marcações`}</span>
            </p>
            <div className="ml-auto flex items-center gap-2">
              <select className="campo w-52" aria-label="Filtrar por profissional" value={profissionalId ?? ''} onChange={(e) => setProfissionalId(e.target.value ? Number(e.target.value) : null)}>
                <option value="">Todos os profissionais</option>
                {activos.map((p) => <option key={p.id} value={p.id}>{p.nome}</option>)}
              </select>
              {vista === 'lista' && <ExportarLista desactivado={!lista.dados} obter={async () => montarLista(`marcacoes_${desde}_${ate}`, 'Marcações', [`De ${desde} a ${ate}`], COLUNAS_MARCACOES, marcacoes)} />}
            </div>
          </div>
          {!lista.dados && !erro && <Carregando />}
          {vista === 'dia' && lista.dados && colunas.length > 0 && (
            <AgendaDia dia={dia} profissionais={colunas} marcacoes={marcacoes} ausencias={ausencias.dados ?? []} podeMarcar={podeMarcar}
              aoMarcar={(p, hora) => setForm({ inicio: { dia, hora, profissionalId: p.id } })} aoAbrir={setAberta} />
          )}
          {vista === 'semana' && lista.dados && (
            <AgendaSemana inicio={desde} marcacoes={marcacoes} podeMarcar={podeMarcar} aoAbrir={setAberta} aoVerDia={(d) => { setDia(d); setVista('dia') }}
              aoMarcar={(d) => setForm({ inicio: { dia: d, profissionalId: profissionalId ?? undefined } })} />
          )}
          {vista === 'lista' && lista.dados && (marcacoes.length === 0 ? <Vazio texto="Sem marcações nesta semana." /> : <ListaMarcacoes marcacoes={marcacoes} aoAbrir={setAberta} />)}
        </>
      )}
      {aberta && !form && (
        <DetalheMarcacao marcacao={aberta} aoMudar={(m) => { setAberta(m); void lista.recarregar() }} aoFechar={() => setAberta(null)}
          aoRemarcar={() => setForm({ inicio: { dia }, marcacao: aberta })} />
      )}
      {form && pronto && (
        <FormMarcacao marcacao={form.marcacao} inicio={form.inicio} servicos={pronto.servicos} profissionais={activos} lugares={pronto.lugares}
          aoFechar={(guardada) => {
            setForm(null)
            if (!guardada) return
            setAberta(null)
            // Leva a agenda ao dia da marcação, para se ver onde ficou.
            setDia(utcParaLocal(guardada.inicioUtc).data)
            void lista.recarregar()
          }} />
      )}
    </div>
  )
}

function ListaMarcacoes({ marcacoes, aoAbrir }: { marcacoes: MarcacaoAgenda[]; aoAbrir: (m: MarcacaoAgenda) => void }) {
  return (
    <div className="cartao overflow-x-auto">
      <table className="w-full text-left text-sm">
        <thead className="bg-slate-50 text-slate-600">
          <tr>
            <th scope="col" className="px-4 py-3">Data</th>
            <th scope="col" className="px-4 py-3">Cliente</th>
            <th scope="col" className="px-4 py-3">Serviços</th>
            <th scope="col" className="px-4 py-3">Estado</th>
            <th scope="col" className="px-4 py-3 text-right">Total previsto</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100 tabular-nums">
          {marcacoes.map((m) => (
            <tr key={m.id} className="cursor-pointer hover:bg-slate-50" onClick={() => aoAbrir(m)}>
              <td className="px-4 py-2">{dataCurta(utcParaLocal(m.inicioUtc).data)} · {horaLocal(m.inicioUtc)}</td>
              <td className="px-4 py-2" translate="no"><button type="button" className="text-left font-medium hover:underline">{m.nomeCliente}</button>{m.telefone && <span className="block text-xs text-slate-500">{m.telefone}</span>}</td>
              <td className="px-4 py-2" translate="no">{m.servicos.map((s) => `${s.servico} (${s.profissional})`).join(', ')}</td>
              <td className="px-4 py-2"><Etiqueta cor={COR_ESTADO[m.estado]}>{NOME_ESTADO[m.estado]}</Etiqueta></td>
              <td className="px-4 py-2 text-right">{formatarMoeda(m.totalPrevisto)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
