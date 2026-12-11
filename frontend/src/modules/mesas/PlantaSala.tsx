import { useMemo, useRef, useState, type PointerEvent as EventoPonteiro } from 'react'
import { ImagePlus, Loader2, RotateCw, Trash2, Undo2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { ElementoPlanta, ImagemGuardada, Mesa, PlantaZona, TipoElementoPlanta, Zona } from '../../types/api'
import { COLUNAS_PADRAO, estiloNaPlanta, estiloQuadricula, LINHAS_PADRAO, sobrepoe, TAMANHO_PADRAO, TIPOS_ELEMENTO, type Retangulo } from '../../utils/planta'
import { DesenhoElemento, FundoPlanta } from './PlantaMesas'

/** Mesa no desenho: posição (null = por desenhar), tamanho em casas e forma. */
interface Posicao { x: number | null; y: number | null; l: number; a: number; redonda: boolean }
/** Elemento no desenho, com uma chave local (os elementos não têm nome). */
type Elemento = ElementoPlanta & { k: number }
type Seleccao = { t: 'm'; id: number } | { t: 'e'; k: number } | null

const TAMANHO_MAXIMO = 8
const limitar = (v: number, min: number, max: number) => Math.max(min, Math.min(max, v))
const retElemento = (e: ElementoPlanta): Retangulo => ({ x: e.x, y: e.y, l: e.largura, a: e.altura })

function posicoesDe(mesas: Mesa[]): Record<number, Posicao> {
  return Object.fromEntries(mesas.map((m) => [m.id, {
    x: m.plantaX ?? null, y: m.plantaY ?? null, l: m.plantaLargura ?? TAMANHO_PADRAO, a: m.plantaAltura ?? TAMANHO_PADRAO, redonda: !!m.plantaRedonda,
  }]))
}

/** Primeiro lugar livre (da esquerda para a direita, de cima para baixo) para l × a casas. */
function lugarLivre(ocupados: Retangulo[], l: number, a: number, colunas: number, linhas: number): { x: number; y: number } | null {
  for (let y = 0; y + a <= linhas; y++)
    for (let x = 0; x + l <= colunas; x++)
      if (!ocupados.some((o) => sobrepoe(o, { x, y, l, a }))) return { x, y }
  return null
}

/**
 * Desenho da planta da sala de cada zona: quadrícula onde se colocam as mesas (tamanho e forma), paredes, balcão, portas e outros
 * elementos de referência, e uma foto ou desenho da sala por baixo.
 */
export function PlantaSala({ zonas, mesas, aoFechar, aoGuardar }: {
  zonas: Zona[]
  mesas: Mesa[]
  aoFechar: () => void
  aoGuardar: () => Promise<void>
}) {
  const activas = zonas.filter((z) => z.activo)
  const [zonaId, setZonaId] = useState<number | null>(activas[0]?.id ?? null)
  const plantas = useDados(() => api.get<PlantaZona[]>('/api/zonas/plantas'), [])
  const zona = activas.find((z) => z.id === zonaId) ?? null

  if (!zona || !plantas.dados)
    return (
      <Modal titulo="Desenhar sala" aoFechar={aoFechar}>
        {activas.length === 0 ? <Alerta tipo="info">Crie primeiro uma zona e as suas mesas.</Alerta>
          : plantas.erro ? <Alerta tipo="erro">{plantas.erro}</Alerta> : <Carregando />}
      </Modal>
    )
  return (
    <EditorZona key={zona.id} zona={zona} zonas={activas} planta={plantas.dados.find((p) => p.zonaId === zona.id) ?? null}
      mesas={mesas.filter((m) => m.zonaId === zona.id && m.activo)} aoMudarZona={setZonaId} aoFechar={aoFechar} aoGuardar={aoGuardar} />
  )
}

function EditorZona({ zona, zonas, planta, mesas, aoMudarZona, aoFechar, aoGuardar }: {
  zona: Zona
  zonas: Zona[]
  planta: PlantaZona | null
  mesas: Mesa[]
  aoMudarZona: (id: number) => void
  aoFechar: () => void
  aoGuardar: () => Promise<void>
}) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const inicial = useMemo(() => ({
    colunas: planta?.colunas ?? zona.plantaColunas ?? COLUNAS_PADRAO,
    linhas: planta?.linhas ?? zona.plantaLinhas ?? LINHAS_PADRAO,
    posicoes: posicoesDe(mesas),
    elementos: (planta?.elementos ?? []).map((e, k) => ({ ...e, k })),
    fundo: planta?.fundoUrl ?? null,
  }), [planta, zona, mesas])
  const [colunas, setColunas] = useState(inicial.colunas)
  const [linhas, setLinhas] = useState(inicial.linhas)
  const [posicoes, setPosicoes] = useState<Record<number, Posicao>>(inicial.posicoes)
  const [elementos, setElementos] = useState<Elemento[]>(inicial.elementos)
  const [fundo, setFundo] = useState<string | null>(inicial.fundo)
  const [sel, setSel] = useState<Seleccao>(null)
  const [alterado, setAlterado] = useState(false)
  const [aGuardar, setAGuardar] = useState(false)
  const [aCarregar, setACarregar] = useState(false)
  const quadro = useRef<HTMLDivElement>(null)
  const ficheiro = useRef<HTMLInputElement>(null)
  const arrasto = useRef<{ s: Exclude<Seleccao, null>; dx: number; dy: number } | null>(null)
  const proximaChave = useRef(inicial.elementos.length)

  const repor = () => {
    setColunas(inicial.colunas)
    setLinhas(inicial.linhas)
    setPosicoes(inicial.posicoes)
    setElementos(inicial.elementos)
    setFundo(inicial.fundo)
    setSel(null)
    setAlterado(false)
  }
  const mudar = <T,>(definir: (v: T) => void) => (v: T) => { definir(v); setAlterado(true) }

  /** Planta mal feita: tudo por desenhar, sem elementos nem fundo, quadrícula padrão. Só fica apagada ao gravar (antes, «Desfazer»). */
  const apagarPlanta = () => {
    if (!window.confirm(`Apagar a planta de ${zona.nome}? As mesas não são apagadas: ficam todas «por desenhar». Só fica apagada quando gravar.`)) return
    setPosicoes((actual) => Object.fromEntries(Object.entries(actual).map(([id, p]) => [id, { ...p, x: null, y: null }])))
    setElementos([])
    setFundo(null)
    setColunas(COLUNAS_PADRAO)
    setLinhas(LINHAS_PADRAO)
    setSel(null)
    setAlterado(true)
  }
  const temDesenho = mesas.some((m) => posicoes[m.id]?.x != null) || elementos.length > 0 || fundo !== null

  const alterarMesa = (id: number, p: Partial<Posicao>) => {
    setPosicoes((actual) => ({ ...actual, [id]: { ...actual[id], ...p } }))
    setAlterado(true)
  }
  const alterarElemento = (k: number, p: Partial<ElementoPlanta>) => {
    setElementos((actual) => actual.map((e) => (e.k === k ? { ...e, ...p } : e)))
    setAlterado(true)
  }

  const desenhadas = mesas.filter((m) => posicoes[m.id]?.x != null)
  const porDesenhar = mesas.filter((m) => posicoes[m.id]?.x == null)
  const retMesa = (id: number): Retangulo | null => {
    const p = posicoes[id]
    return p?.x == null || p.y == null ? null : { x: p.x, y: p.y, l: p.l, a: p.a }
  }

  // Problemas que impedem gravar: mesas sobrepostas, elementos por cima de mesas, ou coisas fora da quadrícula (ex.: depois de a reduzir).
  const problemas = useMemo(() => {
    const comErro = new Set<string>()
    let sobreposicao = false
    let fora = false
    let semTexto = false
    const foraDaPlanta = (r: Retangulo) => r.x + r.l > colunas || r.y + r.a > linhas
    desenhadas.forEach((m, i) => {
      const r = retMesa(m.id)!
      if (foraDaPlanta(r)) { comErro.add(`m${m.id}`); fora = true }
      desenhadas.slice(i + 1).forEach((o) => {
        if (sobrepoe(r, retMesa(o.id)!)) { comErro.add(`m${m.id}`); comErro.add(`m${o.id}`); sobreposicao = true }
      })
    })
    for (const e of elementos) {
      const r = retElemento(e)
      if (foraDaPlanta(r)) { comErro.add(`e${e.k}`); fora = true }
      if (e.tipo === 'Texto' && !e.texto?.trim()) { comErro.add(`e${e.k}`); semTexto = true }
      for (const m of desenhadas)
        if (sobrepoe(r, retMesa(m.id)!)) { comErro.add(`e${e.k}`); comErro.add(`m${m.id}`); sobreposicao = true }
    }
    const aviso = sobreposicao ? 'Há mesas sobrepostas ou elementos por cima de mesas (a vermelho): afaste-os antes de gravar.'
      : fora ? 'Há mesas ou elementos fora da planta (a vermelho): mova-os ou aumente a planta.'
        : semTexto ? 'Escreva o texto dos elementos «Texto» (a vermelho).' : null
    return { comErro, aviso }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [posicoes, elementos, colunas, linhas, mesas])

  const ocupados = (excepto?: string) => [
    ...desenhadas.filter((m) => `m${m.id}` !== excepto).map((m) => retMesa(m.id)!),
    ...elementos.filter((e) => `e${e.k}` !== excepto).map(retElemento),
  ]

  const colocar = (m: Mesa) => {
    const p = posicoes[m.id]
    const lugar = lugarLivre(ocupados(), p.l, p.a, colunas, linhas)
    if (!lugar) return avisos.erro(`Não há espaço livre para a mesa ${m.nome}. Aumente a planta ou afaste as outras mesas.`)
    alterarMesa(m.id, lugar)
    setSel({ t: 'm', id: m.id })
  }

  const acrescentar = (tipo: TipoElementoPlanta) => {
    const t = TIPOS_ELEMENTO[tipo]
    const l = Math.min(t.l, colunas)
    const a = Math.min(t.a, linhas)
    const lugar = lugarLivre(ocupados(), l, a, colunas, linhas)
    if (!lugar) return avisos.erro(`Não há espaço livre para ${t.nome.toLowerCase()}. Aumente a planta ou afaste as mesas.`)
    const k = proximaChave.current++
    setElementos((actual) => [...actual, { k, tipo, x: lugar.x, y: lugar.y, largura: l, altura: a, texto: tipo === 'Texto' ? 'Texto' : null }])
    setAlterado(true)
    setSel({ t: 'e', k })
  }

  /** Casa da planta debaixo do ponteiro. */
  const casa = (e: EventoPonteiro) => {
    const r = quadro.current!.getBoundingClientRect()
    return { x: Math.floor(((e.clientX - r.left) / r.width) * colunas), y: Math.floor(((e.clientY - r.top) / r.height) * linhas) }
  }

  const mover = (s: Exclude<Seleccao, null>, x: number, y: number) => {
    if (s.t === 'm') {
      const p = posicoes[s.id]
      alterarMesa(s.id, { x: limitar(x, 0, colunas - p.l), y: limitar(y, 0, linhas - p.a) })
    } else {
      const e = elementos.find((v) => v.k === s.k)!
      alterarElemento(s.k, { x: limitar(x, 0, colunas - e.largura), y: limitar(y, 0, linhas - e.altura) })
    }
  }

  const PASSOS: Record<string, [number, number]> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }
  const tecla = (s: Exclude<Seleccao, null>, r: Retangulo, t: string) => {
    if (!PASSOS[t]) return false
    mover(s, r.x + PASSOS[t][0], r.y + PASSOS[t][1])
    return true
  }

  const comecarArrasto = (e: EventoPonteiro, s: Exclude<Seleccao, null>, r: Retangulo) => {
    setSel(s)
    const c = casa(e)
    arrasto.current = { s, dx: c.x - r.x, dy: c.y - r.y }
    quadro.current?.setPointerCapture?.(e.pointerId)
  }

  const carregarFundo = async (f: File) => {
    setACarregar(true)
    try {
      const dados = new FormData()
      dados.append('ficheiro', f)
      setFundo((await api.post<ImagemGuardada>('/api/imagens/carregar?uso=planta', dados)).url)
      setAlterado(true)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível carregar a imagem.'))
    } finally {
      setACarregar(false)
    }
  }

  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put(`/api/zonas/${zona.id}/planta`, {
        versao: planta?.versao ?? zona.plantaVersao ?? 0, colunas, linhas, fundoUrl: fundo,
        mesas: mesas.map((m) => ({ mesaId: m.id, x: posicoes[m.id].x, y: posicoes[m.id].y, largura: posicoes[m.id].l, altura: posicoes[m.id].a, redonda: posicoes[m.id].redonda })),
        elementos: elementos.map((e) => ({ tipo: e.tipo, x: e.x, y: e.y, largura: e.largura, altura: e.altura, texto: e.texto?.trim() || null })),
      })
      avisos.sucesso(`Planta de ${zona.nome} gravada.`)
      setAlterado(false)
      await aoGuardar()
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível gravar a planta.'))
    } finally {
      setAGuardar(false)
    }
  }

  const fechar = () => {
    if (alterado && !window.confirm('A planta tem alterações por gravar. Fechar sem gravar?')) return
    aoFechar()
  }
  const mudarZona = (id: number) => {
    if (alterado && !window.confirm('A planta desta zona tem alterações por gravar. Mudar de zona sem gravar?')) return
    aoMudarZona(id)
  }

  const mesaSel = sel?.t === 'm' ? mesas.find((m) => m.id === sel.id) ?? null : null
  const pSel = mesaSel ? posicoes[mesaSel.id] : null
  const elSel = sel?.t === 'e' ? elementos.find((e) => e.k === sel.k) ?? null : null

  return (
    <Modal titulo="Desenhar sala" aoFechar={fechar} largura="max-w-6xl"
      rodape={(
        <div className="flex flex-wrap justify-end gap-2">
          <button type="button" className="btn-secundario" onClick={fechar}>Fechar</button>
          <button type="button" className="btn-secundario" disabled={!alterado} onClick={repor}>
            <Undo2 className="h-4 w-4" aria-hidden /> Desfazer alterações
          </button>
          <button type="button" className="btn-primario" disabled={!podeGravar || !alterado || !!problemas.aviso || aGuardar || aCarregar} onClick={() => void guardar()}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Gravar planta
          </button>
        </div>
      )}>
      <div className="space-y-3">
        <div className="flex flex-wrap items-end gap-3">
          <div>
            <label htmlFor="plantaZona" className="rotulo">Zona</label>
            <select id="plantaZona" className="campo" value={zona.id} onChange={(e) => mudarZona(Number(e.target.value))}>
              {zonas.map((z) => <option key={z.id} value={z.id}>{z.nome}</option>)}
            </select>
          </div>
          <div>
            <label htmlFor="plantaColunas" className="rotulo">Largura (casas)</label>
            <input id="plantaColunas" type="number" min={8} max={60} className="campo w-24" value={colunas}
              onChange={(e) => mudar(setColunas)(limitar(Number(e.target.value) || 8, 8, 60))} />
          </div>
          <div>
            <label htmlFor="plantaLinhas" className="rotulo">Altura (casas)</label>
            <input id="plantaLinhas" type="number" min={6} max={40} className="campo w-24" value={linhas}
              onChange={(e) => mudar(setLinhas)(limitar(Number(e.target.value) || 6, 6, 40))} />
          </div>
          <div className="flex gap-2">
            <input ref={ficheiro} type="file" accept="image/*" className="hidden" aria-label="Foto de fundo da planta"
              onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) void carregarFundo(f) }} />
            <button type="button" className="btn-secundario" disabled={!podeGravar || aCarregar} onClick={() => ficheiro.current?.click()}>
              {aCarregar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <ImagePlus className="h-4 w-4" aria-hidden />}
              {fundo ? 'Trocar foto de fundo' : 'Foto de fundo'}
            </button>
            {fundo && <button type="button" className="btn-secundario" onClick={() => mudar(setFundo)(null)}>Retirar foto</button>}
            <button type="button" className="btn-secundario text-red-700" disabled={!temDesenho} onClick={apagarPlanta}>
              <Trash2 className="h-4 w-4" aria-hidden /> Apagar planta
            </button>
          </div>
          <p className="flex-1 text-sm text-slate-600">
            Toque numa mesa «por desenhar» para a pôr na planta; arraste as mesas e os elementos (ou use as setas) para os mudar de sítio.
          </p>
        </div>
        {problemas.aviso && <Alerta tipo="erro">{problemas.aviso}</Alerta>}
        <div className="flex flex-col gap-3 lg:flex-row">
          <div className="min-w-0 flex-1 overflow-x-auto">
            <div ref={quadro} role="group" aria-label={`Planta de ${zona.nome}`}
              className="touch-none select-none rounded-lg bg-superficie ring-1 ring-slate-300"
              style={{ ...estiloQuadricula(colunas, linhas, true), minWidth: `${colunas * 22}px` }}
              onPointerMove={(e) => {
                if (!arrasto.current) return
                const c = casa(e)
                mover(arrasto.current.s, c.x - arrasto.current.dx, c.y - arrasto.current.dy)
              }}
              onPointerUp={() => { arrasto.current = null }}
              onPointerCancel={() => { arrasto.current = null }}>
              <FundoPlanta url={fundo} />
              {elementos.map((e) => {
                const r = retElemento(e)
                const s = { t: 'e', k: e.k } as const
                const escolhido = sel?.t === 'e' && sel.k === e.k
                return (
                  <button key={e.k} type="button" style={estiloNaPlanta(r, colunas, linhas)} className="absolute"
                    aria-label={`Elemento ${TIPOS_ELEMENTO[e.tipo].nome}${e.texto ? ` ${e.texto}` : ''}`} aria-pressed={escolhido}
                    onClick={() => setSel(s)}
                    onKeyDown={(ev) => { if (tecla(s, r, ev.key)) ev.preventDefault() }}
                    onPointerDown={(ev) => comecarArrasto(ev, s, r)}>
                    <DesenhoElemento elemento={{ ...e, x: 0, y: 0 }} colunas={e.largura} linhas={e.altura}
                      classeExtra={`${problemas.comErro.has(`e${e.k}`) ? 'ring-2 ring-red-600' : escolhido ? 'ring-2 ring-primaria-600' : ''}`} />
                  </button>
                )
              })}
              {desenhadas.map((m) => {
                const r = retMesa(m.id)!
                const s = { t: 'm', id: m.id } as const
                const erro = problemas.comErro.has(`m${m.id}`)
                const escolhida = sel?.t === 'm' && sel.id === m.id
                return (
                  <button key={m.id} type="button" style={estiloNaPlanta(r, colunas, linhas)}
                    aria-label={`Mesa ${m.nome}`} aria-pressed={escolhida}
                    className={`flex items-center justify-center border-2 text-sm font-bold ${posicoes[m.id].redonda ? 'rounded-full' : 'rounded-md'}
                      ${erro ? 'border-red-600 bg-red-100' : escolhida ? 'border-primaria-600 bg-primaria-100' : 'border-slate-500 bg-slate-100'}`}
                    onClick={() => setSel(s)}
                    onKeyDown={(e) => { if (tecla(s, r, e.key)) e.preventDefault() }}
                    onPointerDown={(e) => comecarArrasto(e, s, r)}>
                    {m.nome}
                  </button>
                )
              })}
            </div>
          </div>
          <div className="w-full space-y-3 lg:w-64">
            <section aria-label="Mesas por desenhar">
              <h3 className="mb-1 text-sm font-semibold text-slate-700">Por desenhar ({porDesenhar.length})</h3>
              {porDesenhar.length === 0 ? <p className="text-sm text-slate-500">Todas as mesas desta zona estão na planta.</p> : (
                <div className="flex flex-wrap gap-1.5">
                  {porDesenhar.map((m) => (
                    <button key={m.id} type="button" className="btn-secundario min-h-9 px-3 text-sm" aria-label={`Pôr a mesa ${m.nome} na planta`}
                      onClick={() => colocar(m)}>
                      {m.nome}
                    </button>
                  ))}
                </div>
              )}
            </section>
            <section aria-label="Acrescentar elementos">
              <h3 className="mb-1 text-sm font-semibold text-slate-700">Acrescentar</h3>
              <div className="flex flex-wrap gap-1.5">
                {(Object.keys(TIPOS_ELEMENTO) as TipoElementoPlanta[]).map((t) => (
                  <button key={t} type="button" className="btn-secundario min-h-9 px-2 text-xs" onClick={() => acrescentar(t)}>
                    {TIPOS_ELEMENTO[t].nome}
                  </button>
                ))}
              </div>
            </section>
            {mesaSel && pSel && pSel.x != null && (
              <section aria-label={`Mesa ${mesaSel.nome} seleccionada`} className="space-y-2 rounded-lg bg-slate-50 p-3 ring-1 ring-slate-200">
                <h3 className="text-sm font-semibold">Mesa {mesaSel.nome} <span className="font-normal text-slate-500">({mesaSel.capacidade} lugares)</span></h3>
                <div className="flex gap-2">
                  <div>
                    <label htmlFor="mesaLargura" className="rotulo">Largura</label>
                    <input id="mesaLargura" type="number" min={1} max={TAMANHO_MAXIMO} className="campo w-20" value={pSel.l}
                      onChange={(e) => alterarMesa(mesaSel.id, { l: limitar(Number(e.target.value) || 1, 1, TAMANHO_MAXIMO) })} />
                  </div>
                  <div>
                    <label htmlFor="mesaAltura" className="rotulo">Altura</label>
                    <input id="mesaAltura" type="number" min={1} max={TAMANHO_MAXIMO} className="campo w-20" value={pSel.a}
                      onChange={(e) => alterarMesa(mesaSel.id, { a: limitar(Number(e.target.value) || 1, 1, TAMANHO_MAXIMO) })} />
                  </div>
                </div>
                <label className="flex items-center gap-2 text-sm">
                  <input type="checkbox" checked={pSel.redonda} onChange={(e) => alterarMesa(mesaSel.id, { redonda: e.target.checked })} /> Mesa redonda
                </label>
                <div className="flex gap-1.5">
                  <button type="button" className="btn-secundario min-h-9 flex-1 px-2 text-sm" onClick={() => alterarMesa(mesaSel.id, { l: pSel.a, a: pSel.l })}>
                    <RotateCw className="h-4 w-4" aria-hidden /> Rodar 90°
                  </button>
                  <button type="button" className="btn-secundario min-h-9 flex-1 px-2 text-sm" onClick={() => { alterarMesa(mesaSel.id, { x: null, y: null }); setSel(null) }}>
                    Retirar da planta
                  </button>
                </div>
              </section>
            )}
            {elSel && (
              <section aria-label={`${TIPOS_ELEMENTO[elSel.tipo].nome} seleccionado`} className="space-y-2 rounded-lg bg-slate-50 p-3 ring-1 ring-slate-200">
                <h3 className="text-sm font-semibold">{TIPOS_ELEMENTO[elSel.tipo].nome}</h3>
                <div className="flex gap-2">
                  <div>
                    <label htmlFor="elLargura" className="rotulo">Largura</label>
                    <input id="elLargura" type="number" min={1} max={60} className="campo w-20" value={elSel.largura}
                      onChange={(e) => alterarElemento(elSel.k, { largura: limitar(Number(e.target.value) || 1, 1, 60) })} />
                  </div>
                  <div>
                    <label htmlFor="elAltura" className="rotulo">Altura</label>
                    <input id="elAltura" type="number" min={1} max={60} className="campo w-20" value={elSel.altura}
                      onChange={(e) => alterarElemento(elSel.k, { altura: limitar(Number(e.target.value) || 1, 1, 60) })} />
                  </div>
                </div>
                <div>
                  <label htmlFor="elTexto" className="rotulo">{elSel.tipo === 'Texto' ? 'Texto' : 'Texto (opcional)'}</label>
                  <input id="elTexto" className="campo" maxLength={60} value={elSel.texto ?? ''} placeholder={TIPOS_ELEMENTO[elSel.tipo].rotulo}
                    onChange={(e) => alterarElemento(elSel.k, { texto: e.target.value })} />
                </div>
                <div className="flex gap-1.5">
                  <button type="button" className="btn-secundario min-h-9 flex-1 px-2 text-sm" onClick={() => alterarElemento(elSel.k, { largura: elSel.altura, altura: elSel.largura })}>
                    <RotateCw className="h-4 w-4" aria-hidden /> Rodar 90°
                  </button>
                  <button type="button" className="btn-secundario min-h-9 flex-1 px-2 text-sm text-red-700"
                    onClick={() => { setElementos((a) => a.filter((e) => e.k !== elSel.k)); setAlterado(true); setSel(null) }}>
                    <Trash2 className="h-4 w-4" aria-hidden /> Apagar
                  </button>
                </div>
              </section>
            )}
          </div>
        </div>
      </div>
    </Modal>
  )
}
