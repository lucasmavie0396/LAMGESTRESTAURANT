import { useState } from 'react'
import { Loader2, Plus, Trash2, UserCheck, X } from 'lucide-react'
import { api, novaChaveIdempotencia, query } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Cliente, LugarAgenda, MarcacaoAgenda, Pagina, Profissional, ServicoAgenda, Vaga } from '../../types/api'
import { hojeIso, horaLocal, localParaUtc, utcParaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { FormCliente } from '../clientes/PaginaClientes'
import { duracaoTexto, horaDe, minutosDe } from './agenda'
import { NotasSaudeCliente } from './MarcacoesCliente'

export interface InicioMarcacao { dia: string; hora?: string; profissionalId?: number }
interface Linha { chave: number; produtoId: number | ''; profissionalId: number | ''; lugarId: number | ''; duracao: number }

/** Nova marcação ou remarcação: cliente, serviços (seguidos), dia e hora, com as horas livres à vista. */
export function FormMarcacao({ marcacao, inicio, servicos, profissionais, lugares, aoFechar }: {
  marcacao?: MarcacaoAgenda
  inicio: InicioMarcacao
  servicos: ServicoAgenda[]
  profissionais: Profissional[]
  lugares: LugarAgenda[]
  aoFechar: (guardada?: MarcacaoAgenda) => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const { tem } = useSessao()
  const [chave] = useState(novaChaveIdempotencia)
  const actual = marcacao ? utcParaLocal(marcacao.inicioUtc) : null
  const [cliente, setCliente] = useState<{ id: number | null; nome: string; telefone: string }>(
    { id: marcacao?.clienteId ?? null, nome: marcacao?.nomeCliente ?? '', telefone: marcacao?.telefone ?? '' })
  const [novaFicha, setNovaFicha] = useState(false)
  const [dia, setDia] = useState(actual?.data ?? inicio.dia)
  const [hora, setHora] = useState(actual?.hora ?? inicio.hora ?? '')
  const [linhas, setLinhas] = useState<Linha[]>(() => marcacao
    ? marcacao.servicos.map((s, i) => ({
      chave: i, produtoId: s.produtoId, profissionalId: s.profissionalEscolhido ? s.profissionalId : '', lugarId: s.lugarId ?? '',
      duracao: Math.round((Date.parse(s.fimUtc) - Date.parse(s.inicioUtc)) / 60000),
    }))
    : [{ chave: 0, produtoId: '', profissionalId: inicio.profissionalId ?? '', lugarId: '', duracao: 0 }])
  const [observacoes, setObservacoes] = useState(marcacao?.observacoes ?? '')
  const [foraHorario, setForaHorario] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)

  // Fichas de clientes parecidas com o nome ou o telefone escrito (só enquanto não há ficha escolhida).
  const procura = useAtraso(cliente.id ? '' : (cliente.nome.trim() || cliente.telefone.trim()))
  const fichas = useDados(() => (procura.length >= 2 ? api.get<Pagina<Cliente>>('/api/clientes' + query({ pesquisa: procura, activo: true, tamanho: 5 })) : Promise.resolve(null)), [procura])

  const mudar = (chaveLinha: number, dados: Partial<Linha>) => setLinhas((l) => l.map((x) => (x.chave === chaveLinha ? { ...x, ...dados } : x)))
  const servicoDe = (l: Linha) => servicos.find((s) => s.produtoId === l.produtoId)
  const escolhidas = linhas.filter((l) => l.produtoId !== '')
  const corpoServicos = escolhidas.map((l) => ({
    produtoId: l.produtoId, profissionalId: l.profissionalId || null, lugarId: l.lugarId || null,
    duracaoMinutos: l.duracao && l.duracao !== servicoDe(l)?.duracaoMinutos ? l.duracao : null,
  }))
  const minutos = escolhidas.reduce((t, l) => t + l.duracao, 0)
  const total = escolhidas.reduce((t, l) => t + (servicoDe(l)?.preco ?? 0), 0)

  const pedidoVagas = useAtraso(escolhidas.length > 0 && dia ? JSON.stringify({ dia, servicos: corpoServicos, ignorarMarcacaoId: marcacao?.id ?? null }) : '')
  const vagas = useDados(() => (pedidoVagas ? api.post<Vaga[]>('/api/marcacoes/vagas', JSON.parse(pedidoVagas)) : Promise.resolve(null)), [pedidoVagas])

  const guardar = async () => {
    if (!cliente.nome.trim()) return setErro('Indique o nome do cliente.')
    if (escolhidas.length < linhas.length) return setErro('Escolha o serviço em cada linha.')
    if (!dia || !hora) return setErro('Escolha o dia e a hora.')
    setErro(null)
    setAGuardar(true)
    const corpo = {
      clienteId: cliente.id, nomeCliente: cliente.nome.trim(), telefone: cliente.telefone.trim() || null, inicioUtc: localParaUtc(dia, hora), servicos: corpoServicos,
      observacoes: observacoes.trim() || null, foraHorario, rowVersion: marcacao?.rowVersion ?? null,
    }
    try {
      const guardada = marcacao
        ? await api.put<MarcacaoAgenda>(`/api/marcacoes/${marcacao.id}`, corpo)
        : await api.post<MarcacaoAgenda>('/api/marcacoes', corpo, { 'Idempotency-Key': chave })
      avisos.sucesso(marcacao ? 'Marcação actualizada.' : 'Marcação registada.')
      aoFechar(guardada)
    } catch (e) {
      setErro(mensagemErro(e))
      void vagas.recarregar()
    } finally {
      setAGuardar(false)
    }
  }

  if (novaFicha) {
    return <FormCliente nomeInicial={cliente.nome} aoFechar={(c) => { if (c) setCliente({ id: c.id, nome: c.nome, telefone: c.telefone ?? '' }); setNovaFicha(false) }} />
  }

  return (
    <Modal titulo={marcacao ? `Remarcar ${marcacao.nomeCliente}` : 'Nova marcação'} aoFechar={() => aoFechar()} largura="max-w-3xl"
      rodape={<>
        {escolhidas.length > 0 && <p className="mr-auto self-center text-sm text-slate-600">{duracaoTexto(minutos)} · {formatarMoeda(total)}</p>}
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label htmlFor="mNome" className="rotulo">Nome do cliente</label>
            <input id="mNome" className="campo" maxLength={150} autoComplete="off" value={cliente.nome} readOnly={!!cliente.id} onChange={(e) => setCliente((c) => ({ ...c, nome: e.target.value }))} />
          </div>
          <div>
            <label htmlFor="mTel" className="rotulo">Telefone</label>
            <input id="mTel" type="tel" className="campo" maxLength={20} autoComplete="off" value={cliente.telefone} onChange={(e) => setCliente((c) => ({ ...c, telefone: e.target.value }))} />
          </div>
          <div className="text-sm sm:col-span-2">
            {cliente.id ? (
              <div className="flex flex-wrap items-center gap-2 text-green-800">
                <UserCheck className="h-4 w-4" aria-hidden /> <span>Cliente com ficha</span>
                <button type="button" className="btn-secundario min-h-8 px-2 text-xs" onClick={() => setCliente((c) => ({ ...c, id: null }))}><X className="h-3.5 w-3.5" aria-hidden /> Trocar de cliente</button>
              </div>
            ) : (
              <div className="flex flex-wrap items-center gap-2">
                {fichas.dados?.itens.map((c) => (
                  <button key={c.id} type="button" className="btn-secundario min-h-9 px-3 text-xs" onClick={() => setCliente({ id: c.id, nome: c.nome, telefone: c.telefone ?? cliente.telefone })}>
                    <span translate="no">{[c.nome, c.telefone].filter(Boolean).join(' · ')}</span>
                  </button>
                ))}
                {tem('clientes.gerir') && (
                  <button type="button" className="btn-secundario min-h-9 px-3 text-xs" onClick={() => setNovaFicha(true)}><Plus className="h-3.5 w-3.5" aria-hidden /> Criar ficha do cliente</button>
                )}
                <span className="text-slate-500">Com ficha, as visitas ficam no histórico do cliente.</span>
              </div>
            )}
          </div>
        </div>
        {cliente.id && <NotasSaudeCliente clienteId={cliente.id} soLeitura />}

        <fieldset className="space-y-2">
          <legend className="rotulo">Serviços, pela ordem em que se fazem</legend>
          {linhas.map((l, i) => {
            const s = servicoDe(l)
            const quem = profissionais.filter((p) => !s || p.servicos.length === 0 || p.servicos.includes(s.id))
            const onde = lugares.filter((x) => !s || s.lugares.length === 0 || s.lugares.includes(x.id))
            return (
              <div key={l.chave} className="grid items-center gap-2 rounded-lg bg-slate-50 p-2 sm:grid-cols-[2fr_1.4fr_1.2fr_6rem_auto]">
                <select className="campo" aria-label={`Serviço ${i + 1}`} value={l.produtoId} onChange={(e) => {
                  const novo = servicos.find((x) => x.produtoId === Number(e.target.value))
                  const p = profissionais.find((x) => x.id === l.profissionalId)
                  mudar(l.chave, {
                    produtoId: novo?.produtoId ?? '', duracao: novo?.duracaoMinutos ?? 0,
                    profissionalId: novo && p && p.servicos.length > 0 && !p.servicos.includes(novo.id) ? '' : l.profissionalId,
                    lugarId: novo && l.lugarId && novo.lugares.length > 0 && !novo.lugares.includes(l.lugarId) ? '' : l.lugarId,
                  })
                }}>
                  <option value="">Escolha o serviço…</option>
                  {marcacao && l.produtoId !== '' && !s && <option value={l.produtoId}>{marcacao.servicos.find((x) => x.produtoId === l.produtoId)?.servico}</option>}
                  {servicos.map((x) => <option key={x.id} value={x.produtoId}>{x.nome} · {duracaoTexto(x.duracaoMinutos)}</option>)}
                </select>
                <select className="campo" aria-label={`Profissional do serviço ${i + 1}`} value={l.profissionalId} onChange={(e) => mudar(l.chave, { profissionalId: e.target.value ? Number(e.target.value) : '' })}>
                  <option value="">Quem estiver livre</option>
                  {quem.map((p) => <option key={p.id} value={p.id}>{p.nome}</option>)}
                </select>
                <select className="campo" aria-label={`Lugar do serviço ${i + 1}`} value={l.lugarId} onChange={(e) => mudar(l.chave, { lugarId: e.target.value ? Number(e.target.value) : '' })}>
                  <option value="">Lugar livre</option>
                  {onde.map((x) => <option key={x.id} value={x.id}>{x.nome}</option>)}
                </select>
                <input type="number" className="campo" min={5} max={600} step={5} aria-label={`Duração do serviço ${i + 1} (minutos)`} value={l.duracao || ''} disabled={!s}
                  onChange={(e) => mudar(l.chave, { duracao: Number(e.target.value) || 0 })} />
                <button type="button" className="btn-icone" aria-label={`Retirar serviço ${i + 1}`} disabled={linhas.length === 1} onClick={() => setLinhas((x) => x.filter((y) => y.chave !== l.chave))}>
                  <Trash2 className="h-4 w-4" />
                </button>
              </div>
            )
          })}
          {linhas.length < 10 && (
            <button type="button" className="btn-secundario min-h-9 px-3" onClick={() => setLinhas((l) => [...l, { chave: Math.max(...l.map((x) => x.chave)) + 1, produtoId: '', profissionalId: '', lugarId: '', duracao: 0 }])}>
              <Plus className="h-4 w-4" aria-hidden /> Outro serviço
            </button>
          )}
        </fieldset>

        <div className="grid gap-4 sm:grid-cols-2">
          <div><label htmlFor="mDia" className="rotulo">Dia</label><input id="mDia" type="date" className="campo" min={hojeIso()} value={dia} onChange={(e) => setDia(e.target.value)} /></div>
          <div>
            <label htmlFor="mHora" className="rotulo">Hora</label>
            <input id="mHora" type="time" className="campo" step={300} value={hora} onChange={(e) => setHora(e.target.value)} />
            {hora && minutos > 0 && <p className="mt-1 text-xs text-slate-500">Acaba às {horaDe((minutosDe(hora) + minutos) % 1440)}</p>}
          </div>
        </div>
        {escolhidas.length > 0 && (
          <section aria-label="Horas livres">
            <h3 className="rotulo">Horas livres neste dia</h3>
            {vagas.erro && <p className="text-sm text-red-700">{vagas.erro}</p>}
            {vagas.dados?.length === 0 && <p className="text-sm text-slate-500">Sem horas livres neste dia para os serviços escolhidos. Experimente outro dia ou outro profissional.</p>}
            <div className={`flex max-h-36 flex-wrap gap-2 overflow-auto p-0.5 ${vagas.aCarregar ? 'opacity-60' : ''}`}>
              {vagas.dados?.map((v) => {
                const h = horaLocal(v.inicioUtc)
                return (
                  <button key={v.inicioUtc} type="button" aria-pressed={h === hora} title={v.profissionais.join(', ')} onClick={() => setHora(h)}
                    className={`min-h-10 rounded-lg px-3 text-sm font-medium tabular-nums ${h === hora ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300 hover:bg-primaria-50'}`}>{h}</button>
                )
              })}
            </div>
          </section>
        )}
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" checked={foraHorario} onChange={(e) => setForaHorario(e.target.checked)} /> Marcar mesmo fora do horário ou na pausa do profissional
        </label>
        <div>
          <label htmlFor="mObs" className="rotulo">Observações</label>
          <textarea id="mObs" rows={2} className="campo py-2" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
        </div>
      </div>
    </Modal>
  )
}
