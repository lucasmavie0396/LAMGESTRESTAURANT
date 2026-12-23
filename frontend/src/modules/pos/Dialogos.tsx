import { useEffect, useState } from 'react'
import { api } from '../../api/cliente'
import { mensagemErro } from '../../hooks/useDados'
import { Loader2, Lock } from 'lucide-react'
import { Alerta, Modal } from '../../components/ui'
import type { Mesa, Pedido } from '../../types/api'
import { horaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { descreverReserva } from '../../utils/reservaMesa'
import { useSessao } from '../../contexts/SessaoContext'
import { mesaDeOutro } from '../../utils/mesas'
import { pesoNaUnidade, useBalanca } from '../../hooks/useBalanca'
import { P } from '../../utils/permissoes'
import { EscolhaVistaMesas, PlantaZona } from '../mesas/PlantaMesas'
import { BarraZona, CartoesZonas } from '../mesas/ZonasMesas'
import { usePlantas } from '../../hooks/usePlantas'
import { MoverConta } from './MoverConta'
import { COLUNAS_PADRAO, guardarVistaMesas, LINHAS_PADRAO, lerVistaMesas, zonasDasMesas, type VistaMesas } from '../../utils/planta'

function Botoes({ aoCancelar, aoConfirmar, texto, aProcessar, desactivado, perigo }: {
  aoCancelar: () => void
  aoConfirmar: () => void
  texto: string
  aProcessar?: boolean
  desactivado?: boolean
  perigo?: boolean
}) {
  return (
    <>
      <button type="button" className="btn-secundario" onClick={aoCancelar}>Cancelar</button>
      <button type="button" className={perigo ? 'btn-perigo' : 'btn-primario'} onClick={aoConfirmar} disabled={aProcessar || desactivado}>
        {aProcessar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {texto}
      </button>
    </>
  )
}

/** Pede um motivo obrigatório (cancelamentos, anulações). */
export function DialogoMotivo({ titulo, descricao, texto, aoConfirmar, aoFechar }: {
  titulo: string
  descricao: string
  texto: string
  aoConfirmar: (motivo: string) => Promise<void>
  aoFechar: () => void
}) {
  const [motivo, setMotivo] = useState('')
  const [aProcessar, setAProcessar] = useState(false)
  const valido = motivo.trim().length >= 3
  const confirmar = async () => {
    setAProcessar(true)
    try {
      await aoConfirmar(motivo.trim())
    } finally {
      setAProcessar(false)
    }
  }
  return (
    <Modal titulo={titulo} aoFechar={aoFechar}
      rodape={<Botoes aoCancelar={aoFechar} aoConfirmar={() => void confirmar()} texto={texto} aProcessar={aProcessar} desactivado={!valido} perigo />}>
      <p className="mb-3 text-sm text-slate-600">{descricao}</p>
      <label htmlFor="motivo" className="rotulo">Motivo (obrigatório)</label>
      <textarea id="motivo" rows={3} className="campo py-2" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
      {!valido && motivo.length > 0 && <p className="mt-1 text-sm text-red-600">Pelo menos 3 caracteres.</p>}
    </Modal>
  )
}

/** Passa a mesa a outro utilizador responsável (ex.: mudança de turno). */
export function DialogoPassarMesa({ pedido, aoConfirmar, aoFechar }: {
  pedido: Pedido
  aoConfirmar: (utilizadorId: number, nome: string) => Promise<void>
  aoFechar: () => void
}) {
  const [utilizadores, setUtilizadores] = useState<{ id: number; nome: string }[] | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [escolhido, setEscolhido] = useState<number | null>(null)
  const [aProcessar, setAProcessar] = useState(false)
  useEffect(() => {
    api.get<{ id: number; nome: string }[]>('/api/pedidos/responsaveis').then(setUtilizadores).catch((e) => setErro(mensagemErro(e)))
  }, [])
  const confirmar = async () => {
    const u = utilizadores?.find((x) => x.id === escolhido)
    if (!u) return
    setAProcessar(true)
    try {
      await aoConfirmar(u.id, u.nome)
    } finally {
      setAProcessar(false)
    }
  }
  return (
    <Modal titulo={`Passar a mesa ${pedido.mesaNome ?? ''}`} aoFechar={aoFechar}
      rodape={<Botoes aoCancelar={aoFechar} aoConfirmar={() => void confirmar()} texto="Passar mesa" aProcessar={aProcessar} desactivado={!escolhido} />}>
      <div className="space-y-3">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <p className="text-sm text-slate-600">
          Responsável actual: <strong>{pedido.responsavel ?? '—'}</strong>. O novo responsável passa a ver e lançar nesta mesa; fica registado na auditoria.
        </p>
        <div>
          <label htmlFor="novoResponsavel" className="rotulo">Novo responsável</label>
          <select id="novoResponsavel" className="campo" value={escolhido ?? ''} onChange={(e) => setEscolhido(Number(e.target.value) || null)}>
            <option value="">Escolha…</option>
            {utilizadores?.filter((u) => u.id !== pedido.responsavelId).map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
          </select>
        </div>
      </div>
    </Modal>
  )
}

/**
 * Quantidade ao lançar um produto (teclado no ecrã para postos tácteis). Produtos em kg ou g com balança no posto:
 * mostra o peso ao vivo e «Usar peso» (só com o peso estável); escrever o peso à mão continua possível.
 * `aoPesar`: peso da balança na unidade do produto (para o visor do cliente), null sem peso.
 */
export function DialogoQuantidade({ produto, unidade, aoConfirmar, aoFechar, aoPesar }: {
  produto: string
  unidade: string
  aoConfirmar: (quantidade: number) => void
  aoFechar: () => void
  aoPesar?: (peso: number | null) => void
}) {
  const [texto, setTexto] = useState('')
  const valor = Number(texto.replace(',', '.'))
  const valido = texto !== '' && valor > 0 && valor <= 999 && Math.abs(valor * 1000 - Math.round(valor * 1000)) < 1e-6
  const tecla = (t: string) => setTexto((x) => (t === ',' && x.includes(',') ? x : x.length < 8 ? x + t : x))

  const leitura = useBalanca(unidade === 'kg' || unidade === 'g')
  const balanca = leitura?.configurada ? leitura : null
  const peso = balanca?.peso != null ? pesoNaUnidade(balanca.peso, unidade) : null
  const usarPeso = !!balanca?.estavel && peso !== null && peso > 0 && peso <= 999
  const pesoVisor = peso !== null && peso > 0 ? peso : null
  useEffect(() => { aoPesar?.(pesoVisor) }, [pesoVisor]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => () => aoPesar?.(null), []) // eslint-disable-line react-hooks/exhaustive-deps

  return (
    <Modal titulo={produto} aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!valido} onClick={() => aoConfirmar(valor)}>Lançar</button>
      </>}>
      <form onSubmit={(e) => { e.preventDefault(); if (valido) aoConfirmar(valor) }} className="mx-auto max-w-xs space-y-3">
        {balanca && (
          <div className="space-y-2 rounded-xl border border-slate-200 bg-slate-50 p-3 text-center" aria-label="Balança" data-testid="balanca-pos">
            <p className="text-4xl font-bold tabular-nums" aria-live="polite">
              {peso !== null ? peso.toLocaleString('pt-PT', { minimumFractionDigits: unidade === 'kg' ? 3 : 0, maximumFractionDigits: 3 }) : '—'} {unidade}
            </p>
            <p className={`text-sm font-medium ${balanca.erro ? 'text-red-700' : balanca.estavel ? 'text-green-700' : 'text-amber-700'}`}>
              {balanca.erro ?? (balanca.estavel ? 'Peso estável' : peso === null ? 'A ler a balança…' : 'A estabilizar…')}
            </p>
            <button type="button" className="btn-primario min-h-14 w-full text-lg" disabled={!usarPeso} onClick={() => peso !== null && aoConfirmar(peso)}>
              Usar peso
            </button>
          </div>
        )}
        <div>
          <label htmlFor="quantidadePos" className="rotulo">{balanca ? `Ou escreva o peso (${unidade})` : `Quantidade (${unidade})`}</label>
          <input id="quantidadePos" autoFocus inputMode="decimal" className="campo text-right text-xl tabular-nums" value={texto} aria-invalid={texto !== '' && !valido}
            onChange={(e) => setTexto(e.target.value.trim().replace('.', ','))} />
        </div>
        <div className="grid grid-cols-3 gap-2">
          {['7', '8', '9', '4', '5', '6', '1', '2', '3', ',', '0'].map((t) => (
            <button key={t} type="button" className="btn-secundario min-h-12 text-lg" onClick={() => tecla(t)}>{t}</button>
          ))}
          <button type="button" className="btn-secundario min-h-12" aria-label="Apagar" onClick={() => setTexto((x) => x.slice(0, -1))}>←</button>
        </div>
      </form>
    </Modal>
  )
}

/**
 * Preço de venda de um produto de preço livre (teclado no ecrã para postos tácteis). Começa com o preço da ficha (ou da tabela);
 * o servidor verifica a permissão pos.preco-livre e fica na auditoria.
 */
export function DialogoPreco({ produto, sugerido, quantidade, unidade, aoConfirmar, aoFechar }: {
  produto: string
  sugerido: number
  quantidade: number
  unidade: string
  aoConfirmar: (preco: number) => void
  aoFechar: () => void
}) {
  const [texto, setTexto] = useState(sugerido > 0 ? sugerido.toFixed(2).replace('.', ',') : '')
  const [novo, setNovo] = useState(sugerido <= 0)
  const valor = Number(texto.replace(',', '.'))
  const valido = /^\d{1,7}(,\d{1,2})?$/.test(texto) && valor >= 0.01
  // A primeira tecla substitui o preço sugerido; depois acrescenta.
  const tecla = (t: string) => {
    setTexto((x) => {
      const base = novo ? x : ''
      return t === ',' && base.includes(',') ? base : base.length < 10 ? (base === '' && t === ',' ? '0,' : base + t) : base
    })
    setNovo(true)
  }

  return (
    <Modal titulo={`Preço de venda: ${produto}`} aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!valido} onClick={() => aoConfirmar(valor)}>Lançar</button>
      </>}>
      <form onSubmit={(e) => { e.preventDefault(); if (valido) aoConfirmar(valor) }} className="mx-auto max-w-xs space-y-3">
        <div>
          <label htmlFor="precoPos" className="rotulo">Preço por {unidade === 'un' ? 'unidade' : unidade}</label>
          <input id="precoPos" autoFocus inputMode="decimal" className="campo text-right text-xl tabular-nums" value={texto} aria-invalid={texto !== '' && !valido}
            onChange={(e) => { setNovo(true); setTexto(e.target.value.trim().replace('.', ',')) }} onFocus={(e) => e.target.select()} />
          <p className="mt-1 text-xs text-slate-500">
            Preço da ficha: {formatarMoeda(sugerido)}{quantidade !== 1 ? ` · ${quantidade.toLocaleString('pt-PT')} ${unidade} = ${valido ? formatarMoeda(Math.round(valor * quantidade * 100) / 100) : '—'}` : ''}
          </p>
        </div>
        <div className="grid grid-cols-3 gap-2">
          {['7', '8', '9', '4', '5', '6', '1', '2', '3', ',', '0'].map((t) => (
            <button key={t} type="button" className="btn-secundario min-h-12 text-lg" onClick={() => tecla(t)}>{t}</button>
          ))}
          <button type="button" className="btn-secundario min-h-12" aria-label="Apagar" onClick={() => { setNovo(true); setTexto((x) => x.slice(0, -1)) }}>←</button>
        </div>
      </form>
    </Modal>
  )
}

/**
 * Comentário livre de um produto (ex.: «sem batata») ou do pedido inteiro, com sugestões rápidas (Configurações → Documentos e POS).
 * `aviso`: ex.: o produto já foi enviado e sai um talão de alteração.
 */
export function DialogoObservacoes({ inicial, produto, sugestoes = [], aviso, aoConfirmar, aoFechar }: {
  inicial: string
  produto: string
  sugestoes?: string[]
  aviso?: string
  aoConfirmar: (texto: string) => Promise<void>
  aoFechar: () => void
}) {
  const [texto, setTexto] = useState(inicial)
  const [aProcessar, setAProcessar] = useState(false)
  return (
    <Modal titulo={`Comentário: ${produto}`} aoFechar={aoFechar}
      rodape={<Botoes aoCancelar={aoFechar} texto="Guardar" aProcessar={aProcessar}
        aoConfirmar={() => { setAProcessar(true); void aoConfirmar(texto.trim()).finally(() => setAProcessar(false)) }} />}>
      {aviso && <div className="mb-3"><Alerta tipo="info">{aviso}</Alerta></div>}
      {sugestoes.length > 0 && (
        <div className="mb-3 flex flex-wrap gap-2">
          {sugestoes.map((s) => (
            <button key={s} type="button" className="btn-secundario min-h-11 px-3 text-sm" onClick={() => setTexto((t) => (t ? `${t}, ${s}` : s))}>{s}</button>
          ))}
        </div>
      )}
      <label htmlFor="comentario" className="rotulo">Comentário livre</label>
      <textarea id="comentario" rows={3} className="campo py-2" maxLength={300} value={texto} autoFocus onChange={(e) => setTexto(e.target.value)}
        placeholder="Ex.: sem batata" />
      {texto && (
        <button type="button" className="mt-2 text-sm font-medium text-red-700 hover:underline" onClick={() => setTexto('')}>Apagar comentário</button>
      )}
    </Modal>
  )
}

export function DialogoDesconto({ pedido, aoConfirmar, aoFechar }: {
  pedido: Pedido
  aoConfirmar: (dados: { valor: number | null; percentagem: number | null }) => Promise<void>
  aoFechar: () => void
}) {
  const [modo, setModo] = useState<'percentagem' | 'valor'>('percentagem')
  const [entrada, setEntrada] = useState('')
  const [aProcessar, setAProcessar] = useState(false)
  const numero = Number(entrada)
  const valido = entrada !== '' && Number.isFinite(numero) && numero >= 0 && (modo === 'percentagem' ? numero <= 100 : numero <= pedido.subtotal)
  const previsto = !valido ? null : modo === 'percentagem' ? Math.round(pedido.subtotal * numero) / 100 : numero

  return (
    <Modal titulo="Desconto no pedido" aoFechar={aoFechar}
      rodape={<Botoes aoCancelar={aoFechar} texto="Aplicar" aProcessar={aProcessar} desactivado={!valido}
        aoConfirmar={() => {
          setAProcessar(true)
          void aoConfirmar(modo === 'percentagem' ? { valor: null, percentagem: numero } : { valor: numero, percentagem: null }).finally(() => setAProcessar(false))
        }} />}>
      <div className="mb-3 flex gap-2">
        {(['percentagem', 'valor'] as const).map((m) => (
          <button key={m} type="button" onClick={() => setModo(m)} className={modo === m ? 'btn-primario flex-1' : 'btn-secundario flex-1'}>
            {m === 'percentagem' ? 'Percentagem (%)' : 'Valor (MT)'}
          </button>
        ))}
      </div>
      <input type="number" inputMode="decimal" min={0} step="0.01" className="campo text-lg" value={entrada} onChange={(e) => setEntrada(e.target.value)} aria-label="Desconto" />
      <p className="mt-2 text-sm text-slate-600">
        Subtotal: {formatarMoeda(pedido.subtotal)}
        {previsto !== null && <> · Desconto: <strong>{formatarMoeda(previsto)}</strong> (calculado no servidor)</>}
      </p>
      <p className="mt-1 text-xs text-slate-500">Use 0 para retirar o desconto. A operação fica registada na auditoria.</p>
    </Modal>
  )
}

export function DialogoMesa({ titulo, mesas, aoEscolher, aoFechar }: {
  titulo: string
  mesas: Mesa[]
  aoEscolher: (mesa: Mesa) => void
  aoFechar: () => void
}) {
  return (
    <Modal titulo={titulo} aoFechar={aoFechar} largura="max-w-3xl">
      <GrelhaMesas mesas={mesas} aoEscolher={aoEscolher} />
    </Modal>
  )
}

/**
 * Mesas por zona, com a cor do estado (livre, ocupada, reservada, indisponível). Com mais de uma zona, primeiro escolhe-se a zona
 * (cartões) e só depois aparecem as mesas dessa zona; com uma só zona, as mesas aparecem logo.
 */
export function GrelhaMesas({ mesas, aoEscolher, desactivado, arrastarContas, zonaId, aoMudarZona }: {
  mesas: Mesa[]
  aoEscolher: (mesa: Mesa) => void
  desactivado?: boolean
  /** Na planta, arrastar uma mesa ocupada para outra transfere (livre) ou junta (ocupada) as contas. */
  arrastarContas?: boolean
  /** Zona escolhida guardada fora (ex.: o POS lembra-a entre vendas); sem isto, a escolha fica só nesta grelha. */
  zonaId?: number | null
  aoMudarZona?: (zonaId: number | null) => void
}) {
  const cores: Record<Mesa['estado'], string> = {
    Livre: 'border-green-300 bg-green-50',
    Ocupada: 'border-red-300 bg-red-50',
    Reservada: 'border-amber-300 bg-amber-50',
    Indisponivel: 'border-slate-300 bg-slate-100 opacity-50',
  }
  const { tem, utilizador } = useSessao()
  const zonas = zonasDasMesas(mesas)
  const [zonaLocal, setZonaLocal] = useState<number | null>(null)
  const zonaEscolhida = aoMudarZona ? zonaId ?? null : zonaLocal
  const escolherZona = aoMudarZona ?? setZonaLocal
  const zona = zonas.length === 1 ? zonas[0] : zonas.find((z) => z.id === zonaEscolhida) ?? null
  // Lista (a de sempre) ou planta da sala: a escolha fica neste aparelho. Só aparece com alguma mesa desenhada na zona.
  const [vista, setVista] = useState<VistaMesas>(lerVistaMesas)
  const temPlanta = !!zona?.mesas.some((m) => m.plantaX != null)
  const plantas = usePlantas(temPlanta && vista === 'planta')
  const [mover, setMover] = useState<{ origem: Mesa; destino: Mesa } | null>(null)
  const podeMover = arrastarContas && !desactivado && tem('pos.transferir-mesa')
  const mudarVista = (v: VistaMesas) => {
    setVista(v)
    guardarVistaMesas(v)
  }

  const botao = (m: Mesa, naPlanta: boolean, redonda = false) => {
    const desactivada = desactivado || m.estado === 'Indisponivel'
    const deOutro = mesaDeOutro(m, utilizador?.id, tem(P.posMesasOutros))
    return (
      <button key={m.id} type="button" disabled={desactivada} onClick={() => aoEscolher(m)} aria-label={naPlanta ? `Mesa ${m.nome}` : undefined}
        className={`flex flex-col items-center justify-center overflow-hidden border-2 px-1 ${cores[m.estado === 'Livre' && m.reserva?.confirmar ? 'Reservada' : m.estado]} disabled:cursor-not-allowed ${naPlanta ? `h-full w-full ${redonda ? 'rounded-full' : 'rounded-lg'}` : 'min-h-20 rounded-xl'}`}>
        <span className={`${naPlanta ? 'text-base' : 'text-lg'} font-bold leading-tight`}>{m.nome}</span>
        <span className="max-w-full truncate text-xs">{m.estado === 'Ocupada' ? (deOutro ? 'Ocupada' : formatarMoeda(m.totalAberto)) : m.estado === 'Indisponivel' ? 'Indisponível' : m.estado}</span>
        {m.pedidosAbertos > 1 && <span className="text-[11px] font-semibold">{m.pedidosAbertos} contas</span>}
        {m.nomeCliente && <span className="max-w-full truncate text-[11px] font-semibold">{m.nomeCliente}</span>}
        {m.reserva && m.estado !== 'Ocupada' && <span className="max-w-full truncate text-[11px] font-semibold text-amber-800" title={descreverReserva(m.reserva)}>{`Reserva ${horaLocal(m.reserva.inicioUtc)} ${m.reserva.nomeCliente}`}</span>}
        {m.responsavel && (
          <span className="flex max-w-full items-center gap-1 truncate text-[11px] text-slate-600">
            {deOutro && <Lock className="h-3 w-3 shrink-0" aria-hidden />}{m.responsavel}
          </span>
        )}
      </button>
    )
  }

  return (
    <>
      {mesas.length === 0 && <Alerta tipo="info">Não há mesas configuradas.</Alerta>}
      {zonas.length > 1 && !zona && <CartoesZonas zonas={zonas} aoEscolher={escolherZona} />}
      {zonas.length > 1 && zona && <BarraZona zonas={zonas} zonaId={zona.id} aoMudar={escolherZona} aoVoltar={() => escolherZona(null)} />}
      {temPlanta && <EscolhaVistaMesas vista={vista} aoMudar={mudarVista} />}
      {zona && [zona].map(({ nome: z, mesas: daZona }) => {
        const desenhadas = daZona.filter((m) => m.plantaX != null)
        const naPlanta = temPlanta && vista === 'planta' && desenhadas.length > 0
        const restantes = naPlanta ? daZona.filter((m) => m.plantaX == null) : daZona
        return (
          <section key={z} className="mb-4" aria-label={`Mesas de ${z}`}>
            {zonas.length === 1 && <h3 className="mb-2 text-sm font-semibold text-slate-600">{z}</h3>}
            {naPlanta && (
              <PlantaZona mesas={desenhadas} colunas={desenhadas[0].zonaColunas ?? COLUNAS_PADRAO} linhas={desenhadas[0].zonaLinhas ?? LINHAS_PADRAO}
                planta={plantas?.find((p) => p.zonaId === desenhadas[0].zonaId)}
                rotulo={`Planta de ${z}`} mesa={(m, redonda) => botao(m, true, redonda)}
                aoLargarSobre={podeMover ? (origem, destino) => setMover({ origem, destino }) : undefined}
                podeArrastar={(m) => m.estado === 'Ocupada' && !mesaDeOutro(m, utilizador?.id, tem(P.posMesasOutros))} />
            )}
            {restantes.length > 0 && (
              <div className={`grid grid-cols-3 gap-2 sm:grid-cols-5 ${naPlanta ? 'mt-2' : ''}`}>
                {restantes.map((m) => botao(m, false))}
              </div>
            )}
          </section>
        )
      })}
      {mover && <MoverConta origem={mover.origem} destino={mover.destino} aoFechar={() => setMover(null)} />}
    </>
  )
}

/**
 * Nome do cliente de uma conta: ao abrir uma mesa (configuração «Nome do cliente ao abrir a mesa») ou para o corrigir depois.
 * Obrigatório: não deixa continuar sem nome. Com `aoSaltar` (mesa nova, opcional) mostra «Sem nome».
 */
export function DialogoNomeCliente({ titulo, inicial = '', obrigatorio, aviso, aoConfirmar, aoSaltar, aoFechar }: {
  titulo: string
  inicial?: string
  obrigatorio: boolean
  aviso?: string
  aoConfirmar: (nome: string) => void | Promise<void>
  aoSaltar?: () => void
  aoFechar: () => void
}) {
  const [nome, setNome] = useState(inicial)
  const [aProcessar, setAProcessar] = useState(false)
  const valido = !obrigatorio || nome.trim().length > 0
  const confirmar = () => {
    if (!valido) return
    setAProcessar(true)
    void Promise.resolve(aoConfirmar(nome.trim())).finally(() => setAProcessar(false))
  }
  return (
    <Modal titulo={titulo} aoFechar={aoFechar}
      rodape={<>
        {aoSaltar && <button type="button" className="btn-secundario mr-auto" onClick={aoSaltar}>Sem nome</button>}
        <Botoes aoCancelar={aoFechar} texto="Continuar" aProcessar={aProcessar} desactivado={!valido} aoConfirmar={confirmar} />
      </>}>
      <form onSubmit={(e) => { e.preventDefault(); confirmar() }}>
        {aviso && <p className="mb-3 text-sm text-slate-600">{aviso}</p>}
        <label htmlFor="nomeClienteMesa" className="rotulo">Nome do cliente {obrigatorio ? '(obrigatório)' : '(opcional)'}</label>
        <input id="nomeClienteMesa" className="campo" maxLength={150} value={nome} autoFocus autoComplete="off"
          onChange={(e) => setNome(e.target.value)} placeholder="Ex.: Sr. João" />
      </form>
    </Modal>
  )
}

export function DialogoEntrega({ tipo, aoConfirmar, aoFechar }: {
  tipo: 'TakeAway' | 'Delivery'
  aoConfirmar: (dados: { nome: string; contacto: string; endereco: string }) => void
  aoFechar: () => void
}) {
  const [nome, setNome] = useState('')
  const [contacto, setContacto] = useState('')
  const [endereco, setEndereco] = useState('')
  const valido = tipo === 'TakeAway' || (nome.trim().length > 0 && contacto.trim().length > 0 && endereco.trim().length > 0)
  return (
    <Modal titulo={tipo === 'Delivery' ? 'Novo pedido Delivery' : 'Novo pedido Take Away'} aoFechar={aoFechar}
      rodape={<Botoes aoCancelar={aoFechar} texto="Continuar" desactivado={!valido}
        aoConfirmar={() => aoConfirmar({ nome: nome.trim(), contacto: contacto.trim(), endereco: endereco.trim() })} />}>
      <div className="space-y-4">
        <p className="text-sm text-slate-600">O {tipo === 'Delivery' ? 'nome, o contacto e o endereço saem' : 'nome e o contacto saem'} no recibo de pagamento.</p>
        <div>
          <label htmlFor="nomeEntrega" className="rotulo">Nome do cliente {tipo === 'Delivery' ? '(obrigatório)' : '(opcional)'}</label>
          <input id="nomeEntrega" className="campo" maxLength={150} value={nome} onChange={(e) => setNome(e.target.value)} autoComplete="off" />
        </div>
        <div>
          <label htmlFor="contactoEntrega" className="rotulo">Contacto {tipo === 'Delivery' ? '(obrigatório)' : '(opcional)'}</label>
          <input id="contactoEntrega" type="tel" className="campo" maxLength={200} value={contacto} onChange={(e) => setContacto(e.target.value)} placeholder="84 000 0000" />
        </div>
        {tipo === 'Delivery' && (
          <div>
            <label htmlFor="enderecoEntrega" className="rotulo">Endereço de entrega (obrigatório)</label>
            <textarea id="enderecoEntrega" rows={2} className="campo py-2" maxLength={1000} value={endereco} onChange={(e) => setEndereco(e.target.value)} />
            <p className="mt-1 text-xs text-slate-500">A taxa de entrega configurada é acrescentada pelo servidor.</p>
          </div>
        )}
      </div>
    </Modal>
  )
}
