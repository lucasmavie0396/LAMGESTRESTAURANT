import { useEffect, useState } from 'react'
import { Clock, LayoutDashboard, Loader2, Lock, Pencil, Plus, Power, Settings2, Trash2, UserRound, Users } from 'lucide-react'
import { api, ErroApi, query } from '../../api/cliente'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { Alerta, Carregando, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useEvento } from '../../contexts/TempoRealContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import { useNavigate } from 'react-router-dom'
import type { EstadoMesa, Mesa, TabelaPreco, Terminal, TipoZona, Zona } from '../../types/api'
import { horaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { descreverReserva } from '../../utils/reservaMesa'
import { P } from '../../utils/permissoes'
import { avisoMesaDeOutro, mesaDeOutro } from '../../utils/mesas'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista } from '../../utils/exportarLista'
import { COLUNAS_MESAS } from '../../utils/colunasListas'
import { MesasEmSerie, SeletorModoMesa, type ModoNovaMesa } from './MesasEmSerie'
import { PlantaSala } from './PlantaSala'
import { EscolhaVistaMesas, PlantaZona } from './PlantaMesas'
import { BarraZona, CartoesZonas } from './ZonasMesas'
import { usePlantas } from '../../hooks/usePlantas'
import { COLUNAS_PADRAO, guardarVistaMesas, LINHAS_PADRAO, lerVistaMesas, zonasDasMesas, type VistaMesas } from '../../utils/planta'

const ESTILO_ESTADO: Record<EstadoMesa, { rotulo: string; cartao: string; ponto: string }> = {
  Livre: { rotulo: 'Livre', cartao: 'border-green-300 bg-green-50', ponto: 'bg-green-500' },
  Ocupada: { rotulo: 'Ocupada', cartao: 'border-red-300 bg-red-50', ponto: 'bg-red-500' },
  Reservada: { rotulo: 'Reservada', cartao: 'border-amber-300 bg-amber-50', ponto: 'bg-amber-500' },
  Indisponivel: { rotulo: 'Indisponível', cartao: 'border-slate-300 bg-slate-100', ponto: 'bg-slate-400' },
}

function duracao(desdeUtc: string, agora: number) {
  const minutos = Math.max(0, Math.floor((agora - new Date(desdeUtc).getTime()) / 60000))
  return minutos < 60 ? `${minutos} min` : `${Math.floor(minutos / 60)} h ${minutos % 60} min`
}

export function PaginaMesas() {
  const { tem } = useSessao()
  const podeGerir = tem(P.mesasGerir)
  const [modoGestao, setModoGestao] = useState(false)
  const [zonaFiltro, setZonaFiltro] = useState<number | 'todas'>('todas')
  const [agora, setAgora] = useState(() => Date.now())

  // Fora da gestão, só as zonas que aparecem neste posto (Gerir → zona → Postos); na gestão, todas.
  const filtro = modoGestao ? query({ incluirInactivas: true }) : query({ terminalId: lerTerminalLocal() })
  const zonas = useDados(() => api.get<Zona[]>('/api/zonas' + filtro), [filtro])
  const mesas = useDados(() => api.get<Mesa[]>('/api/mesas' + filtro), [filtro])

  // Estados em tempo real (SignalR); o relógio só actualiza as durações apresentadas.
  useEvento('mesasAlteradas', () => void mesas.recarregar())
  useEvento('religado', () => void mesas.recarregar())
  useEffect(() => {
    const id = window.setInterval(() => setAgora(Date.now()), 30_000)
    return () => window.clearInterval(id)
  }, [])

  // Fora da gestão, com mais de uma zona com mesas: primeiro os cartões das zonas; ao escolher uma, só as mesas dessa zona.
  const zonasComMesas = zonasDasMesas((mesas.dados ?? []).filter((m) => m.activo))
  const porZonas = !modoGestao && zonasComMesas.length > 1
  const zonaAberta = porZonas ? zonasComMesas.find((z) => z.id === zonaFiltro)?.id ?? null : null
  const verCartoes = porZonas && zonaAberta === null
  const zonasVisiveis = verCartoes ? [] : (zonas.dados ?? []).filter((z) => (porZonas ? z.id === zonaAberta : zonaFiltro === 'todas' || z.id === zonaFiltro))
  const contagem = (estado: EstadoMesa) => mesas.dados?.filter((m) => m.activo && m.estado === estado).length ?? 0
  // Lista (cartões) ou planta da sala; a escolha fica no aparelho e só aparece com alguma mesa desenhada (na gestão, sempre a lista).
  const [vista, setVista] = useState<VistaMesas>(lerVistaMesas)
  const temPlanta = !modoGestao && !verCartoes && !!mesas.dados?.some((m) => m.activo && m.plantaX != null && zonasVisiveis.some((z) => z.id === m.zonaId))
  const plantas = usePlantas(temPlanta && vista === 'planta')

  return (
    <div className="mx-auto max-w-7xl space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">Mesas</h1>
        <div className="flex gap-2">
          <ExportarLista desactivado={!mesas.dados} obter={async () =>
            montarLista('mesas', 'Mesas', [modoGestao ? 'Com inactivas' : null], COLUNAS_MESAS, mesas.dados ?? [])} />
          {podeGerir && (
            <button type="button" className={modoGestao ? 'btn-primario' : 'btn-secundario'} onClick={() => setModoGestao((m) => !m)}>
              <Settings2 className="h-4 w-4" aria-hidden /> {modoGestao ? 'Terminar gestão' : 'Gerir mesas e zonas'}
            </button>
          )}
        </div>
      </div>

      {porZonas && zonaAberta !== null && (
        <BarraZona zonas={zonasComMesas} zonaId={zonaAberta} aoMudar={setZonaFiltro} aoVoltar={() => setZonaFiltro('todas')} />
      )}
      <div className="flex flex-wrap items-center gap-2">
        {!porZonas && (<>
        <button type="button" onClick={() => setZonaFiltro('todas')}
          className={`min-h-11 rounded-full px-4 text-sm font-medium ${zonaFiltro === 'todas' ? 'bg-primaria-600 text-white' : 'bg-superficie text-slate-700 ring-1 ring-slate-300'}`}>
          Todas
        </button>
        {zonas.dados?.filter((z) => z.activo).map((z) => (
          <button key={z.id} type="button" onClick={() => setZonaFiltro(z.id)}
            className={`min-h-11 rounded-full px-4 text-sm font-medium ${zonaFiltro === z.id ? 'bg-primaria-600 text-white' : 'bg-superficie text-slate-700 ring-1 ring-slate-300'}`}>
            {z.nome}
          </button>
        ))}
        </>)}
        <div className="ml-auto flex flex-wrap gap-3 text-sm text-slate-600">
          {(Object.keys(ESTILO_ESTADO) as EstadoMesa[]).map((e) => (
            <span key={e} className="flex items-center gap-1.5">
              <span className={`h-3 w-3 rounded-full ${ESTILO_ESTADO[e].ponto}`} aria-hidden /> {ESTILO_ESTADO[e].rotulo} ({contagem(e)})
            </span>
          ))}
        </div>
      </div>

      {temPlanta && <EscolhaVistaMesas vista={vista} aoMudar={(v) => { setVista(v); guardarVistaMesas(v) }} />}
      {(zonas.erro || mesas.erro) && <Alerta tipo="erro">{zonas.erro ?? mesas.erro}</Alerta>}
      {verCartoes && <CartoesZonas zonas={zonasComMesas} aoEscolher={setZonaFiltro} mostrarTotal />}
      {(!zonas.dados || !mesas.dados) && !zonas.erro && !mesas.erro && <Carregando />}

      {modoGestao && zonas.dados && mesas.dados && (
        <GestaoSala zonas={zonas.dados} mesas={mesas.dados} aoAlterar={async () => { await zonas.recarregar(); await mesas.recarregar() }} />
      )}

      {zonas.dados && mesas.dados && zonas.dados.length === 0 && (
        <Vazio texto={podeGerir ? 'Ainda não há zonas. Use «Gerir mesas e zonas» para criar a primeira.' : 'Ainda não há mesas configuradas.'} />
      )}

      {zonas.dados && mesas.dados &&
        zonasVisiveis.map((z) => {
          const daZona = mesas.dados!.filter((m) => m.zonaId === z.id)
          if (!modoGestao && daZona.filter((m) => m.activo).length === 0) return null
          const desenhadas = temPlanta && vista === 'planta' ? daZona.filter((m) => m.activo && m.plantaX != null) : []
          const naLista = desenhadas.length > 0 ? daZona.filter((m) => !desenhadas.includes(m)) : daZona
          return (
            <section key={z.id} aria-labelledby={`zona-${z.id}`}>
              <h2 id={`zona-${z.id}`} className="mb-2 flex items-center gap-2 font-semibold text-slate-700">
                {z.nome} {!z.activo && <Etiqueta cor="cinza">Inactiva</Etiqueta>}
              </h2>
              {desenhadas.length > 0 && (
                <PlantaZona mesas={desenhadas} colunas={z.plantaColunas ?? COLUNAS_PADRAO} linhas={z.plantaLinhas ?? LINHAS_PADRAO}
                  planta={plantas?.find((p) => p.zonaId === z.id)} rotulo={`Planta de ${z.nome}`}
                  mesa={(m, redonda) => <MesaNaPlanta mesa={m} redonda={redonda} />} />
              )}
              {daZona.length === 0 ? (
                <p className="text-sm text-slate-500">Sem mesas nesta zona.</p>
              ) : naLista.length > 0 && (
                <div className={`grid grid-cols-2 gap-3 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-6 ${desenhadas.length > 0 ? 'mt-3' : ''}`}>
                  {naLista.map((m) => (
                    <CartaoMesa key={m.id} mesa={m} agora={agora} modoGestao={modoGestao} zonas={zonas.dados!} aoAlterar={mesas.recarregar} />
                  ))}
                </div>
              )}
            </section>
          )
        })}
    </div>
  )
}

/** Mesa na planta da página Mesas: cor do estado, nome e total; tocar abre-a no POS (como o cartão). */
function MesaNaPlanta({ mesa, redonda }: { mesa: Mesa; redonda: boolean }) {
  const { tem, utilizador } = useSessao()
  const navegar = useNavigate()
  const avisos = useAvisos()
  const deOutro = mesaDeOutro(mesa, utilizador?.id, tem(P.posMesasOutros))
  const abrivel = mesa.estado !== 'Indisponivel' && tem(P.posUsar)
  return (
    <button type="button" disabled={!abrivel} aria-label={`Abrir mesa ${mesa.nome} no POS`}
      onClick={() => (deOutro ? avisos.erro(avisoMesaDeOutro(mesa)) : navegar(`/pos?mesa=${mesa.id}`))}
      className={`flex h-full w-full flex-col items-center justify-center overflow-hidden border-2 px-1 ${ESTILO_ESTADO[mesa.estado].cartao} ${redonda ? 'rounded-full' : 'rounded-lg'} disabled:cursor-not-allowed`}>
      <span className="font-bold leading-tight">{mesa.nome}</span>
      <span className="max-w-full truncate text-xs">{mesa.pedidosAbertos > 0 && !deOutro ? formatarMoeda(mesa.totalAberto) : ESTILO_ESTADO[mesa.estado].rotulo}</span>
      {mesa.reserva && mesa.estado !== 'Ocupada' && <span className="max-w-full truncate text-[11px] font-semibold text-amber-800" title={descreverReserva(mesa.reserva)}>{`Reserva ${horaLocal(mesa.reserva.inicioUtc)} ${mesa.reserva.nomeCliente}`}</span>}
    </button>
  )
}

export function CartaoMesa({ mesa, agora, modoGestao, zonas, aoAlterar }: {
  mesa: Mesa
  agora: number
  modoGestao: boolean
  zonas: Zona[]
  aoAlterar: () => Promise<void>
}) {
  const { podeGravar } = useLigacao()
  const { tem, utilizador } = useSessao()
  const navegar = useNavigate()
  const avisos = useAvisos()
  const [editar, setEditar] = useState(false)
  const estilo = ESTILO_ESTADO[mesa.estado]
  // Mesa aberta por outro utilizador: sem pos.mesas-outros vê-se quem a abriu, mas não o conteúdo.
  const deOutro = mesaDeOutro(mesa, utilizador?.id, tem(P.posMesasOutros))
  // Fora do modo de gestão, tocar na mesa abre-a no POS (pedido existente ou novo).
  const abrivel = !modoGestao && mesa.activo && mesa.estado !== 'Indisponivel' && tem(P.posUsar)
  const abrir = () => (deOutro ? avisos.erro(avisoMesaDeOutro(mesa)) : navegar(`/pos?mesa=${mesa.id}`))

  /** Apaga de vez a mesa nunca usada; a que já teve pedidos ou reservas fica só no histórico (o servidor decide). */
  const apagar = async () => {
    if (!window.confirm(`Apagar a mesa ${mesa.nome}? Se já teve pedidos ou reservas, fica guardada só para o histórico das vendas, deixa de aparecer e o nome fica livre.`)) return
    try {
      const r = await api.post<{ apagada: boolean }>(`/api/mesas/${mesa.id}/apagar`, { rowVersion: mesa.rowVersion })
      avisos.sucesso(r.apagada ? `Mesa ${mesa.nome} apagada.` : `Mesa ${mesa.nome} retirada: já tinha vendas ou reservas, fica só no histórico.`)
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const executar = async (url: string, corpo: unknown, sucesso: string) => {
    try {
      await api.post(url, corpo)
      avisos.sucesso(sucesso)
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <div
      className={`flex min-h-32 flex-col rounded-xl border-2 p-3 ${estilo.cartao} ${mesa.activo ? '' : 'opacity-50'} ${abrivel ? 'cursor-pointer hover:shadow-md' : ''}`}
      role={abrivel ? 'button' : undefined}
      tabIndex={abrivel ? 0 : undefined}
      aria-label={abrivel ? `Abrir mesa ${mesa.nome} no POS` : undefined}
      onClick={abrivel ? abrir : undefined}
      onKeyDown={abrivel ? (e) => { if (e.key === 'Enter') abrir() } : undefined}
    >
      <div className="flex items-start justify-between">
        <span className="text-xl font-bold">{mesa.nome}</span>
        <span className="flex items-center gap-1 text-xs text-slate-600" title="Lugares">
          <Users className="h-3.5 w-3.5" aria-hidden /> {mesa.capacidade}
        </span>
      </div>
      <span className="mt-1 text-sm font-medium">{mesa.activo ? estilo.rotulo : 'Inactiva'}</span>
      {mesa.pedidosAbertos > 0 && !deOutro && <span className="text-sm font-semibold tabular-nums">{formatarMoeda(mesa.totalAberto)}</span>}
      {mesa.pedidosAbertos > 1 && <span className="text-sm">{mesa.pedidosAbertos} contas</span>}
      {mesa.nomeCliente && <span className="truncate text-sm font-semibold" data-testid="cliente-mesa" title="Cliente">{mesa.nomeCliente}</span>}
      {mesa.reserva && mesa.estado !== 'Ocupada' && <span className="text-xs font-semibold text-amber-800" data-testid="reserva-mesa">{descreverReserva(mesa.reserva)}</span>}
      {mesa.responsavel && (
        <span className="flex items-center gap-1 text-xs text-slate-700" data-testid="responsavel-mesa">
          {deOutro ? <Lock className="h-3.5 w-3.5" aria-hidden /> : <UserRound className="h-3.5 w-3.5" aria-hidden />}
          <span className="truncate">Aberta por {mesa.responsavel}</span>
        </span>
      )}
      {mesa.ocupadaDesdeUtc && (
        <span className="flex items-center gap-1 text-xs text-slate-600">
          <Clock className="h-3.5 w-3.5" aria-hidden /> {duracao(mesa.ocupadaDesdeUtc, agora)}
        </span>
      )}
      {modoGestao && (
        <div className="mt-auto flex flex-wrap gap-1 pt-2">
          <button type="button" className="btn-icone h-9 w-9 bg-superficie" title="Editar" aria-label={`Editar mesa ${mesa.nome}`} disabled={!podeGravar} onClick={() => setEditar(true)}>
            <Pencil className="h-4 w-4" />
          </button>
          {mesa.activo && (mesa.estado === 'Livre' || mesa.estado === 'Indisponivel') && (
            <button type="button" className="btn-secundario min-h-9 px-2 text-xs" disabled={!podeGravar}
              onClick={() => void executar(`/api/mesas/${mesa.id}/estado`, { estado: mesa.estado === 'Livre' ? 'Indisponivel' : 'Livre', rowVersion: mesa.rowVersion },
                mesa.estado === 'Livre' ? 'Mesa marcada como indisponível.' : 'Mesa disponível.')}>
              {mesa.estado === 'Livre' ? 'Indisponível' : 'Disponível'}
            </button>
          )}
          <button type="button" className="btn-icone h-9 w-9 bg-superficie" title={mesa.activo ? 'Desactivar' : 'Activar'} aria-label={`${mesa.activo ? 'Desactivar' : 'Activar'} mesa ${mesa.nome}`}
            disabled={!podeGravar}
            onClick={() => void executar(`/api/mesas/${mesa.id}/activo`, { activo: !mesa.activo, rowVersion: mesa.rowVersion }, mesa.activo ? 'Mesa desactivada.' : 'Mesa activada.')}>
            <Power className={`h-4 w-4 ${mesa.activo ? 'text-red-600' : 'text-green-700'}`} />
          </button>
          {(!mesa.activo || mesa.estado === 'Livre' || mesa.estado === 'Indisponivel') && (
            <button type="button" className="btn-icone h-9 w-9 bg-superficie" title="Apagar" aria-label={`Apagar mesa ${mesa.nome}`} disabled={!podeGravar} onClick={() => void apagar()}>
              <Trash2 className="h-4 w-4 text-red-600" />
            </button>
          )}
        </div>
      )}
      {editar && (
        <EditorMesa mesa={mesa} zonas={zonas} aoFechar={() => setEditar(false)} aoGuardar={async () => { setEditar(false); await aoAlterar() }} />
      )}
    </div>
  )
}

export function GestaoSala({ zonas, mesas, aoAlterar }: { zonas: Zona[]; mesas: Mesa[]; aoAlterar: () => Promise<void> }) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const tabelas = useDados(() => api.get<TabelaPreco[]>('/api/tabelas-preco'), [])
  const terminais = useDados(() => api.get<Terminal[]>('/api/terminais?incluirInactivos=true'), [])
  const [postosZona, setPostosZona] = useState<Zona | null>(null)
  const [editarZona, setEditarZona] = useState<Zona | null>(null)
  const mudarTabela = async (z: Zona, tabelaPrecoId: number | null) => {
    try {
      await api.put(`/api/zonas/${z.id}`, { nome: z.nome, ordem: z.ordem, tabelaPrecoId })
      avisos.sucesso(tabelaPrecoId ? `As mesas de ${z.nome} passam a vender com a tabela escolhida.` : `${z.nome} volta ao preço normal.`)
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }
  // Nova mesa: «Várias mesas» (em série) por omissão; «Uma mesa» é a ficha de sempre.
  const [novaMesa, setNovaMesa] = useState<ModoNovaMesa | null>(null)
  const [desenhar, setDesenhar] = useState(false)
  const [nomeZona, setNomeZona] = useState('')
  const [tipoZona, setTipoZona] = useState<TipoZona>('Restaurante')
  const [aCriarZona, setACriarZona] = useState(false)

  const criarZona = async () => {
    setACriarZona(true)
    try {
      await api.post('/api/zonas', { nome: nomeZona.trim(), ordem: zonas.length + 1, tipo: tipoZona })
      avisos.sucesso('Zona criada.')
      setNomeZona('')
      setTipoZona('Restaurante')
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setACriarZona(false)
    }
  }

  /** Zona sem mesas: apagada de vez se nunca foi usada; senão fica só no histórico (o servidor decide e explica se ainda tem mesas). */
  const apagarZona = async (z: Zona) => {
    if (!window.confirm(`Apagar a zona ${z.nome}? Só é possível sem mesas (apague-as ou mude-as de zona primeiro). Se já teve vendas, fica guardada só para o histórico e o nome fica livre.`)) return
    try {
      const r = await api.delete<{ apagada: boolean }>(`/api/zonas/${z.id}`)
      avisos.sucesso(r.apagada ? `Zona ${z.nome} apagada.` : `Zona ${z.nome} retirada: já tinha vendas, fica só no histórico.`)
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const alternarZona = async (z: Zona) => {
    try {
      await api.post(`/api/zonas/${z.id}/activo`, { activo: !z.activo })
      avisos.sucesso(z.activo ? 'Zona desactivada.' : 'Zona activada.')
      await aoAlterar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <div className="cartao space-y-4 p-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="min-w-60 flex-1">
          <label htmlFor="novaZona" className="rotulo">Nova zona</label>
          <input id="novaZona" className="campo" placeholder="Ex.: Sala principal, Esplanada, Bar" value={nomeZona} onChange={(e) => setNomeZona(e.target.value)} maxLength={200} />
        </div>
        <div>
          <label htmlFor="novaZonaTipo" className="rotulo">Tipo de zona</label>
          <EscolhaTipoZona id="novaZonaTipo" valor={tipoZona} aoMudar={setTipoZona} />
        </div>
        <button type="button" className="btn-secundario" onClick={() => void criarZona()} disabled={!podeGravar || nomeZona.trim().length === 0 || aCriarZona}>
          {aCriarZona && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Criar zona
        </button>
        <button type="button" className="btn-primario" onClick={() => setNovaMesa('serie')} disabled={!podeGravar || !zonas.some((z) => z.activo)}>
          <Plus className="h-4 w-4" aria-hidden /> Nova mesa
        </button>
        <button type="button" className="btn-secundario" onClick={() => setDesenhar(true)} disabled={!podeGravar || !zonas.some((z) => z.activo)}>
          <LayoutDashboard className="h-4 w-4" aria-hidden /> Desenhar sala
        </button>
      </div>
      {zonas.length > 0 && (
        <div className="flex flex-wrap gap-2">
          {zonas.map((z) => (
            <span key={z.id} className="inline-flex items-center gap-2 rounded-full bg-slate-100 py-1 pl-3 pr-1 text-sm">
              {z.nome} ({z.numeroMesas})
              {z.tipo === 'Servicos' && <Etiqueta cor="azul">Salão ou spa</Etiqueta>}
              {!!tabelas.dados?.length && (
                <select className="rounded-full border-0 bg-superficie py-0.5 pl-2 pr-6 text-xs text-slate-800" aria-label={`Tabela de preço de ${z.nome}`} disabled={!podeGravar}
                  value={z.tabelaPrecoId ?? ''} onChange={(e) => void mudarTabela(z, e.target.value ? Number(e.target.value) : null)}>
                  <option value="">Preço normal</option>
                  {tabelas.dados.map((t) => <option key={t.id} value={t.id}>{t.nome}</option>)}
                </select>
              )}
              {!!terminais.dados?.length && (
                <button type="button" className="rounded-full bg-superficie px-2 py-0.5 text-xs text-slate-800 hover:bg-slate-200" disabled={!podeGravar}
                  title="Postos onde as mesas desta zona aparecem" onClick={() => setPostosZona(z)}>
                  {descreverPostos(z, terminais.dados)}
                </button>
              )}
              <button type="button" className="rounded-full px-2 py-1 text-xs font-medium text-slate-600 hover:bg-slate-200" disabled={!podeGravar} onClick={() => void alternarZona(z)}>
                {z.activo ? 'Desactivar' : 'Activar'}
              </button>
              <button type="button" className="btn-icone h-8 w-8" title="Editar" aria-label={`Editar zona ${z.nome}`} disabled={!podeGravar} onClick={() => setEditarZona(z)}>
                <Pencil className="h-4 w-4" />
              </button>
              <button type="button" className="btn-icone h-8 w-8" title="Apagar" aria-label={`Apagar zona ${z.nome}`} disabled={!podeGravar} onClick={() => void apagarZona(z)}>
                <Trash2 className="h-4 w-4 text-red-600" />
              </button>
            </span>
          ))}
        </div>
      )}
      {desenhar && <PlantaSala zonas={zonas} mesas={mesas} aoFechar={() => setDesenhar(false)} aoGuardar={async () => { setDesenhar(false); await aoAlterar() }} />}
      {novaMesa === 'uma' && (
        <EditorMesa zonas={zonas} aoMudarModo={setNovaMesa} aoFechar={() => setNovaMesa(null)} aoGuardar={async () => { setNovaMesa(null); await aoAlterar() }} />
      )}
      {novaMesa === 'serie' && (
        <MesasEmSerie zonas={zonas} mesas={mesas} aoMudarModo={setNovaMesa} aoFechar={() => setNovaMesa(null)} aoGuardar={async () => { setNovaMesa(null); await aoAlterar() }} />
      )}
      {editarZona && (
        <EditorZona zona={editarZona} aoFechar={() => setEditarZona(null)} aoGuardar={async () => { setEditarZona(null); await aoAlterar() }} />
      )}
      {postosZona && terminais.dados && (
        <EditorPostosZona zona={postosZona} terminais={terminais.dados} aoFechar={() => setPostosZona(null)}
          aoGuardar={async () => { setPostosZona(null); await aoAlterar() }} />
      )}
    </div>
  )
}

function descreverPostos(zona: Zona, terminais: Terminal[]) {
  if (!zona.postos?.length) return 'Todos os postos'
  const nomes = zona.postos.map((id) => terminais.find((t) => t.id === id)?.nome ?? `#${id}`)
  return nomes.length <= 2 ? nomes.join(', ') : `${nomes.length} postos`
}

/** Nome e ordem de uma zona (os postos e a tabela de preço mantêm-se). */
function EscolhaTipoZona({ id, valor, aoMudar }: { id: string; valor: TipoZona; aoMudar: (t: TipoZona) => void }) {
  return (
    <select id={id} className="campo" value={valor} onChange={(e) => aoMudar(e.target.value as TipoZona)}>
      <option value="Restaurante">Restaurante</option>
      <option value="Servicos">Salão ou spa</option>
    </select>
  )
}

function EditorZona({ zona, aoFechar, aoGuardar }: { zona: Zona; aoFechar: () => void; aoGuardar: () => Promise<void> }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [nome, setNome] = useState(zona.nome)
  const [ordem, setOrdem] = useState(zona.ordem)
  const [tipo, setTipo] = useState<TipoZona>(zona.tipo ?? 'Restaurante')
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const guardar = async () => {
    if (!nome.trim()) return setErro('Indique o nome da zona.')
    setErro(null)
    setAGuardar(true)
    try {
      await api.put(`/api/zonas/${zona.id}`, { nome: nome.trim(), ordem, tabelaPrecoId: zona.tabelaPrecoId ?? null, tipo })
      avisos.sucesso('Zona actualizada.')
      await aoGuardar()
    } catch (e) {
      setErro(e instanceof ErroApi ? e.message : 'Não foi possível guardar a zona.')
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={`Editar zona ${zona.nome}`} aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
          </button>
        </>
      }>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div>
          <label htmlFor="nomeZona" className="rotulo">Nome</label>
          <input id="nomeZona" className="campo" value={nome} maxLength={200} onChange={(e) => setNome(e.target.value)} />
        </div>
        <div>
          <label htmlFor="ordemZona" className="rotulo">Ordem (as zonas aparecem da mais baixa para a mais alta)</label>
          <input id="ordemZona" type="number" inputMode="numeric" className="campo" min={0} max={9999} value={ordem} onChange={(e) => setOrdem(Number(e.target.value) || 0)} />
        </div>
        <div>
          <label htmlFor="tipoZona" className="rotulo">Tipo de zona</label>
          <EscolhaTipoZona id="tipoZona" valor={tipo} aoMudar={setTipo} />
          {tipo === 'Servicos' && <p className="mt-1 text-xs text-slate-500">As mesas desta zona são os lugares (cadeiras, salas) da agenda, no menu Marcações.</p>}
        </div>
      </div>
    </Modal>
  )
}

/** Postos onde as mesas de uma zona aparecem (nenhum marcado = todos). */
function EditorPostosZona({ zona, terminais, aoFechar, aoGuardar }: { zona: Zona; terminais: Terminal[]; aoFechar: () => void; aoGuardar: () => Promise<void> }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [escolhidos, setEscolhidos] = useState<number[]>(zona.postos ?? [])
  const [aGuardar, setAGuardar] = useState(false)
  const alternar = (id: number) => setEscolhidos((e) => (e.includes(id) ? e.filter((x) => x !== id) : [...e, id]))
  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put(`/api/zonas/${zona.id}`, { nome: zona.nome, ordem: zona.ordem, tabelaPrecoId: zona.tabelaPrecoId ?? null, postos: escolhidos })
      avisos.sucesso(escolhidos.length ? `As mesas de ${zona.nome} só aparecem nos postos escolhidos.` : `As mesas de ${zona.nome} aparecem em todos os postos.`)
      await aoGuardar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={`Postos da zona ${zona.nome}`} aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
          </button>
        </>
      }>
      <p className="mb-3 text-sm text-slate-600">
        Escolha os postos onde as mesas desta zona aparecem para abrir contas. Sem nenhum marcado, aparecem em todos.
        A gestão de mesas continua a mostrar todas as zonas.
      </p>
      <div className="space-y-2">
        {terminais.filter((t) => t.activo || escolhidos.includes(t.id)).map((t) => (
          <label key={t.id} className="flex min-h-11 items-center gap-3 rounded-lg px-2 ring-1 ring-slate-200">
            <input type="checkbox" className="h-5 w-5" checked={escolhidos.includes(t.id)} onChange={() => alternar(t.id)} />
            <span>{t.nome}{t.numero ? ` (posto ${t.numero})` : ''}{!t.activo && ' — inactivo'}</span>
          </label>
        ))}
      </div>
    </Modal>
  )
}

function EditorMesa({ mesa, zonas, aoFechar, aoGuardar, aoMudarModo }: {
  mesa?: Mesa; zonas: Zona[]; aoFechar: () => void; aoGuardar: () => Promise<void>; aoMudarModo?: (m: ModoNovaMesa) => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [nome, setNome] = useState(mesa?.nome ?? '')
  const [zonaId, setZonaId] = useState(mesa?.zonaId ?? zonas.find((z) => z.activo)?.id ?? 0)
  const [capacidade, setCapacidade] = useState(mesa?.capacidade ?? 4)
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)

  const guardar = async () => {
    if (!nome.trim()) return setErro('Indique o nome/número da mesa.')
    if (capacidade < 1 || capacidade > 100) return setErro('A capacidade deve estar entre 1 e 100 lugares.')
    setErro(null)
    setAGuardar(true)
    const corpo = { nome: nome.trim(), zonaId, capacidade, rowVersion: mesa?.rowVersion ?? null }
    try {
      if (mesa) await api.put(`/api/mesas/${mesa.id}`, corpo)
      else await api.post('/api/mesas', corpo)
      avisos.sucesso(mesa ? 'Mesa actualizada.' : 'Mesa criada.')
      await aoGuardar()
    } catch (e) {
      setErro(e instanceof ErroApi ? e.message : 'Não foi possível guardar a mesa.')
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal
      titulo={mesa ? `Editar mesa ${mesa.nome}` : 'Novas mesas'}
      aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
          </button>
        </>
      }
    >
      <div className="space-y-4">
        {!mesa && aoMudarModo && <SeletorModoMesa modo="uma" aoMudar={aoMudarModo} />}
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div>
          <label htmlFor="nomeMesa" className="rotulo">Nome / número</label>
          <input id="nomeMesa" className="campo" value={nome} maxLength={30} onChange={(e) => setNome(e.target.value)} placeholder="Ex.: 12, T3, Varanda 1" />
        </div>
        <div>
          <label htmlFor="zonaMesa" className="rotulo">Zona</label>
          <select id="zonaMesa" className="campo" value={zonaId} onChange={(e) => setZonaId(Number(e.target.value))}>
            {zonas.filter((z) => z.activo || z.id === mesa?.zonaId).map((z) => (
              <option key={z.id} value={z.id}>{z.nome}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="capacidadeMesa" className="rotulo">Lugares</label>
          <input id="capacidadeMesa" type="number" min={1} max={100} className="campo" value={capacidade} onChange={(e) => setCapacidade(Number(e.target.value))} />
        </div>
      </div>
    </Modal>
  )
}
