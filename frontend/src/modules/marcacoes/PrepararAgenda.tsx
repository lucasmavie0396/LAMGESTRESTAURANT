import { useState } from 'react'
import { CalendarOff, Loader2, Pencil, Plus, Power, Search, Trash2 } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { BloqueioAgenda, HorarioProfissional, LugarAgenda, Pagina, Produto, Profissional, ServicoAgenda } from '../../types/api'
import { hojeIso, localParaUtc, somarDias } from '../../utils/datas'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { DIAS_SEMANA, duracaoTexto } from './agenda'

/** Ordem em que se mostram os dias: de segunda a domingo. */
const SEMANA = [1, 2, 3, 4, 5, 6, 0]

/** Preparação da agenda: serviços com duração, profissionais com horário e ausências. */
export function PrepararAgenda({ servicos, profissionais, lugares, aoMudar }: {
  servicos: ServicoAgenda[]
  profissionais: Profissional[]
  lugares: LugarAgenda[]
  aoMudar: () => Promise<unknown>
}) {
  return (
    <div className="grid items-start gap-4 lg:grid-cols-2">
      {lugares.length === 0 && (
        <div className="lg:col-span-2"><Alerta tipo="info" titulo="Sem lugares (cadeiras, salas)">Crie-os em Mesas → Gerir mesas e zonas, numa zona do tipo «Salão ou spa». Sem lugares, a agenda só controla os profissionais.</Alerta></div>
      )}
      <Servicos servicos={servicos} lugares={lugares} aoMudar={aoMudar} />
      <div className="space-y-4">
        <Profissionais profissionais={profissionais} servicos={servicos} aoMudar={aoMudar} />
        <Ausencias profissionais={profissionais} />
      </div>
    </div>
  )
}

function useGravar() {
  const avisos = useAvisos()
  const [aGravar, setAGravar] = useState(false)
  const gravar = async (accao: () => Promise<unknown>, sucesso: string) => {
    setAGravar(true)
    try {
      await accao()
      avisos.sucesso(sucesso)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }
  return { aGravar, gravar }
}

// ---------------- Serviços ----------------

function Servicos({ servicos, lugares, aoMudar }: { servicos: ServicoAgenda[]; lugares: LugarAgenda[]; aoMudar: () => Promise<unknown> }) {
  const { podeGravar } = useLigacao()
  const { aGravar, gravar } = useGravar()
  const [editar, setEditar] = useState<ServicoAgenda | 'novo' | null>(null)
  const retirar = (s: ServicoAgenda) => {
    if (!window.confirm(`Retirar ${s.nome} da agenda? O produto e o histórico mantêm-se.`)) return
    void gravar(async () => { await api.post(`/api/agenda/servicos/${s.id}/retirar`); await aoMudar() }, 'Serviço retirado da agenda.')
  }
  return (
    <section className="cartao p-4" aria-labelledby="tServicos">
      <div className="mb-3 flex items-center justify-between gap-2">
        <h2 id="tServicos" className="font-semibold">Serviços</h2>
        <button type="button" className="btn-primario min-h-9 px-3" disabled={!podeGravar} onClick={() => setEditar('novo')}><Plus className="h-4 w-4" aria-hidden /> Acrescentar serviço</button>
      </div>
      {servicos.length === 0 && <Vazio texto="Ainda não há serviços na agenda." />}
      <ul className="divide-y divide-slate-100 text-sm">
        {servicos.map((s) => (
          <li key={s.id} className="flex items-center gap-2 py-2">
            <div className="min-w-0 flex-1">
              <p className="font-medium" translate="no">{s.nome}</p>
              <p className="text-xs text-slate-500">
                <span>{duracaoTexto(s.duracaoMinutos)} · {formatarMoeda(s.preco)}</span> · {s.lugares.length === 0 ? <span>Qualquer lugar</span> : <span translate="no">{lugares.filter((l) => s.lugares.includes(l.id)).map((l) => l.nome).join(', ')}</span>}
              </p>
            </div>
            <button type="button" className="btn-icone" aria-label={`Editar ${s.nome}`} disabled={!podeGravar} onClick={() => setEditar(s)}><Pencil className="h-4 w-4" /></button>
            <button type="button" className="btn-icone" aria-label={`Retirar ${s.nome} da agenda`} disabled={!podeGravar || aGravar} onClick={() => retirar(s)}><Trash2 className="h-4 w-4" /></button>
          </li>
        ))}
      </ul>
      {editar && <FormServico servico={editar === 'novo' ? undefined : editar} jaNaAgenda={servicos.map((s) => s.produtoId)} lugares={lugares}
        aoFechar={(ok) => { setEditar(null); if (ok) void aoMudar() }} />}
    </section>
  )
}

function FormServico({ servico, jaNaAgenda, lugares, aoFechar }: { servico?: ServicoAgenda; jaNaAgenda: number[]; lugares: LugarAgenda[]; aoFechar: (ok?: boolean) => void }) {
  const [produto, setProduto] = useState<{ id: number; nome: string } | null>(servico ? { id: servico.produtoId, nome: servico.nome } : null)
  const [pesquisa, setPesquisa] = useState('')
  const atrasada = useAtraso(pesquisa.trim())
  const semProduto = produto === null
  const produtos = useDados(() => (semProduto ? api.get<Pagina<Produto>>('/api/produtos' + query({ pesquisa: atrasada, activo: true, tamanho: 30 })) : Promise.resolve(null)), [atrasada, semProduto])
  const [duracao, setDuracao] = useState(servico?.duracaoMinutos ?? 30)
  const [escolhidos, setEscolhidos] = useState<number[]>(servico?.lugares ?? [])
  const [erro, setErro] = useState<string | null>(null)
  const [aGravar, setAGravar] = useState(false)
  const guardar = async () => {
    if (!produto) return
    setErro(null)
    setAGravar(true)
    try {
      await api.put('/api/agenda/servicos', { produtoId: produto.id, duracaoMinutos: duracao, lugares: escolhidos })
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
      setAGravar(false)
    }
  }
  return (
    <Modal titulo={servico ? `Editar ${servico.nome}` : 'Serviço da agenda'} aoFechar={() => aoFechar()} rodape={<>
      <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
      <button type="button" className="btn-primario" disabled={aGravar || !produto} onClick={() => void guardar()}>{aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar</button>
    </>}>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        {produto ? (
          <div className="flex items-center justify-between gap-2">
            <p className="font-medium" translate="no">{produto.nome}</p>
            {!servico && <button type="button" className="btn-secundario min-h-9 px-3" onClick={() => setProduto(null)}>Trocar</button>}
          </div>
        ) : (
          <div>
            <p className="mb-2 text-sm text-slate-600">O serviço é um produto normal, com preço e imposto. Se ainda não existe, crie-o primeiro em Produtos.</p>
            <div className="relative">
              <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" aria-hidden />
              <input type="search" className="campo pl-9" aria-label="Pesquisar produto" placeholder="Nome ou código do produto…" value={pesquisa} onChange={(e) => setPesquisa(e.target.value)} />
            </div>
            {produtos.erro && <p className="mt-2 text-sm text-red-700">{produtos.erro}</p>}
            <ul className="mt-2 max-h-56 divide-y divide-slate-100 overflow-auto text-sm">
              {produtos.dados?.itens.filter((p) => !jaNaAgenda.includes(p.id)).map((p) => (
                <li key={p.id}>
                  <button type="button" className="flex min-h-11 w-full items-center justify-between px-2 text-left hover:bg-slate-50" onClick={() => setProduto({ id: p.id, nome: p.nome })}>
                    <span translate="no">{p.nome}</span> <span className="tabular-nums text-slate-500">{formatarMoeda(p.precoVenda)}</span>
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}
        <div className="w-48">
          <label htmlFor="sDur" className="rotulo">Duração (minutos)</label>
          <input id="sDur" type="number" className="campo" min={5} max={600} step={5} value={duracao || ''} onChange={(e) => setDuracao(Number(e.target.value) || 0)} />
        </div>
        {lugares.length > 0 && (
          <fieldset>
            <legend className="rotulo">Onde se faz (nenhum marcado = em qualquer lugar)</legend>
            <Escolhas opcoes={lugares} escolhidos={escolhidos} aoMudar={setEscolhidos} />
          </fieldset>
        )}
      </div>
    </Modal>
  )
}

function Escolhas({ opcoes, escolhidos, aoMudar }: { opcoes: { id: number; nome: string }[]; escolhidos: number[]; aoMudar: (ids: number[]) => void }) {
  return (
    <div className="flex flex-wrap gap-x-4 gap-y-2 text-sm">
      {opcoes.map((o) => (
        <label key={o.id} className="flex items-center gap-2">
          <input type="checkbox" className="h-4 w-4" checked={escolhidos.includes(o.id)} onChange={(e) => aoMudar(e.target.checked ? [...escolhidos, o.id] : escolhidos.filter((x) => x !== o.id))} />
          <span translate="no">{o.nome}</span>
        </label>
      ))}
    </div>
  )
}

// ---------------- Profissionais ----------------

function Profissionais({ profissionais, servicos, aoMudar }: { profissionais: Profissional[]; servicos: ServicoAgenda[]; aoMudar: () => Promise<unknown> }) {
  const { podeGravar } = useLigacao()
  const { aGravar, gravar } = useGravar()
  const [editar, setEditar] = useState<Profissional | 'novo' | null>(null)
  const alternar = (p: Profissional) => gravar(async () => {
    await api.post(`/api/agenda/profissionais/${p.id}/activo`, { activo: !p.activo })
    await aoMudar()
  }, p.activo ? 'Profissional desactivado.' : 'Profissional activado.')
  return (
    <section className="cartao p-4" aria-labelledby="tProfissionais">
      <div className="mb-3 flex items-center justify-between gap-2">
        <h2 id="tProfissionais" className="font-semibold">Profissionais</h2>
        <button type="button" className="btn-primario min-h-9 px-3" disabled={!podeGravar} onClick={() => setEditar('novo')}><Plus className="h-4 w-4" aria-hidden /> Novo profissional</button>
      </div>
      {profissionais.length === 0 && <Vazio texto="Ainda não há profissionais." />}
      <ul className="divide-y divide-slate-100 text-sm">
        {profissionais.map((p) => (
          <li key={p.id} className="flex items-center gap-2 py-2">
            <div className="min-w-0 flex-1">
              <p className="font-medium"><span translate="no">{p.nome}</span> {!p.activo && <Etiqueta cor="cinza">Inactivo</Etiqueta>}</p>
              <p className="flex flex-wrap gap-x-3 text-xs text-slate-500">
                {SEMANA.flatMap((d) => p.horarios.filter((h) => h.diaSemana === d)).map((h) => <span key={h.diaSemana}><span>{DIAS_SEMANA[h.diaSemana]}</span> {h.inicio}–{h.fim}</span>)}
              </p>
              <p className="text-xs text-slate-500">{p.servicos.length === 0 ? <span>Faz todos os serviços</span> : <span translate="no">{servicos.filter((s) => p.servicos.includes(s.id)).map((s) => s.nome).join(', ')}</span>}</p>
            </div>
            <button type="button" className="btn-icone" aria-label={`Editar ${p.nome}`} disabled={!podeGravar} onClick={() => setEditar(p)}><Pencil className="h-4 w-4" /></button>
            <button type="button" className="btn-icone" aria-label={`${p.activo ? 'Desactivar' : 'Activar'} ${p.nome}`} disabled={!podeGravar || aGravar} onClick={() => void alternar(p)}>
              <Power className={`h-4 w-4 ${p.activo ? 'text-red-600' : 'text-green-700'}`} />
            </button>
          </li>
        ))}
      </ul>
      {editar && <FormProfissional profissional={editar === 'novo' ? undefined : editar} ordem={profissionais.length + 1} servicos={servicos}
        aoFechar={(ok) => { setEditar(null); if (ok) void aoMudar() }} />}
    </section>
  )
}

function FormProfissional({ profissional, ordem, servicos, aoFechar }: { profissional?: Profissional; ordem: number; servicos: ServicoAgenda[]; aoFechar: (ok?: boolean) => void }) {
  const funcionarios = useDados(() => api.get<{ id: number; nome: string }[]>('/api/agenda/funcionarios'), [])
  const [nome, setNome] = useState(profissional?.nome ?? '')
  const [funcionarioId, setFuncionarioId] = useState<number | ''>(profissional?.funcionarioId ?? '')
  const [feitos, setFeitos] = useState<number[]>(profissional?.servicos ?? [])
  const [horarios, setHorarios] = useState<HorarioProfissional[]>(profissional?.horarios
    ?? [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, inicio: '08:00', fim: '17:00', pausaInicio: '12:00', pausaFim: '13:00' })))
  const [erro, setErro] = useState<string | null>(null)
  const [aGravar, setAGravar] = useState(false)
  const mudar = (dia: number, dados: Partial<HorarioProfissional>) => setHorarios((l) => l.map((h) => (h.diaSemana === dia ? { ...h, ...dados } : h)))
  const copiarPrimeiro = () => setHorarios((l) => {
    const modelo = SEMANA.map((d) => l.find((h) => h.diaSemana === d)).find((h) => h)
    return modelo ? l.map((h) => ({ ...modelo, diaSemana: h.diaSemana })) : l
  })
  const guardar = async () => {
    if (!nome.trim()) return setErro('Indique o nome do profissional.')
    setErro(null)
    setAGravar(true)
    const corpo = { nome: nome.trim(), funcionarioId: funcionarioId || null, ordem: profissional?.ordem ?? ordem, servicos: feitos, horarios, rowVersion: profissional?.rowVersion ?? null }
    try {
      if (profissional) await api.put(`/api/agenda/profissionais/${profissional.id}`, corpo)
      else await api.post('/api/agenda/profissionais', corpo)
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
      setAGravar(false)
    }
  }
  return (
    <Modal titulo={profissional ? `Editar ${profissional.nome}` : 'Novo profissional'} aoFechar={() => aoFechar()} largura="max-w-2xl" rodape={<>
      <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
      <button type="button" className="btn-primario" disabled={aGravar} onClick={() => void guardar()}>{aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar</button>
    </>}>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div className="grid gap-4 sm:grid-cols-2">
          <div><label htmlFor="pNome" className="rotulo">Nome</label><input id="pNome" className="campo" maxLength={150} value={nome} onChange={(e) => setNome(e.target.value)} /></div>
          <div>
            <label htmlFor="pFunc" className="rotulo">Funcionário (opcional)</label>
            <select id="pFunc" className="campo" value={funcionarioId} onChange={(e) => {
              setFuncionarioId(e.target.value ? Number(e.target.value) : '')
              if (!nome.trim()) setNome(funcionarios.dados?.find((f) => f.id === Number(e.target.value))?.nome ?? '')
            }}>
              <option value="">Nenhum</option>
              {funcionarios.dados?.map((f) => <option key={f.id} value={f.id}>{f.nome}</option>)}
            </select>
          </div>
        </div>
        {servicos.length > 0 && (
          <fieldset>
            <legend className="rotulo">Serviços que faz (nenhum marcado = todos)</legend>
            <Escolhas opcoes={servicos} escolhidos={feitos} aoMudar={setFeitos} />
          </fieldset>
        )}
        <fieldset className="space-y-1">
          <legend className="rotulo">Horário da semana</legend>
          <div className="hidden grid-cols-[7rem_repeat(4,1fr)] gap-2 text-xs text-slate-500 sm:grid" aria-hidden><span /><span>Entrada</span><span>Saída</span><span>Pausa de</span><span>Pausa até</span></div>
          {SEMANA.map((dia) => {
            const h = horarios.find((x) => x.diaSemana === dia)
            const d = DIAS_SEMANA[dia]
            return (
              <div key={dia} className="grid grid-cols-2 items-center gap-2 sm:grid-cols-[7rem_repeat(4,1fr)]">
                <label className="col-span-2 flex items-center gap-2 text-sm sm:col-span-1">
                  <input type="checkbox" className="h-4 w-4" checked={!!h} onChange={(e) => setHorarios((l) => (e.target.checked
                    ? [...l, { ...(l[0] ?? { inicio: '08:00', fim: '17:00', pausaInicio: null, pausaFim: null }), diaSemana: dia }] : l.filter((x) => x.diaSemana !== dia)))} /> {d}
                </label>
                {h ? (
                  <>
                    <input type="time" className="campo" aria-label={`${d}: entrada`} value={h.inicio} onChange={(e) => mudar(dia, { inicio: e.target.value })} />
                    <input type="time" className="campo" aria-label={`${d}: saída`} value={h.fim} onChange={(e) => mudar(dia, { fim: e.target.value })} />
                    <input type="time" className="campo" aria-label={`${d}: início da pausa`} value={h.pausaInicio ?? ''} onChange={(e) => mudar(dia, { pausaInicio: e.target.value || null })} />
                    <input type="time" className="campo" aria-label={`${d}: fim da pausa`} value={h.pausaFim ?? ''} onChange={(e) => mudar(dia, { pausaFim: e.target.value || null })} />
                  </>
                ) : <span className="text-sm text-slate-500 sm:col-span-4">Folga</span>}
              </div>
            )
          })}
          {horarios.length > 1 && <button type="button" className="btn-secundario mt-2 min-h-9 px-3" onClick={copiarPrimeiro}>Usar o horário do primeiro dia em todos</button>}
        </fieldset>
      </div>
    </Modal>
  )
}

// ---------------- Ausências ----------------

function Ausencias({ profissionais }: { profissionais: Profissional[] }) {
  const { podeGravar } = useLigacao()
  const { aGravar, gravar } = useGravar()
  const hoje = hojeIso()
  const lista = useDados(() => api.get<BloqueioAgenda[]>('/api/agenda/ausencias' + query({ desde: hoje, ate: somarDias(hoje, 90) })), [hoje])
  const activos = profissionais.filter((p) => p.activo)
  const [nova, setNova] = useState({ profissionalId: 0, desde: hoje, das: '00:00', ate: hoje, as: '23:59', motivo: '' })
  const completa = !!(nova.profissionalId && nova.desde && nova.ate && nova.das && nova.as)
  const registar = () => gravar(async () => {
    await api.post('/api/agenda/ausencias', {
      profissionalId: nova.profissionalId, inicioUtc: localParaUtc(nova.desde, nova.das), motivo: nova.motivo.trim() || null,
      // 23:59 = até ao fim do dia.
      fimUtc: nova.as === '23:59' ? localParaUtc(somarDias(nova.ate, 1), '00:00') : localParaUtc(nova.ate, nova.as),
    })
    setNova((n) => ({ ...n, profissionalId: 0, motivo: '' }))
    await lista.recarregar()
  }, 'Ausência registada.')
  return (
    <section className="cartao p-4" aria-labelledby="tAusencias">
      <h2 id="tAusencias" className="mb-3 font-semibold">Folgas, férias e ausências</h2>
      {activos.length > 0 && (
        <div className="grid gap-2 sm:grid-cols-4">
          <select className="campo sm:col-span-2" aria-label="Profissional ausente" value={nova.profissionalId || ''} onChange={(e) => setNova((n) => ({ ...n, profissionalId: Number(e.target.value) }))}>
            <option value="">Profissional…</option>
            {activos.map((p) => <option key={p.id} value={p.id}>{p.nome}</option>)}
          </select>
          <input className="campo sm:col-span-2" placeholder="Motivo (opcional)" aria-label="Motivo da ausência" maxLength={1000} value={nova.motivo} onChange={(e) => setNova((n) => ({ ...n, motivo: e.target.value }))} />
          <input type="date" className="campo" aria-label="Ausente desde (dia)" min={hoje} value={nova.desde} onChange={(e) => setNova((n) => ({ ...n, desde: e.target.value, ate: n.ate < e.target.value ? e.target.value : n.ate }))} />
          <input type="time" className="campo" aria-label="Ausente desde (hora)" value={nova.das} onChange={(e) => setNova((n) => ({ ...n, das: e.target.value }))} />
          <input type="date" className="campo" aria-label="Ausente até (dia)" min={nova.desde} value={nova.ate} onChange={(e) => setNova((n) => ({ ...n, ate: e.target.value }))} />
          <input type="time" className="campo" aria-label="Ausente até (hora)" value={nova.as} onChange={(e) => setNova((n) => ({ ...n, as: e.target.value }))} />
          <button type="button" className="btn-secundario sm:col-span-4" disabled={!podeGravar || aGravar || !completa} onClick={() => void registar()}>
            <CalendarOff className="h-4 w-4" aria-hidden /> Registar ausência
          </button>
        </div>
      )}
      {lista.erro && <div className="mt-3"><Alerta tipo="erro">{lista.erro}</Alerta></div>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <p className="mt-3 text-sm text-slate-500">Sem ausências nos próximos 90 dias.</p>}
      <ul className="mt-3 divide-y divide-slate-100 text-sm">
        {lista.dados?.map((a) => (
          <li key={a.id} className="flex items-center gap-2 py-2">
            <div className="flex-1">
              <p translate="no"><span className="font-medium">{a.profissional}</span>{a.motivo && ` · ${a.motivo}`}</p>
              <p className="text-xs tabular-nums text-slate-500">{formatarDataHora(a.inicioUtc)} – {formatarDataHora(a.fimUtc)}</p>
            </div>
            <button type="button" className="btn-secundario min-h-9 px-3" disabled={!podeGravar || aGravar} aria-label={`Anular a ausência de ${a.profissional}`}
              onClick={() => void gravar(async () => { await api.post(`/api/agenda/ausencias/${a.id}/anular`); await lista.recarregar() }, 'Ausência anulada.')}>Anular</button>
          </li>
        ))}
      </ul>
    </section>
  )
}
