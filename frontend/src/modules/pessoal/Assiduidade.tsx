import { useRef, useState } from 'react'
import { CalendarX, Clock, Fingerprint, Loader2, Network, Pencil, PlugZap, Plus, RefreshCw, Upload } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { ExportarLista } from '../../components/ExportarLista'
import { Alerta, Carregando, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type {
  EstadoHoje, FolhaPonto, Funcionario, HorarioDia, HorarioFuncionario, LeitorAssiduidade, LeituraLeitorRede, MarcacaoAssiduidade, ResultadoImportacaoMarcacoes, SituacaoDia,
  TesteLeitorRede,
  TipoJustificacao,
} from '../../types/api'
import { dataCurta, hojeIso, horaLocal, somarDias } from '../../utils/datas'
import { formatarDataHora } from '../../utils/formatar'
import { montarLista } from '../../utils/exportarLista'
import { DialogoMotivo } from '../pos/Dialogos'

const DIAS = ['Segunda', 'Terça', 'Quarta', 'Quinta', 'Sexta', 'Sábado', 'Domingo']
const SITUACAO: Record<SituacaoDia, { texto: string; cor: 'verde' | 'azul' | 'cinza' | 'vermelho' | 'amarelo' }> = {
  Normal: { texto: 'Normal', cor: 'verde' }, Presente: { texto: 'Presente', cor: 'verde' }, Atraso: { texto: 'Atraso', cor: 'amarelo' },
  Incompleta: { texto: 'Falta a saída', cor: 'amarelo' }, Falta: { texto: 'Falta', cor: 'vermelho' }, Justificada: { texto: 'Justificada', cor: 'azul' },
  Folga: { texto: 'Folga', cor: 'cinza' }, SemHorario: { texto: 'Sem horário', cor: 'cinza' }, Futuro: { texto: '—', cor: 'cinza' },
}
const TIPOS_JUSTIFICACAO: [TipoJustificacao, string][] = [['Doenca', 'Doença'], ['Ferias', 'Férias'], ['Folga', 'Folga'], ['Outro', 'Outro']]
const horas = (min: number) => `${Math.floor(min / 60)}h${String(min % 60).padStart(2, '0')}`
const hora = (utc: string | null) => (utc ? horaLocal(utc) : '—')

type Vista = 'hoje' | 'folha' | 'marcacoes' | 'horarios' | 'leitores'

/** Funcionários → Assiduidade: leitores de impressão digital, marcações, horários, folha de ponto e correcções. */
export function Assiduidade() {
  const { tem } = useSessao()
  const [vista, setVista] = useState<Vista>('hoje')
  const vistas: [Vista, string][] = [['hoje', 'Hoje'], ['folha', 'Folha de ponto'], ['marcacoes', 'Marcações'], ['horarios', 'Horários'], ['leitores', 'Leitores']]
  return (
    <div className="space-y-4">
      <div role="radiogroup" aria-label="Vista da assiduidade" className="flex flex-wrap gap-1 rounded-lg bg-slate-100 p-1">
        {vistas.map(([v, t]) => (
          <button key={v} type="button" role="radio" aria-checked={vista === v} onClick={() => setVista(v)}
            className={`min-h-10 rounded-md px-3 text-sm font-medium ${vista === v ? 'bg-superficie text-primaria-700 shadow' : 'text-slate-600'}`}>{t}</button>
        ))}
      </div>
      {vista === 'hoje' && <Hoje />}
      {vista === 'folha' && <Folha podeCorrigir={tem('assiduidade.corrigir')} />}
      {vista === 'marcacoes' && <Marcacoes podeCorrigir={tem('assiduidade.corrigir')} />}
      {vista === 'horarios' && <Horarios podeCorrigir={tem('assiduidade.corrigir')} />}
      {vista === 'leitores' && <Leitores podeGerir={tem('configuracoes.gerir')} podeLer={tem('configuracoes.gerir') || tem('assiduidade.corrigir')} />}
    </div>
  )
}

function Hoje() {
  const lista = useDados(() => api.get<EstadoHoje[]>('/api/assiduidade/hoje'), [])
  if (lista.erro) return <Alerta tipo="erro">{lista.erro}</Alerta>
  if (!lista.dados) return <Carregando />
  if (lista.dados.length === 0) return <Vazio texto="Sem funcionários activos." />
  return (
    <section className="cartao p-4">
      <div className="mb-2 flex items-center justify-between"><h2 className="font-semibold">Hoje</h2>
        <button type="button" className="btn-secundario" onClick={() => void lista.recarregar()}>Actualizar</button></div>
      <table className="w-full text-left text-sm">
        <thead className="text-slate-600"><tr className="border-b border-slate-200">
          <th scope="col" className="py-2">Funcionário</th><th scope="col" className="py-2">Horário</th><th scope="col" className="py-2">Entrada</th>
          <th scope="col" className="py-2">Saída</th><th scope="col" className="py-2">Situação</th>
        </tr></thead>
        <tbody className="divide-y divide-slate-100 tabular-nums">
          {lista.dados.map((e) => (
            <tr key={e.funcionarioId}>
              <td className="py-1.5">{e.nome} <span className="text-xs text-slate-500">· {e.funcao}</span></td>
              <td className="py-1.5">{e.esperado ?? 'sem horário'}</td>
              <td className="py-1.5">{hora(e.entradaUtc)}</td><td className="py-1.5">{hora(e.saidaUtc)}</td>
              <td className="py-1.5"><Etiqueta cor={SITUACAO[e.situacao].cor}>{SITUACAO[e.situacao].texto}{e.minutosAtraso > 0 && ` ${e.minutosAtraso} min`}</Etiqueta></td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}

function Folha({ podeCorrigir }: { podeCorrigir: boolean }) {
  const [datas, setDatas] = useState({ desde: `${hojeIso().slice(0, 7)}-01`, ate: hojeIso() })
  const [funcionarioId, setFuncionarioId] = useState<number | null>(null)
  const funcionarios = useDados(() => api.get<Funcionario[]>('/api/funcionarios'), [])
  const folha = useDados(() => api.get<FolhaPonto>('/api/assiduidade/folha' + query({ ...datas, funcionarioId })), [datas.desde, datas.ate, funcionarioId])
  const [justificar, setJustificar] = useState<{ funcionarioId: number; data: string } | 'nova' | null>(null)

  return (
    <section className="cartao space-y-3 p-4">
      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm">De<input type="date" className="campo" value={datas.desde} max={datas.ate} onChange={(e) => setDatas((d) => ({ ...d, desde: e.target.value }))} /></label>
        <label className="text-sm">Até<input type="date" className="campo" value={datas.ate} min={datas.desde} onChange={(e) => setDatas((d) => ({ ...d, ate: e.target.value }))} /></label>
        <label className="text-sm">Funcionário
          <select className="campo" value={funcionarioId ?? ''} onChange={(e) => setFuncionarioId(e.target.value ? Number(e.target.value) : null)}>
            <option value="">Todos</option>
            {funcionarios.dados?.map((f) => <option key={f.id} value={f.id}>{f.nome}</option>)}
          </select></label>
        <div className="ml-auto flex gap-2">
          {podeCorrigir && <button type="button" className="btn-secundario" onClick={() => setJustificar('nova')}><CalendarX className="h-4 w-4" aria-hidden /> Justificar ausência</button>}
          <ExportarLista desactivado={!folha.dados} obter={async () => montarLista(`folha-ponto_${datas.desde}_${datas.ate}`, 'Folha de ponto', [`De ${datas.desde} a ${datas.ate}`],
            [
              { titulo: 'Funcionário', valor: (l: { f: string; d: FolhaPonto['funcionarios'][number]['dias'][number] }) => l.f },
              { titulo: 'Data', valor: (l) => dataCurta(l.d.data) }, { titulo: 'Horário', valor: (l) => l.d.esperado },
              { titulo: 'Entrada', valor: (l) => (l.d.entradaUtc ? horaLocal(l.d.entradaUtc) : null) }, { titulo: 'Saída', valor: (l) => (l.d.saidaUtc ? horaLocal(l.d.saidaUtc) : null) },
              { titulo: 'Situação', valor: (l) => SITUACAO[l.d.situacao].texto + (l.d.justificacao ? ` (${l.d.justificacao})` : '') },
              { titulo: 'Trabalhado (min)', valor: (l) => l.d.minutosTrabalhados }, { titulo: 'Atraso (min)', valor: (l) => l.d.minutosAtraso },
              { titulo: 'Saída antecipada (min)', valor: (l) => l.d.minutosSaidaAntecipada }, { titulo: 'Extra (min)', valor: (l) => l.d.minutosExtra },
            ],
            (folha.dados?.funcionarios ?? []).flatMap((f) => f.dias.filter((d) => d.situacao !== 'Futuro').map((d) => ({ f: f.nome, d }))))} />
        </div>
      </div>
      {folha.erro && <Alerta tipo="erro">{folha.erro}</Alerta>}
      {!folha.dados && !folha.erro && <Carregando />}
      {folha.dados?.funcionarios.map((f) => (
        <details key={f.funcionarioId} className="rounded-lg border border-slate-200 p-3" open={!!funcionarioId}>
          <summary className="cursor-pointer">
            <span className="font-medium">{f.nome}</span>{f.numeroLeitor ? '' : <span className="text-xs text-amber-700"> · sem número no leitor</span>}
            <span className="ml-2 text-sm text-slate-600 tabular-nums">
              {f.totais.diasTrabalhados} dias · {horas(f.totais.minutosTrabalhados)} trabalhadas · {f.totais.atrasos} atrasos ({f.totais.minutosAtraso} min)
              · <span className={f.totais.faltas > 0 ? 'text-red-700' : ''}>{f.totais.faltas} faltas</span> · {f.totais.justificadas} justificadas · extra {horas(f.totais.minutosExtra)}
            </span>
          </summary>
          <table className="mt-2 w-full text-left text-sm">
            <thead className="text-slate-600"><tr className="border-b border-slate-200">
              <th scope="col" className="py-1">Dia</th><th scope="col" className="py-1">Horário</th><th scope="col" className="py-1">Entrada</th><th scope="col" className="py-1">Saída</th>
              <th scope="col" className="py-1 text-right">Trabalhado</th><th scope="col" className="py-1">Situação</th><th scope="col" className="py-1" />
            </tr></thead>
            <tbody className="divide-y divide-slate-100 tabular-nums">
              {f.dias.filter((d) => d.situacao !== 'Futuro').map((d) => (
                <tr key={d.data}>
                  <td className="py-1">{dataCurta(d.data)}</td><td className="py-1">{d.esperado ?? '—'}</td>
                  <td className="py-1">{hora(d.entradaUtc)}</td><td className="py-1">{hora(d.saidaUtc)}</td>
                  <td className="py-1 text-right">{d.minutosTrabalhados ? horas(d.minutosTrabalhados) : '—'}</td>
                  <td className="py-1"><Etiqueta cor={SITUACAO[d.situacao].cor}>{SITUACAO[d.situacao].texto}{d.minutosAtraso > 0 && ` ${d.minutosAtraso} min`}{d.justificacao && ` (${d.justificacao})`}</Etiqueta></td>
                  <td className="py-1 text-right">{podeCorrigir && d.situacao === 'Falta' && (
                    <button type="button" className="text-xs text-primaria-700 hover:underline" onClick={() => setJustificar({ funcionarioId: f.funcionarioId, data: d.data })}>Justificar</button>
                  )}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      ))}
      {justificar && <Justificar funcionarios={funcionarios.dados ?? []} inicial={justificar === 'nova' ? null : justificar}
        aoFechar={(ok) => { setJustificar(null); if (ok) void folha.recarregar() }} />}
    </section>
  )
}

function Justificar({ funcionarios, inicial, aoFechar }: { funcionarios: Funcionario[]; inicial: { funcionarioId: number; data: string } | null; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [d, setD] = useState({ funcionarioId: inicial?.funcionarioId ?? funcionarios[0]?.id ?? 0, dataInicio: inicial?.data ?? hojeIso(), dataFim: inicial?.data ?? hojeIso(),
    tipo: 'Doenca' as TipoJustificacao, motivo: '' })
  const [aGuardar, setAGuardar] = useState(false)
  const guardar = async () => {
    setAGuardar(true)
    try {
      const r = await api.post<{ dias: number }>('/api/assiduidade/justificacoes', { ...d, motivo: d.motivo.trim() || null })
      avisos.sucesso(`${r.dias} dia(s) justificado(s).`)
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo="Justificar ausência" aoFechar={() => aoFechar()}
      rodape={<><button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !d.funcionarioId} onClick={() => void guardar()}>{aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Justificar</button></>}>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="text-sm sm:col-span-2">Funcionário<select className="campo" value={d.funcionarioId} onChange={(e) => setD((x) => ({ ...x, funcionarioId: Number(e.target.value) }))}>
          {funcionarios.map((f) => <option key={f.id} value={f.id}>{f.nome}</option>)}</select></label>
        <label className="text-sm">Do dia<input type="date" className="campo" value={d.dataInicio} onChange={(e) => setD((x) => ({ ...x, dataInicio: e.target.value }))} /></label>
        <label className="text-sm">Ao dia<input type="date" className="campo" min={d.dataInicio} value={d.dataFim} onChange={(e) => setD((x) => ({ ...x, dataFim: e.target.value }))} /></label>
        <label className="text-sm">Tipo<select className="campo" value={d.tipo} onChange={(e) => setD((x) => ({ ...x, tipo: e.target.value as TipoJustificacao }))}>
          {TIPOS_JUSTIFICACAO.map(([v, t]) => <option key={v} value={v}>{t}</option>)}</select></label>
        <label className="text-sm">Motivo (opcional)<input className="campo" maxLength={300} value={d.motivo} onChange={(e) => setD((x) => ({ ...x, motivo: e.target.value }))} /></label>
      </div>
    </Modal>
  )
}

function Marcacoes({ podeCorrigir }: { podeCorrigir: boolean }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [datas, setDatas] = useState({ desde: somarDias(hojeIso(), -1), ate: hojeIso() })
  const lista = useDados(() => api.get<MarcacaoAssiduidade[]>('/api/assiduidade/marcacoes' + query(datas)), [datas.desde, datas.ate])
  const funcionarios = useDados(() => api.get<Funcionario[]>('/api/funcionarios'), [])
  const [manual, setManual] = useState(false)
  const [anular, setAnular] = useState<MarcacaoAssiduidade | null>(null)
  const [aImportar, setAImportar] = useState(false)
  const entrada = useRef<HTMLInputElement>(null)

  const importar = async (ficheiro: File) => {
    setAImportar(true)
    try {
      const corpo = new FormData()
      corpo.append('ficheiro', ficheiro)
      const r = await api.post<ResultadoImportacaoMarcacoes>('/api/assiduidade/importar', corpo)
      avisos.sucesso(`${r.novas} marcações novas, ${r.repetidas} repetidas${r.semFuncionario ? `, ${r.semFuncionario} sem funcionário com esse número` : ''}.`)
      if (r.invalidas.length) avisos.erro(`Linhas não lidas: ${r.invalidas.slice(0, 3).join(' · ')}`)
      await lista.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAImportar(false)
      if (entrada.current) entrada.current.value = ''
    }
  }

  return (
    <section className="cartao space-y-3 p-4">
      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm">De<input type="date" className="campo" value={datas.desde} max={datas.ate} onChange={(e) => setDatas((d) => ({ ...d, desde: e.target.value }))} /></label>
        <label className="text-sm">Até<input type="date" className="campo" value={datas.ate} min={datas.desde} onChange={(e) => setDatas((d) => ({ ...d, ate: e.target.value }))} /></label>
        {podeCorrigir && (
          <div className="ml-auto flex gap-2">
            <input ref={entrada} type="file" accept=".csv,.txt,.dat" className="hidden" aria-label="Ficheiro de marcações" onChange={(e) => { const f = e.target.files?.[0]; if (f) void importar(f) }} />
            <button type="button" className="btn-secundario" disabled={!podeGravar || aImportar} onClick={() => entrada.current?.click()}>
              {aImportar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Upload className="h-4 w-4" aria-hidden />} Importar do leitor (ficheiro)
            </button>
            <button type="button" className="btn-primario" disabled={!podeGravar} onClick={() => setManual(true)}><Plus className="h-4 w-4" aria-hidden /> Marcação manual</button>
          </div>
        )}
      </div>
      {lista.erro && <Alerta tipo="erro">{lista.erro}</Alerta>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <Vazio texto="Sem marcações nestas datas." />}
      {!!lista.dados?.length && (
        <table className="w-full text-left text-sm">
          <thead className="text-slate-600"><tr className="border-b border-slate-200">
            <th scope="col" className="py-2">Data/hora</th><th scope="col" className="py-2">Funcionário</th><th scope="col" className="py-2">Origem</th><th scope="col" className="py-2" />
          </tr></thead>
          <tbody className="divide-y divide-slate-100 tabular-nums">
            {lista.dados.map((m) => (
              <tr key={m.id} className={m.anulada ? 'text-slate-400 line-through' : ''}>
                <td className="py-1.5">{formatarDataHora(m.dataUtc)}</td>
                <td className="py-1.5">{m.funcionario ?? <span className="text-amber-700">n.º {m.numeroLeitor} sem funcionário</span>}</td>
                <td className="py-1.5">{m.origem === 'Leitor' ? m.leitor : m.origem === 'Importacao' ? 'Ficheiro' : `Manual: ${m.motivo} (${m.utilizador})`}</td>
                <td className="py-1.5 text-right">{podeCorrigir && !m.anulada && <button type="button" className="text-xs text-red-700 hover:underline" onClick={() => setAnular(m)}>Anular</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {manual && <MarcacaoManual funcionarios={funcionarios.dados ?? []} aoFechar={(ok) => { setManual(false); if (ok) void lista.recarregar() }} />}
      {anular && <DialogoMotivo titulo="Anular marcação" texto="Anular" descricao="A marcação deixa de contar; fica registada (riscada) e na auditoria." aoFechar={() => setAnular(null)}
        aoConfirmar={async (motivo) => {
          try {
            await api.post(`/api/assiduidade/marcacoes/${anular.id}/anular`, { motivo })
            setAnular(null)
            await lista.recarregar()
          } catch (e) {
            avisos.erro(mensagemErro(e))
          }
        }} />}
    </section>
  )
}

function MarcacaoManual({ funcionarios, aoFechar }: { funcionarios: Funcionario[]; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const [d, setD] = useState({ funcionarioId: funcionarios[0]?.id ?? 0, dataHora: `${hojeIso()}T${new Date().toTimeString().slice(0, 5)}`, motivo: '' })
  const [aGuardar, setAGuardar] = useState(false)
  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.post('/api/assiduidade/marcacoes', { ...d, motivo: d.motivo.trim() })
      avisos.sucesso('Marcação registada.')
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo="Marcação manual" aoFechar={() => aoFechar()}
      rodape={<><button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || d.motivo.trim().length < 3 || !d.funcionarioId} onClick={() => void guardar()}>{aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Registar</button></>}>
      <div className="space-y-3">
        <label className="block text-sm">Funcionário<select className="campo" value={d.funcionarioId} onChange={(e) => setD((x) => ({ ...x, funcionarioId: Number(e.target.value) }))}>
          {funcionarios.map((f) => <option key={f.id} value={f.id}>{f.nome}</option>)}</select></label>
        <label className="block text-sm">Data e hora<input type="datetime-local" className="campo" value={d.dataHora} onChange={(e) => setD((x) => ({ ...x, dataHora: e.target.value }))} /></label>
        <label className="block text-sm">Motivo<input className="campo" maxLength={300} value={d.motivo} placeholder="Ex.: esqueceu-se de marcar a saída" onChange={(e) => setD((x) => ({ ...x, motivo: e.target.value }))} /></label>
      </div>
    </Modal>
  )
}

function Horarios({ podeCorrigir }: { podeCorrigir: boolean }) {
  const lista = useDados(() => api.get<HorarioFuncionario[]>('/api/assiduidade/horarios'), [])
  const [editar, setEditar] = useState<HorarioFuncionario | null>(null)
  if (lista.erro) return <Alerta tipo="erro">{lista.erro}</Alerta>
  if (!lista.dados) return <Carregando />
  return (
    <section className="cartao p-4">
      <p className="mb-2 text-sm text-slate-600">Número no leitor = o ID com que a impressão digital do funcionário foi registada no aparelho. A impressão digital fica só no leitor.</p>
      <ul className="divide-y divide-slate-100">
        {lista.dados.map((h) => (
          <li key={h.funcionarioId} className="flex flex-wrap items-center justify-between gap-2 py-2">
            <div>
              <p className="font-medium">{h.nome} <span className="text-sm text-slate-500">· leitor {h.numeroLeitor ?? <span className="text-amber-700">sem número</span>} · tolerância {h.toleranciaMinutos} min</span></p>
              <p className="text-sm text-slate-600">{h.dias.length === 0 ? 'Sem horário' : h.dias.map((d) => `${DIAS[d.diaSemana].slice(0, 3)} ${d.entrada}–${d.saida}`).join(' · ')}</p>
            </div>
            {podeCorrigir && <button type="button" className="btn-secundario" onClick={() => setEditar(h)}><Pencil className="h-4 w-4" aria-hidden /> Horário</button>}
          </li>
        ))}
      </ul>
      {editar && <EditarHorario horario={editar} aoFechar={(ok) => { setEditar(null); if (ok) void lista.recarregar() }} />}
    </section>
  )
}

function EditarHorario({ horario, aoFechar }: { horario: HorarioFuncionario; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const [numero, setNumero] = useState(horario.numeroLeitor ?? '')
  const [tolerancia, setTolerancia] = useState(String(horario.toleranciaMinutos))
  const [dias, setDias] = useState<(HorarioDia | null)[]>(DIAS.map((_, i) => horario.dias.find((d) => d.diaSemana === i) ?? null))
  const [aGuardar, setAGuardar] = useState(false)
  const mudar = (i: number, d: HorarioDia | null) => setDias((l) => l.map((x, j) => (j === i ? d : x)))
  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put(`/api/assiduidade/horarios/${horario.funcionarioId}`, { numeroLeitor: numero.trim() || null, toleranciaMinutos: Number(tolerancia) || 0, dias: dias.filter((d): d is HorarioDia => d !== null) })
      avisos.sucesso('Horário guardado.')
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={`Horário de ${horario.nome}`} aoFechar={() => aoFechar()} largura="max-w-2xl"
      rodape={<><button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar} onClick={() => void guardar()}>{aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar</button></>}>
      <div className="space-y-3">
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="text-sm"><Fingerprint className="mr-1 inline h-4 w-4" aria-hidden />Número no leitor<input className="campo" maxLength={20} value={numero} onChange={(e) => setNumero(e.target.value)} /></label>
          <label className="text-sm"><Clock className="mr-1 inline h-4 w-4" aria-hidden />Tolerância de atraso (min)<input type="number" min={0} max={120} className="campo" value={tolerancia} onChange={(e) => setTolerancia(e.target.value)} /></label>
        </div>
        <table className="w-full text-sm">
          <thead className="text-slate-600"><tr><th scope="col" className="text-left">Dia</th><th scope="col">Trabalha</th><th scope="col">Entrada</th><th scope="col">Saída</th><th scope="col">Intervalo (min)</th></tr></thead>
          <tbody>
            {DIAS.map((nome, i) => {
              const d = dias[i]
              return (
                <tr key={nome}>
                  <td className="py-1">{nome}</td>
                  <td className="text-center"><input type="checkbox" className="h-4 w-4" aria-label={`Trabalha ${nome}`} checked={!!d}
                    onChange={(e) => mudar(i, e.target.checked ? { diaSemana: i, entrada: '08:00', saida: '17:00', intervaloMinutos: 60 } : null)} /></td>
                  <td><input type="time" className="campo" disabled={!d} value={d?.entrada ?? ''} onChange={(e) => d && mudar(i, { ...d, entrada: e.target.value })} /></td>
                  <td><input type="time" className="campo" disabled={!d} value={d?.saida ?? ''} onChange={(e) => d && mudar(i, { ...d, saida: e.target.value })} /></td>
                  <td><input type="number" min={0} max={600} className="campo" disabled={!d} value={d?.intervaloMinutos ?? ''} onChange={(e) => d && mudar(i, { ...d, intervaloMinutos: Number(e.target.value) || 0 })} /></td>
                </tr>
              )
            })}
          </tbody>
        </table>
        <p className="text-xs text-slate-500">Saída menor que a entrada (ex.: 18:00–02:00) = turno da noite: conta no dia em que começa.</p>
      </div>
    </Modal>
  )
}

function Leitores({ podeGerir, podeLer }: { podeGerir: boolean; podeLer: boolean }) {
  const avisos = useAvisos()
  const lista = useDados(() => api.get<LeitorAssiduidade[]>('/api/assiduidade/leitores'), [])
  const [form, setForm] = useState<LeitorAssiduidade | 'novo' | null>(null)
  const [aTrabalhar, setATrabalhar] = useState<string | null>(null)
  const servidor = `${window.location.protocol === 'https:' ? 'http' : window.location.protocol.replace(':', '')}://${window.location.hostname}`

  const executar = async (chave: string, accao: () => Promise<void>) => {
    setATrabalhar(chave)
    try {
      await accao()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setATrabalhar(null)
      await lista.recarregar()
    }
  }
  const alterar = (l: LeitorAssiduidade, activo: boolean, nome = l.nome) => executar(`a${l.id}`, async () => {
    await api.put(`/api/assiduidade/leitores/${l.id}`, { nome, activo })
    avisos.sucesso(activo ? 'Leitor activado: as marcações dele passam a contar.' : 'Leitor desactivado.')
  })
  const ler = (l: LeitorAssiduidade) => executar(`l${l.id}`, async () => {
    const r = await api.post<LeituraLeitorRede>(`/api/assiduidade/leitores/${l.id}/ler`, {})
    avisos.sucesso(`${l.nome}: ${r.lidas} marcação(ões) no leitor, ${r.novas} nova(s).`)
  })
  const testar = (l: LeitorAssiduidade) => executar(`t${l.id}`, async () => {
    const r = await api.post<TesteLeitorRede>(`/api/assiduidade/leitores/${l.id}/testar`, {})
    const d = r.diferencaHoraSegundos
    const relogio = d === null ? '' : Math.abs(d) <= 120 ? ' · relógio certo' : ` · relógio ${d > 0 ? 'adiantado' : 'atrasado'} ${Math.round(Math.abs(d) / 60)} min: use «Acertar hora»`
    avisos.sucesso(`Ligado: ${r.info.modelo ?? 'leitor'} · n.º de série ${r.info.numeroSerie ?? '—'} · ${r.info.utilizadores} utilizador(es), ${r.info.registos} marcação(ões)${relogio}`)
  })
  const acertarHora = (l: LeitorAssiduidade) => executar(`h${l.id}`, async () => {
    await api.post(`/api/assiduidade/leitores/${l.id}/acertar-hora`, {})
    avisos.sucesso('Hora do leitor acertada pela do servidor.')
  })
  const girar = (chave: string) => aTrabalhar === chave && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />

  return (
    <section className="cartao space-y-3 p-4">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="max-w-3xl space-y-1 text-sm text-slate-600">
          <p><strong>Pela rede</strong>: o servidor liga-se ao IP do leitor (ZKTeco, porta 4370) e lê as marcações a cada 2 minutos. Dê ao leitor um IP fixo (no leitor: Menu → Comunicação → Ethernet, ou reserve-o no router).</p>
          <details>
            <summary className="cursor-pointer text-primaria-700">Leitor que envia sozinho (ADMS / Cloud Server) ou sem rede</summary>
            <p className="mt-1">No leitor: Menu → Comunicação → Cloud Server (ou ADMS): endereço do servidor <code>{servidor}</code>, porta <code>8080</code> (HTTP), HTTPS desligado.
              O leitor aparece aqui sozinho, inactivo: active-o para as marcações contarem. Leitores sem rede: exporte as marcações para uma pen e use
              «Importar do leitor (ficheiro)» em Marcações.</p>
          </details>
        </div>
        {podeGerir && <button type="button" className="btn-primario" onClick={() => setForm('novo')}><Plus className="h-4 w-4" aria-hidden /> Adicionar leitor por IP</button>}
      </div>
      {lista.erro && <Alerta tipo="erro">{lista.erro}</Alerta>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <Vazio texto="Nenhum leitor ainda." />}
      <ul className="divide-y divide-slate-100">
        {lista.dados?.map((l) => (
          <li key={l.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
            <div className="min-w-0">
              <p className="font-medium">{l.nome} {l.activo ? <Etiqueta cor="verde">Activo</Etiqueta> : <Etiqueta cor="amarelo">Inactivo</Etiqueta>}{' '}
                {l.modo === 'Rede' ? <Etiqueta cor="azul">Pela rede</Etiqueta> : <Etiqueta cor="cinza">Envia sozinho</Etiqueta>}</p>
              <p className="text-sm text-slate-600">
                {l.modo === 'Rede' ? `${l.enderecoIp}:${l.porta}${l.temChave ? ' · com palavra-passe' : ''}` : l.enderecoIp ?? ''}
                {l.modelo && ` · ${l.modelo}`} · n.º de série {l.numeroSerie} · {l.marcacoes} marcações
              </p>
              <p className="text-sm text-slate-600">
                {l.modo === 'Rede' ? <>Última leitura {l.ultimaLeituraUtc ? formatarDataHora(l.ultimaLeituraUtc) : '—'}</> : <>Último contacto {l.ultimoContactoUtc ? formatarDataHora(l.ultimoContactoUtc) : '—'}</>}
              </p>
              {l.ultimoErro && <p className="text-sm text-red-700">{l.ultimoErroUtc && `${formatarDataHora(l.ultimoErroUtc)}: `}{l.ultimoErro}</p>}
            </div>
            <div className="flex flex-wrap gap-2">
              {l.modo === 'Rede' && podeLer && (
                <button type="button" className="btn-secundario" disabled={aTrabalhar !== null || !l.activo} onClick={() => void ler(l)}>
                  {girar(`l${l.id}`) || <RefreshCw className="h-4 w-4" aria-hidden />} Ler agora</button>
              )}
              {l.modo === 'Rede' && podeGerir && (
                <>
                  <button type="button" className="btn-secundario" disabled={aTrabalhar !== null} onClick={() => void testar(l)}>
                    {girar(`t${l.id}`) || <PlugZap className="h-4 w-4" aria-hidden />} Testar ligação</button>
                  <button type="button" className="btn-secundario" disabled={aTrabalhar !== null} onClick={() => void acertarHora(l)}>
                    {girar(`h${l.id}`) || <Clock className="h-4 w-4" aria-hidden />} Acertar hora</button>
                  <button type="button" className="btn-secundario" onClick={() => setForm(l)}><Pencil className="h-4 w-4" aria-hidden /> Editar</button>
                </>
              )}
              {l.modo === 'Envio' && podeGerir && (
                <button type="button" className="btn-secundario" onClick={() => { const n = window.prompt('Nome do leitor (ex.: Entrada da cozinha)', l.nome); if (n?.trim()) void alterar(l, l.activo, n.trim()) }}>
                  <Pencil className="h-4 w-4" aria-hidden /> Nome</button>
              )}
              {podeGerir && (
                <button type="button" className={l.activo ? 'btn-secundario' : 'btn-primario'} disabled={aTrabalhar !== null} onClick={() => void alterar(l, !l.activo)}>
                  {girar(`a${l.id}`)} {l.activo ? 'Desactivar' : 'Activar'}</button>
              )}
            </div>
          </li>
        ))}
      </ul>
      {form && <FormLeitorRede leitor={form === 'novo' ? null : form} aoFechar={(ok) => { setForm(null); if (ok) void lista.recarregar() }} />}
    </section>
  )
}

/** Leitor pela rede: nome, IP, porta e palavra-passe de comunicação (Comm Key; na edição, vazio = manter a actual). */
function FormLeitorRede({ leitor, aoFechar }: { leitor: LeitorAssiduidade | null; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const [d, setD] = useState({ nome: leitor?.nome ?? '', ip: leitor?.enderecoIp ?? '', porta: String(leitor?.porta ?? 4370), chave: '' })
  const [semChave, setSemChave] = useState(false)
  const [aGuardar, setAGuardar] = useState(false)
  const chaveValida = d.chave === '' || /^\d{1,6}$/.test(d.chave)
  const guardar = async () => {
    setAGuardar(true)
    try {
      const chave = semChave ? 0 : d.chave === '' ? (leitor ? null : 0) : Number(d.chave)
      const corpo = { nome: d.nome.trim(), ip: d.ip.trim(), porta: Number(d.porta) || 4370, chaveComunicacao: chave }
      const r = leitor
        ? await api.put<LeitorAssiduidade>(`/api/assiduidade/leitores/${leitor.id}/rede`, corpo)
        : await api.post<LeitorAssiduidade>('/api/assiduidade/leitores/rede', corpo)
      if (r.ultimoErro) avisos.erro(`Leitor guardado, mas ainda sem ligação: ${r.ultimoErro}`)
      else avisos.sucesso(leitor ? 'Leitor guardado.' : `Leitor ligado${r.modelo ? ` (${r.modelo})` : ''}: as marcações passam a ser lidas a cada 2 minutos.`)
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={leitor ? `Editar ${leitor.nome}` : 'Adicionar leitor por IP'} aoFechar={() => aoFechar()}
      rodape={<><button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !d.nome.trim() || !d.ip.trim() || !chaveValida} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {leitor ? 'Guardar' : 'Ligar e guardar'}</button></>}>
      <div className="space-y-3">
        <label className="block text-sm">Nome<input className="campo" maxLength={100} value={d.nome} placeholder="Ex.: Entrada do pessoal" onChange={(e) => setD((x) => ({ ...x, nome: e.target.value }))} /></label>
        <div className="grid gap-3 sm:grid-cols-[1fr_8rem]">
          <label className="block text-sm"><Network className="mr-1 inline h-4 w-4" aria-hidden />Endereço IP do leitor
            <input className="campo" inputMode="decimal" maxLength={45} value={d.ip} placeholder="192.168.1.201" onChange={(e) => setD((x) => ({ ...x, ip: e.target.value }))} /></label>
          <label className="block text-sm">Porta<input type="number" min={1} max={65535} className="campo" value={d.porta} onChange={(e) => setD((x) => ({ ...x, porta: e.target.value }))} /></label>
        </div>
        <label className="block text-sm">Palavra-passe de comunicação (Comm Key)
          <input type="password" inputMode="numeric" autoComplete="off" className="campo" maxLength={6} disabled={semChave} value={d.chave}
            placeholder={leitor?.temChave ? 'Vazio = manter a actual' : 'Vazio = sem palavra-passe'} onChange={(e) => setD((x) => ({ ...x, chave: e.target.value }))} />
        </label>
        {!chaveValida && <p className="text-sm text-red-700">A palavra-passe de comunicação é um número até 6 algarismos.</p>}
        {leitor?.temChave && (
          <label className="flex items-center gap-2 text-sm"><input type="checkbox" className="h-4 w-4" checked={semChave} onChange={(e) => setSemChave(e.target.checked)} /> Tirar a palavra-passe</label>
        )}
        <p className="text-xs text-slate-500">Os dados ficam no leitor: o servidor só lê as marcações (nunca as apaga). A palavra-passe está no leitor em Menu → Comunicação → Comm Key (0 = sem).</p>
      </div>
    </Modal>
  )
}
