import { useLayoutEffect, useMemo, useRef, useState, type CSSProperties } from 'react'
import { createPortal } from 'react-dom'
import type { ItemMenu, MenuGerado } from '../../types/api'
import { svgQr } from '../../utils/qrPagamento'
import { CORES_CAPULANA, ESTILOS, colunas, dimensoesFolha, enderecoPublico, iniciais, type Estilo } from './modelos'
import { blocosDoMenu, espacoAntes, paginar, type Bloco, type Coluna, type Medidas, type Pagina } from './paginacao'

/**
 * Desenho de um menu (todos os modelos). As cores são as do modelo e não mudam com o tema claro/escuro do sistema: o menu é
 * papel ou ecrã de cliente. Impresso (`paginado`), o menu é montado em páginas com o tamanho exacto da folha: cabeçalho em todas
 * as páginas (completo na primeira, compacto nas outras), colunas cheias por igual e o rodapé no fim da última. No telemóvel e no
 * televisor é uma folha contínua.
 */

const MM = 96 / 25.4
// «always»: separador de milhares também com 4 algarismos («1 250,00»).
const formatador = new Intl.NumberFormat('pt-MZ', { minimumFractionDigits: 2, maximumFractionDigits: 2, useGrouping: 'always' as unknown as boolean })
const PAD = { v: 2.4, h: 2.6 }
/** Largura da barra lateral (em em). */
const LATERAL = 4.6
/** Altura das faixas de capulana (em em). */
const FAIXA_CAPULANA = 1.1

interface Contexto {
  menu: MenuGerado
  e: Estilo
  preco: (v: number) => string
  qr: string | null
  grande: boolean
}

function contextoDe(menu: MenuGerado, telemovel: boolean, grande: boolean): Contexto {
  // A cor de destaque do menu (se escolhida) substitui a do modelo.
  const e: Estilo = { ...ESTILOS[menu.modelo], ...(menu.corDestaque ? { destaque: menu.corDestaque } : {}) }
  const preco = (v: number) => `${formatador.format(v)}${menu.modelo === 'Ecra' ? '' : ` ${menu.simboloMoeda}`}`
  // No telemóvel o cliente já abriu o QR: não se mostra outra vez.
  const qr = menu.mostrarQr && menu.chavePublica && !telemovel ? svgQr(enderecoPublico(menu.chavePublica), '100%') : null
  return { menu, e, preco, qr, grande }
}

/** Tamanho base da letra em px (a impressão e o ecrã). */
function letraBase(menu: MenuGerado, ecra: boolean) {
  return (ecra ? 15 : menu.papel === 'A5' ? 13 : 14) * (menu.letraGrande ? 1.2 : 1) * (menu.modelo === 'ListaPrecos' ? 0.95 : 1)
}

/**
 * `paginado`: páginas do tamanho da folha (impressão, PDF e pré-visualização). `ecraCheio`: ocupa a janela (televisor; letra
 * maior no modelo ecrã). `telemovel`: uma coluna (duas nos cartões), para o QR aberto num telemóvel.
 */
export function MenuVisual({ menu, ecraCheio = false, telemovel = false, paginado = false }: { menu: MenuGerado; ecraCheio?: boolean; telemovel?: boolean; paginado?: boolean }) {
  if (paginado && !telemovel && !ecraCheio) return <MenuPaginado menu={menu} />
  return <MenuContinuo menu={menu} ecraCheio={ecraCheio} telemovel={telemovel} />
}

// ---------------------------------------------------------------- Menu em páginas

interface Disposicao {
  letra: number
  larguraColuna: number
  intervalo: number
  /** Colunas por página (o tríptico tem 2 na primeira, ao lado da capa). */
  colunas: (p: number) => number
  larguraInterior: number
  alturaInterior: number
  cartoes: number
}

function disposicao(menu: MenuGerado, escala: number): Disposicao {
  const e = ESTILOS[menu.modelo]
  const [l, a] = dimensoesFolha(menu.papel, menu.modelo)
  const letra = letraBase(menu, false) * escala
  const intervalo = 2.4 * letra
  const fotografias = menu.modelo === 'Fotografias'
  const triptico = menu.modelo === 'Triptico'
  const n = triptico ? 3 : fotografias ? 1 : colunas(menu.modelo, menu.papel)
  const larguraInterior = l * MM - 2 * PAD.h * letra - (e.cabecalho === 'lateral' ? LATERAL * letra : 0) - (e.painel ? 3.2 * letra : 0)
  const alturaInterior = a * MM - 2 * PAD.v * letra
  const larguraColuna = (larguraInterior - (n - 1) * intervalo) / n
  return {
    letra, larguraColuna, intervalo, larguraInterior, alturaInterior,
    colunas: (p) => (triptico && p === 0 ? 2 : n),
    cartoes: fotografias ? colunas(menu.modelo, menu.papel) : 0,
  }
}

interface Resultado { escala: number; paginas: Pagina[]; d: Disposicao }

function MenuPaginado({ menu }: { menu: MenuGerado }) {
  const chave = useMemo(() => JSON.stringify(menu), [menu])
  const [escala, setEscala] = useState(1)
  const [resultado, setResultado] = useState<Resultado | null>(null)
  const busca = useRef<{ chave: string; inicial: number; melhor: Resultado | null }>({ chave: '', inicial: 0, melhor: null })
  const medidor = useRef<HTMLDivElement>(null)
  const ctx = useMemo(() => contextoDe(menu, false, false), [menu])
  const d = useMemo(() => disposicao(menu, escala), [menu, escala])
  const blocos = useMemo(() => blocosDoMenu(menu, d.cartoes), [menu, d.cartoes])
  const pratos = pratosDoDia(menu)
  const triptico = menu.modelo === 'Triptico'

  // Menu novo: recomeça a procura da letra (só para «Ajustar à página»).
  if (busca.current.chave !== chave) {
    busca.current = { chave, inicial: 0, melhor: null }
    if (escala !== 1) setEscala(1)
  }

  useLayoutEffect(() => {
    const raiz = medidor.current
    if (!raiz) return
    const altura = (sel: string) => (raiz.querySelector<HTMLElement>(sel)?.getBoundingClientRect().height ?? 0)
    const alturas = blocos.map((_, i) => altura(`[data-bloco="${i}"]`))
    const L = d.letra
    const m: Medidas = { alturas, espacoGrupo: 1.3 * L, espacoSub: 0.6 * L, fecho: ctx.e.produto === 'caixa' ? 0.7 * L + 1.5 : 0 }
    const completo = triptico ? 0 : altura('[data-medir="cabecalho"]') + 1.2 * L
    const compacto = altura('[data-medir="compacto"]') + 1 * L
    const caixaPratos = pratos.length > 0 && !triptico ? altura('[data-medir="pratos"]') + 1.1 * L : 0
    const numero = altura('[data-medir="numero"]') + 0.4 * L
    const extras = (ctx.e.painel ? 2.8 * L : 0) + (ctx.e.faixaFim ? 1.6 * L : 0) + (ctx.e.cabecalho === 'capulana' ? 2 * FAIXA_CAPULANA * L : 0)
    const rodape = triptico || !(menu.rodape || ctx.qr) ? 0 : altura('[data-medir="rodape"]') + 1.4 * L
    const r = paginar(blocos, m, {
      disponivel: (p) => d.alturaInterior - (p === 0 ? completo + caixaPratos : compacto) - numero - extras - 3,
      colunas: d.colunas,
      rodape,
    })
    const atual: Resultado = { escala, paginas: r.paginas, d }
    const b = busca.current
    const acabar = (x: Resultado) => setResultado((antes) => (antes && JSON.stringify(antes) === JSON.stringify(x) ? antes : x))
    if (!menu.ajustarPagina) return acabar(atual)
    if (b.inicial === 0) { b.inicial = r.paginas.length; b.melhor = atual }
    if (b.inicial > 1) {
      // Quase cabe em menos páginas: encolhe a letra até 80 % para poupar uma página.
      if (r.paginas.length < b.inicial) return acabar(atual)
      if (escala > 0.81) return setEscala(Math.round((escala - 0.05) * 100) / 100)
      return acabar(b.melhor!)
    }
    // Uma página com espaço a sobrar: aumenta a letra (até 160 %) enquanto couber.
    if (r.paginas.length === 1 && r.ocupacao <= 0.97) {
      b.melhor = atual
      if (r.ocupacao < 0.82 && escala < 1.59) return setEscala(Math.round((escala + 0.05) * 100) / 100)
    }
    acabar(b.melhor!)
  }, [chave, escala, blocos, d, ctx, menu, pratos.length, triptico])

  // Caixa de altura zero: mede-se lá dentro sem alongar a página (senão a impressão ganhava uma folha em branco no fim).
  const medir = createPortal(
    <div aria-hidden style={{ position: 'absolute', left: 0, top: 0, width: 0, height: 0, overflow: 'hidden', visibility: 'hidden', pointerEvents: 'none' }}>
    <div ref={medidor} className="tema-claro" style={{ position: 'absolute', left: 0, top: 0, fontFamily: ctx.e.letra, fontSize: d.letra, lineHeight: 1.35, color: ctx.e.texto }}>
      <div style={{ width: d.larguraInterior }}>
        <div data-medir="cabecalho"><Cabecalho c={ctx} /></div>
        <div data-medir="compacto"><CabecalhoCompacto c={ctx} /></div>
        {pratos.length > 0 && <div data-medir="pratos"><PratosDoDia itens={pratos} c={ctx} /></div>}
        <div data-medir="rodape"><Rodape c={ctx} /></div>
        <div data-medir="numero"><NumeroPagina c={ctx} texto="Página 1 de 2" /></div>
      </div>
      <div style={{ width: d.larguraColuna }}>
        {blocos.map((b, i) => <div key={i} data-bloco={i}><BlocoMenu b={b} c={ctx} cartoes={d.cartoes} /></div>)}
      </div>
    </div>
    </div>,
    document.body,
  )

  return (
    <>
      {medir}
      {resultado && <Folhas r={resultado} c={ctx} pratos={pratos} />}
    </>
  )
}

function Folhas({ r, c, pratos }: { r: Resultado; c: Contexto; pratos: ItemMenu[] }) {
  const { menu, e } = c
  const { d } = r
  const [l, a] = dimensoesFolha(menu.papel, menu.modelo)
  const total = r.paginas.length
  const triptico = menu.modelo === 'Triptico'
  const lateral = e.cabecalho === 'lateral'
  const capulana = e.cabecalho === 'capulana'
  const L = d.letra
  return (
    <div className="menu-paginas">
      <style>{`.folha-menu { break-after: page; page-break-after: always } .folha-menu:last-child { break-after: auto; page-break-after: auto }
        @media screen { .folha-menu + .folha-menu { margin-top: 16px } .folha-menu { box-shadow: 0 0 0 1px rgba(0,0,0,.12) } }`}</style>
      {r.paginas.map((p, k) => {
        const primeira = k === 0
        const ultima = k === total - 1
        const colunasPagina = triptico ? 3 : d.colunas(k)
        return (
          <section key={k} className="tema-claro menu-visual folha-menu" data-modelo={menu.modelo} style={{
            width: `${l}mm`, height: `${a - 0.4}mm`, boxSizing: 'border-box', overflow: 'hidden', position: 'relative', margin: '0 auto',
            background: e.fundo, color: e.texto, fontFamily: e.letra, fontSize: L, lineHeight: 1.35,
            padding: `${PAD.v}em ${PAD.h}em ${PAD.v}em ${lateral ? PAD.h + LATERAL : PAD.h}em`,
            display: 'flex', flexDirection: 'column', printColorAdjust: 'exact', WebkitPrintColorAdjust: 'exact',
          }}>
            {lateral && <BarraLateral c={c} />}
            {capulana && <FaixaCapulana posicao="topo" />}
            {capulana && <FaixaCapulana posicao="fim" />}
            {capulana && <div style={{ height: `${FAIXA_CAPULANA}em`, flexShrink: 0 }} />}
            {!(triptico && primeira) && (primeira ? <div style={{ marginBottom: '1.2em' }}><Cabecalho c={c} /></div> : <div style={{ marginBottom: '1em' }}><CabecalhoCompacto c={c} /></div>)}
            {primeira && !triptico && pratos.length > 0 && <div style={{ marginBottom: '1.1em' }}><PratosDoDia itens={pratos} c={c} /></div>}
            <div style={{
              flex: 1, minHeight: 0, display: 'grid', gridTemplateColumns: `repeat(${colunasPagina}, ${d.larguraColuna}px)`, columnGap: d.intervalo,
              alignContent: 'start', ...(e.painel ? { background: e.painel, borderRadius: '14px', padding: '1.4em 1.6em' } : {}),
            }}>
              {p.colunas.map((col, j) => (
                <div key={j} style={{ borderLeft: j > 0 && e.regua ? `1px solid ${e.linha}` : triptico && j > 0 ? `1px dashed ${e.linha}` : undefined, marginLeft: j > 0 && (e.regua || triptico) ? -d.intervalo / 2 : undefined, paddingLeft: j > 0 && (e.regua || triptico) ? d.intervalo / 2 - 1 : undefined }}>
                  <ColunaMenu col={col} c={c} cartoes={d.cartoes} />
                </div>
              ))}
              {triptico && primeira && <div style={{ gridColumn: 3, gridRow: 1 }}><Capa c={c} pratos={pratos} /></div>}
              {menu.seccoes.length === 0 && <p style={{ gridColumn: '1 / -1', color: e.suave, textAlign: 'center', marginTop: '3em' }}>Este menu ainda não tem produtos.</p>}
            </div>
            {ultima && !triptico && (menu.rodape || c.qr) && <div style={{ marginTop: '1.4em' }}><Rodape c={c} /></div>}
            <div style={{ marginTop: '0.4em' }}><NumeroPagina c={c} texto={total > 1 ? `Página ${k + 1} de ${total}` : ''} /></div>
            {capulana && <div style={{ height: `${FAIXA_CAPULANA}em`, flexShrink: 0 }} />}
            {e.faixaFim && <div aria-hidden style={{ position: 'absolute', left: 0, right: 0, bottom: 0, height: '0.9em', background: e.faixaFim }} />}
          </section>
        )
      })}
    </div>
  )
}

function ColunaMenu({ col, c, cartoes }: { col: Coluna; c: Contexto; cartoes: number }) {
  const m = { espacoGrupo: 1.3, espacoSub: 0.6 }
  return (
    <>
      {col.blocos.map((b, i) => {
        const proximo = col.blocos[i + 1]
        const fecha = c.e.produto === 'caixa' && b.tipo !== 'titulo' && (!proximo || proximo.tipo === 'titulo')
        const antes = espacoAntes(b, col.blocos[i - 1], m)
        // Dentro da caixa da categoria o espaço é por dentro (as laterais da caixa não se interrompem).
        const dentro = c.e.produto === 'caixa' && b.tipo !== 'titulo'
        return (
          <div key={i} style={{ marginTop: dentro ? undefined : `${antes}em` }}>
            <BlocoMenu b={b} c={c} cartoes={cartoes} fecha={fecha} antes={dentro ? antes : 0} />
          </div>
        )
      })}
    </>
  )
}

// ---------------------------------------------------------------- Menu contínuo (telemóvel e televisor)

function MenuContinuo({ menu, ecraCheio, telemovel }: { menu: MenuGerado; ecraCheio: boolean; telemovel: boolean }) {
  const ecra = !telemovel && (menu.modelo === 'Ecra' || menu.papel === 'Ecra')
  const grande = ecra && ecraCheio
  const c = contextoDe(menu, telemovel, grande)
  const { e } = c
  const pad = telemovel ? { v: 1.4, h: 1.1 } : ecra ? { v: 2.2, h: 2.6 } : PAD
  const fotografias = menu.modelo === 'Fotografias'
  const n = telemovel ? 1 : fotografias ? 1 : menu.modelo === 'Triptico' ? 2 : colunas(menu.modelo, menu.papel)
  const cartoes = fotografias ? (telemovel ? 2 : colunas(menu.modelo, menu.papel)) : 0
  const blocos = blocosDoMenu(menu, cartoes)
  const pratos = pratosDoDia(menu)
  const lateral = e.cabecalho === 'lateral'
  const capulana = e.cabecalho === 'capulana'

  // Título e subtítulo vão juntos com os 2 primeiros produtos (nunca ficam sozinhos no fim de uma coluna).
  const pedacos: Bloco[][] = []
  for (let i = 0; i < blocos.length; i++) {
    const b = blocos[i]
    const ultimo = pedacos[pedacos.length - 1]
    const juntar = ultimo && ultimo.length > 0 && ultimo[0].tipo !== 'item' && ultimo[0].tipo !== 'cartoes' && ultimo.filter((x) => x.tipo === 'item' || x.tipo === 'cartoes').length < 2
      && b.tipo !== 'titulo' && !(b.tipo === 'subtitulo' && ultimo.some((x) => x.tipo === 'item' || x.tipo === 'cartoes'))
    if (juntar) ultimo.push(b)
    else pedacos.push([b])
  }
  const m = { espacoGrupo: 1.3, espacoSub: 0.6 }

  return (
    <div className="tema-claro menu-visual" data-modelo={menu.modelo} style={{
      background: e.fundo, color: e.texto, fontFamily: e.letra, position: 'relative',
      fontSize: grande ? `${1.35 * (menu.letraGrande ? 1.2 : 1)}rem` : `${letraBase(menu, ecra)}px`, lineHeight: 1.35,
      padding: `${pad.v}em ${pad.h}em ${pad.v}em ${lateral && !telemovel ? pad.h + LATERAL : pad.h}em`,
      minHeight: ecraCheio ? '100vh' : undefined, printColorAdjust: 'exact', WebkitPrintColorAdjust: 'exact', boxSizing: 'border-box',
    }}>
      {lateral && !telemovel && <BarraLateral c={c} />}
      {capulana && <FaixaCapulana posicao="topo" />}
      {capulana && <div style={{ height: `${FAIXA_CAPULANA}em` }} />}
      {(!lateral || telemovel) && <Cabecalho c={c} pad={pad} telemovel={telemovel} />}
      {pratos.length > 0 && <div style={{ marginTop: '1.2em' }}><PratosDoDia itens={pratos} c={c} /></div>}
      {blocos.length === 0
        ? <p style={{ color: e.suave, textAlign: 'center', marginTop: '3em' }}>Este menu ainda não tem produtos.</p>
        : (
          <div style={{ columnCount: n, columnGap: '2.4em', marginTop: '1.4em', columnRule: e.regua ? `1px solid ${e.linha}` : undefined, ...(e.painel ? { background: e.painel, borderRadius: '14px', padding: '1.4em 1.6em' } : {}) }}>
            {pedacos.map((p, k) => {
              const anterior = pedacos[k - 1]?.[pedacos[k - 1].length - 1]
              const ultimoDoGrupo = c.e.produto === 'caixa' && (!pedacos[k + 1] || pedacos[k + 1][0].tipo === 'titulo')
              return (
                <div key={k} style={{ breakInside: 'avoid', marginTop: `${espacoAntes(p[0], anterior, m)}em` }}>
                  {p.map((b, j) => (
                    <div key={j} style={{ marginTop: j > 0 && !(c.e.produto === 'caixa' && b.tipo !== 'titulo') ? `${espacoAntes(b, p[j - 1], m)}em` : undefined }}>
                      <BlocoMenu b={b} c={c} cartoes={cartoes} fecha={ultimoDoGrupo && j === p.length - 1}
                        antes={j > 0 && c.e.produto === 'caixa' && b.tipo !== 'titulo' ? espacoAntes(b, p[j - 1], m) : 0} />
                    </div>
                  ))}
                </div>
              )
            })}
          </div>
        )}
      {(menu.rodape || c.qr) && <div style={{ marginTop: '2em' }}><Rodape c={c} /></div>}
      {capulana && <><div style={{ height: `${FAIXA_CAPULANA}em` }} /><FaixaCapulana posicao="fim" /></>}
      {e.faixaFim && <div aria-hidden style={{ height: '0.9em', background: e.faixaFim, margin: `2em -${pad.h}em -${pad.v}em` }} />}
    </div>
  )
}

// ---------------------------------------------------------------- Peças

function pratosDoDia(menu: MenuGerado): ItemMenu[] {
  return menu.pratosDoDia ?? (menu.pratoDoDia ? [menu.pratoDoDia] : [])
}

function Logotipo({ c, tamanho }: { c: Contexto; tamanho: number }) {
  const { menu, e } = c
  const classico = menu.modelo === 'Classico'
  const faixa = e.cabecalho === 'faixa' || e.cabecalho === 'lateral'
  if (menu.logotipo) return <img src={menu.logotipo} alt="" style={{ height: `${tamanho * 1.25}em`, maxWidth: `${tamanho * 2.6}em`, objectFit: 'contain', flexShrink: 0 }} />
  return (
    <div aria-hidden style={{
      width: `${tamanho}em`, height: `${tamanho}em`, borderRadius: menu.modelo === 'Escuro' ? '0.5em' : '50%', display: 'flex', alignItems: 'center', justifyContent: 'center', flexShrink: 0,
      boxSizing: 'border-box', border: classico ? `1.5px solid ${e.destaque}` : undefined, background: classico ? undefined : faixa ? '#FFFFFF' : e.destaque,
      color: classico || faixa ? e.destaque : e.fundo === '#FFFFFF' || e.fundo === '#FFFDF8' || e.painel ? '#FFFFFF' : e.fundo, fontWeight: 600,
    }}><span style={{ fontSize: `${Math.max(0.75, tamanho * 0.31)}em` }}>{iniciais(menu.estabelecimento || menu.nome)}</span></div>
  )
}

type Lado = 'centro' | 'esquerda' | 'faixa' | 'jornal'

function ladoDo(c: Contexto, telemovel = false): Lado {
  const { e, menu } = c
  if (e.cabecalho === 'faixa' || e.cabecalho === 'jornal') return e.cabecalho
  if (e.cabecalho === 'capulana' || (e.cabecalho === 'lateral' && telemovel)) return 'centro'
  const ecra = menu.modelo === 'Ecra' || menu.papel === 'Ecra'
  if (ecra && !c.grande) return 'esquerda'
  if (e.cabecalho === 'centro' || e.cabecalho === 'esquerda') return e.cabecalho
  return menu.modelo === 'Escuro' || menu.modelo === 'Fotografias' ? 'esquerda' : 'centro'
}

function Cabecalho({ c, pad = PAD, telemovel = false }: { c: Contexto; pad?: { v: number; h: number }; telemovel?: boolean }) {
  const { menu, e } = c
  const classico = menu.modelo === 'Classico'
  const lado = ladoDo(c, telemovel)
  const faixa = lado === 'faixa'
  const gourmet = e.seccao === 'ornamento'
  const nome = (
    <div>
      <div style={{ fontSize: '1.7em', fontWeight: classico || gourmet ? 400 : 600, letterSpacing: classico || gourmet ? '0.12em' : undefined, textTransform: classico || gourmet ? 'uppercase' : undefined, lineHeight: 1.15 }}>
        {menu.estabelecimento || menu.nome}
      </div>
      {menu.titulo && <div style={{ color: faixa ? '#FFFFFF' : e.destaque, opacity: faixa ? 0.85 : undefined, fontStyle: classico || gourmet ? 'italic' : undefined, fontSize: '0.95em', marginTop: '0.15em' }}>{menu.titulo}</div>}
    </div>
  )
  if (faixa)
    return (
      <header style={{ background: e.destaque, color: '#FFFFFF', margin: `-${pad.v}em -${pad.h}em 0`, padding: `1.4em ${pad.h}em 1.2em`, textAlign: 'center', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: '0.5em' }}>
        <Logotipo c={c} tamanho={3.4} />
        {nome}
      </header>
    )
  if (lado === 'jornal')
    return (
      <header>
        <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: '0.8em', borderBottom: `3px double ${e.texto}`, paddingBottom: '0.3em' }}>
          {menu.logotipo && <img src={menu.logotipo} alt="" style={{ height: '2.8em', maxWidth: '6em', objectFit: 'contain' }} />}
          <div style={{ fontSize: '2.3em', fontWeight: 700, letterSpacing: '0.04em', textTransform: 'uppercase', lineHeight: 1.1 }}>{menu.estabelecimento || menu.nome}</div>
        </div>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: '1em', fontSize: '0.8em', borderBottom: `1px solid ${e.texto}`, padding: '0.2em 0', fontStyle: 'italic' }}>
          <span>{menu.titulo ?? ''}</span>
          <span>{new Date().toLocaleDateString('pt-MZ', { day: 'numeric', month: 'long', year: 'numeric' })}</span>
        </div>
      </header>
    )
  if (lado === 'centro')
    return (
      <header style={{ textAlign: 'center', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: '0.5em' }}>
        <Logotipo c={c} tamanho={3.4} />
        {nome}
        {gourmet
          ? <Filete e={e} largura="9em" />
          : <div style={{ width: e.seccao === 'espacado' ? '100%' : '4em', borderTop: `1px solid ${e.destaque}`, marginTop: '0.4em' }} />}
      </header>
    )
  return (
    <header style={{ display: 'flex', alignItems: 'center', gap: '0.9em', paddingBottom: '0.9em', borderBottom: `1px solid ${e.destaque}` }}>
      <Logotipo c={c} tamanho={3.4} />
      {nome}
    </header>
  )
}

/** Cabeçalho das páginas a seguir à primeira: logotipo pequeno, nome e título numa linha. */
function CabecalhoCompacto({ c }: { c: Contexto }) {
  const { menu, e } = c
  if (e.cabecalho === 'lateral') return null
  const lado = ladoDo(c)
  const nome = menu.estabelecimento || menu.nome
  const maiusculas = menu.modelo === 'Classico' || e.seccao === 'ornamento' || lado === 'jornal'
  if (lado === 'faixa')
    return (
      <header style={{ background: e.destaque, color: '#FFFFFF', margin: `-${PAD.v}em -${PAD.h}em 0`, padding: `0.7em ${PAD.h}em`, display: 'flex', alignItems: 'center', gap: '0.7em' }}>
        <Logotipo c={c} tamanho={1.9} />
        <span style={{ fontWeight: 600, fontSize: '1.1em', flex: 1 }}>{nome}</span>
        {menu.titulo && <span style={{ opacity: 0.85, fontSize: '0.9em' }}>{menu.titulo}</span>}
      </header>
    )
  return (
    <header style={{ display: 'flex', alignItems: 'center', gap: '0.7em', paddingBottom: '0.45em', borderBottom: lado === 'jornal' ? `3px double ${e.texto}` : `1px solid ${e.destaque}` }}>
      {(lado !== 'jornal' || menu.logotipo) && <Logotipo c={c} tamanho={1.9} />}
      <span style={{ flex: 1, fontSize: '1.1em', fontWeight: maiusculas ? 400 : 600, letterSpacing: maiusculas ? '0.1em' : undefined, textTransform: maiusculas ? 'uppercase' : undefined }}>{nome}</span>
      {menu.titulo && <span style={{ color: e.suave, fontStyle: 'italic', fontSize: '0.9em' }}>{menu.titulo}</span>}
    </header>
  )
}

/** Barra de cor à esquerda de cada página, com o logotipo e o nome ao alto. */
function BarraLateral({ c }: { c: Contexto }) {
  const { menu, e } = c
  return (
    <div aria-hidden={false} style={{ position: 'absolute', left: 0, top: 0, bottom: 0, width: `${LATERAL}em`, background: e.destaque, color: '#FFFFFF', display: 'flex', flexDirection: 'column', alignItems: 'center', padding: '1.6em 0', gap: '1em', boxSizing: 'border-box' }}>
      <Logotipo c={c} tamanho={2.8} />
      <div style={{ writingMode: 'vertical-rl', transform: 'rotate(180deg)', fontSize: '1.45em', fontWeight: 600, letterSpacing: '0.06em', whiteSpace: 'nowrap', overflow: 'hidden', flex: 1, textAlign: 'right' }}>
        {menu.estabelecimento || menu.nome}
        {menu.titulo && <span style={{ fontWeight: 400, opacity: 0.85, fontSize: '0.7em', marginTop: '0.8em', display: 'inline-block' }}>{`  ·  ${menu.titulo}`}</span>}
      </div>
    </div>
  )
}

/** Faixa com padrão geométrico de capulana, no topo ou no fim da página. */
function FaixaCapulana({ posicao }: { posicao: 'topo' | 'fim' }) {
  const [a, b, c, d] = CORES_CAPULANA
  const svg = `<svg xmlns='http://www.w3.org/2000/svg' width='48' height='16'><rect width='48' height='16' fill='${d}'/><path d='M0 16 L8 0 L16 16 Z' fill='${a}'/><path d='M16 16 L24 0 L32 16 Z' fill='${b}'/><path d='M32 16 L40 0 L48 16 Z' fill='${c}'/><circle cx='16' cy='5' r='2' fill='${c}'/><circle cx='32' cy='5' r='2' fill='${a}'/></svg>`
  return (
    <div aria-hidden style={{
      position: 'absolute', left: 0, right: 0, [posicao === 'topo' ? 'top' : 'bottom']: 0, height: `${FAIXA_CAPULANA}em`,
      backgroundImage: `url("data:image/svg+xml,${encodeURIComponent(svg)}")`, backgroundSize: 'auto 100%', backgroundRepeat: 'repeat-x',
      transform: posicao === 'fim' ? 'scaleY(-1)' : undefined,
    }} />
  )
}

function Filete({ e, largura }: { e: Estilo; largura: string }) {
  return (
    <div aria-hidden style={{ display: 'flex', alignItems: 'center', gap: '0.5em', width: largura, margin: '0.3em auto 0', color: e.destaque }}>
      <span style={{ flex: 1, borderTop: `1px solid ${e.destaque}` }} />
      <span style={{ fontSize: '0.7em' }}>◆</span>
      <span style={{ flex: 1, borderTop: `1px solid ${e.destaque}` }} />
    </div>
  )
}

function Rodape({ c }: { c: Contexto }) {
  const { menu, e, qr, grande } = c
  if (!menu.rodape && !qr) return null
  return (
    <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: '1.2em', breakInside: 'avoid' }}>
      {qr && (
        <div style={{ width: grande ? '7em' : '6em', flexShrink: 0, background: '#fff', padding: '0.25em', borderRadius: '4px' }}
          dangerouslySetInnerHTML={{ __html: qr }} aria-label="QR do menu" role="img" />
      )}
      <div style={{ color: e.suave, fontSize: '0.85em', textAlign: qr ? 'left' : 'center', fontStyle: menu.modelo === 'Classico' || e.seccao === 'ornamento' ? 'italic' : undefined }}>
        {menu.rodape && <p style={{ margin: 0 }}>{menu.rodape}</p>}
        {qr && <p style={{ margin: menu.rodape ? '0.3em 0 0' : 0 }}>Leia o QR para ver o menu no telemóvel.</p>}
      </div>
    </div>
  )
}

function NumeroPagina({ c, texto }: { c: Contexto; texto: string }) {
  return <div style={{ color: c.e.suave, fontSize: '0.72em', textAlign: 'right', minHeight: '1.35em' }}>{texto}</div>
}

/** Capa do tríptico (a parte da direita, que fica à frente depois de dobrado). */
function Capa({ c, pratos }: { c: Contexto; pratos: ItemMenu[] }) {
  const { menu, e, qr } = c
  return (
    <div style={{ background: e.destaque, color: '#FFFFFF', borderRadius: '0.8em', padding: '2em 1.4em', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: '1em', textAlign: 'center', height: '100%', boxSizing: 'border-box' }}>
      {menu.logotipo
        ? <img src={menu.logotipo} alt="" style={{ height: '5em', maxWidth: '10em', objectFit: 'contain', background: '#FFFFFF', borderRadius: '0.5em', padding: '0.3em' }} />
        : <div aria-hidden style={{ width: '4em', height: '4em', borderRadius: '50%', background: '#FFFFFF', color: e.destaque, display: 'flex', alignItems: 'center', justifyContent: 'center', fontWeight: 600, fontSize: '1.2em' }}>{iniciais(menu.estabelecimento || menu.nome)}</div>}
      <div>
        <div style={{ fontSize: '1.8em', fontWeight: 600 }}>{menu.estabelecimento || menu.nome}</div>
        {menu.titulo && <div style={{ opacity: 0.9 }}>{menu.titulo}</div>}
      </div>
      {pratos.length > 0 && <div style={{ width: '100%', textAlign: 'left', color: e.texto }}><PratosDoDia itens={pratos} c={c} /></div>}
      {qr && <div style={{ width: '6em', background: '#fff', padding: '0.25em', borderRadius: '4px' }} dangerouslySetInnerHTML={{ __html: qr }} aria-label="QR do menu" role="img" />}
      {qr && <p style={{ margin: 0, fontSize: '0.85em' }}>Leia o QR para ver o menu no telemóvel.</p>}
      {menu.rodape && <p style={{ margin: 0, fontSize: '0.85em' }}>{menu.rodape}</p>}
    </div>
  )
}

/**
 * Caixa «Prato do dia» no topo do menu (ou na capa do tríptico). Com um prato fica como sempre foi; com vários, o título passa a
 * «Pratos do dia» e cada prato tem a sua linha.
 */
function PratosDoDia({ itens, c }: { itens: ItemMenu[]; c: Contexto }) {
  const { menu, e, preco } = c
  const giz = e.seccao === 'giz'
  const titulo = <div style={{ color: e.destaque, fontSize: '0.75em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600 }}>{itens.length > 1 ? 'Pratos do dia' : 'Prato do dia'}</div>
  const foto = (i: ItemMenu) => menu.mostrarFotografias && i.imagem && <img src={i.imagem} alt="" style={{ width: '3.6em', height: '3.6em', objectFit: 'cover', borderRadius: '0.4em', flexShrink: 0 }} />
  const linha = (i: ItemMenu) => (
    <>
      <div style={{ display: 'flex', alignItems: 'baseline', gap: '0.6em' }}>
        <span style={{ flex: 1, fontSize: '1.1em', fontWeight: 600 }}>{i.nome}</span>
        <span style={{ color: e.destaque, fontWeight: 600, whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>{preco(i.preco)}</span>
      </div>
      {menu.mostrarDescricoes && i.descricao && <div style={{ color: e.suave, fontSize: '0.85em' }}>{i.descricao}</div>}
    </>
  )
  const caixa: CSSProperties = { border: `1.5px ${giz ? 'dashed' : 'solid'} ${e.destaque}`, borderRadius: '0.6em', padding: '0.7em 0.9em', background: menu.modelo === 'Triptico' ? '#FFFFFF' : undefined, breakInside: 'avoid' }
  if (itens.length === 1) {
    const i = itens[0]
    return (
      <div style={{ ...caixa, display: 'flex', gap: '0.8em', alignItems: 'center' }}>
        {foto(i)}
        <div style={{ flex: 1, minWidth: 0 }}>{titulo}{linha(i)}</div>
      </div>
    )
  }
  return (
    <div style={caixa}>
      {titulo}
      <div style={{ display: 'grid', gridTemplateColumns: itens.length > 3 ? '1fr 1fr' : '1fr', columnGap: '1.6em', rowGap: '0.5em', marginTop: '0.3em' }}>
        {itens.map((i) => (
          <div key={i.id} style={{ display: 'flex', gap: '0.8em', alignItems: 'center' }}>
            {foto(i)}
            <div style={{ flex: 1, minWidth: 0 }}>{linha(i)}</div>
          </div>
        ))}
      </div>
    </div>
  )
}

/** Aspecto do título de cada categoria principal, conforme o modelo. */
function estiloTitulo(e: Estilo, fotografias: boolean): CSSProperties {
  const base: CSSProperties = { color: e.destaque, margin: '0 0 0.45em' }
  if (fotografias) return { display: 'inline-block', background: e.destaque, color: '#FFFFFF', borderRadius: '999px', padding: '0.2em 0.9em', fontSize: '0.85em', fontWeight: 600, margin: '0 0 0.6em' }
  switch (e.seccao) {
    case 'espacado': return { ...base, color: e.texto, fontSize: '0.8em', letterSpacing: '0.3em', textTransform: 'uppercase', fontWeight: 400 }
    case 'giz': return { ...base, fontSize: '1.2em', fontWeight: 400 }
    case 'sublinhado': return { ...base, fontSize: '0.95em', fontWeight: 700, borderBottom: `1px solid ${e.linha}`, paddingBottom: '0.15em' }
    case 'italico': return { ...base, fontSize: '1.1em', fontWeight: 400, fontStyle: 'italic' }
    case 'barra': return { ...base, background: e.texto, color: e.fundo, fontSize: '0.8em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600, padding: '0.3em 0.6em' }
    case 'ornamento': return { ...base, fontSize: '0.85em', letterSpacing: '0.25em', textTransform: 'uppercase', fontWeight: 400, textAlign: 'center', display: 'flex', alignItems: 'center', gap: '0.7em' }
    case 'caixa': return { ...base, background: e.destaque, color: '#FFFFFF', fontSize: '0.85em', letterSpacing: '0.1em', textTransform: 'uppercase', fontWeight: 600, padding: '0.4em 0.9em', margin: 0, borderRadius: '0.5em 0.5em 0 0' }
    default: return { ...base, fontSize: '0.85em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600 }
  }
}

/** Laterais da caixa da categoria (modelo em caixas); `fecha`: último bloco da caixa nesta coluna. */
function caixa(c: Contexto, fecha?: boolean): CSSProperties {
  if (c.e.produto !== 'caixa') return {}
  const linha = `1.5px solid ${c.e.destaque}`
  // flow-root: as margens do título e da descrição ficam dentro da caixa (as laterais não se interrompem).
  return { display: 'flow-root', borderLeft: linha, borderRight: linha, padding: '0 0.9em', ...(fecha ? { borderBottom: linha, borderRadius: '0 0 0.5em 0.5em', paddingBottom: '0.7em' } : {}) }
}

function BlocoMenu({ b, c, cartoes, fecha, antes = 0 }: { b: Bloco; c: Contexto; cartoes: number; fecha?: boolean; antes?: number }) {
  const { e, menu } = c
  const cont = 'cont' in b && b.cont ? <span style={{ fontStyle: 'italic', fontWeight: 400, letterSpacing: 0, textTransform: 'none', opacity: 0.8 }}> (cont.)</span> : null
  switch (b.tipo) {
    case 'titulo': {
      const ornamento = e.seccao === 'ornamento' && menu.modelo !== 'Fotografias'
      return (
        <h2 style={estiloTitulo(e, menu.modelo === 'Fotografias')}>
          {ornamento && <span aria-hidden style={{ flex: 1, borderTop: `1px solid ${e.destaque}` }} />}
          <span>{b.texto}{cont}</span>
          {ornamento && <span aria-hidden style={{ flex: 1, borderTop: `1px solid ${e.destaque}` }} />}
        </h2>
      )
    }
    case 'subtitulo':
      return (
        <div style={{ ...caixa(c, fecha), paddingTop: e.produto === 'caixa' ? `${0.5 + antes}em` : undefined }}>
          <h3 style={{ margin: '0 0 0.3em', fontSize: '0.92em', fontWeight: 600, color: e.seccao === 'barra' ? e.texto : e.suave, fontStyle: e.seccao === 'ornamento' || e.seccao === 'italico' ? 'italic' : undefined, textAlign: e.produto === 'centro' ? 'center' : undefined }}>
            {b.texto}{cont}
          </h3>
        </div>
      )
    case 'descricao':
      return <div style={caixa(c, fecha)}><p style={{ color: e.suave, fontSize: '0.85em', margin: '0 0 0.45em', textAlign: e.produto === 'centro' ? 'center' : undefined, fontStyle: 'italic' }}>{b.texto}</p></div>
    case 'cartoes':
      return (
        <div style={{ display: 'grid', gridTemplateColumns: `repeat(${cartoes}, minmax(0, 1fr))`, gap: '0.8em', paddingBottom: '0.8em' }}>
          {b.itens.map((i, k) => <Cartao key={i.id} i={i} c={c} cor={CORES_SEM_FOTO[(b.inicio + k) % CORES_SEM_FOTO.length]} />)}
        </div>
      )
    case 'item':
      return <div style={{ ...caixa(c, fecha), paddingTop: e.produto === 'caixa' ? `${0.45 + antes}em` : undefined }}><Produto i={b.item} c={c} par={b.par} /></div>
  }
}

function Produto({ i, c, par }: { i: ItemMenu; c: Contexto; par: boolean }) {
  const { e, menu, preco } = c
  const pontilhado = menu.modelo === 'Classico' || !!e.pontilhado
  const valor: CSSProperties = { color: pontilhado ? e.texto : e.destaque, fontWeight: 600, whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }
  const descricao = menu.mostrarDescricoes && i.descricao
    ? <div style={{ color: e.suave, fontSize: '0.85em', fontStyle: pontilhado || e.produto === 'centro' ? 'italic' : undefined, marginTop: '0.1em' }}>{i.descricao}</div>
    : null

  if (e.produto === 'centro')
    return (
      <div style={{ textAlign: 'center', padding: '0.15em 0 0.65em' }}>
        <div style={{ fontSize: '1.05em', letterSpacing: '0.03em' }}>{i.nome}</div>
        {descricao}
        <div style={{ ...valor, color: e.destaque, marginTop: '0.15em' }}>{preco(i.preco)}</div>
      </div>
    )

  if (e.produto === 'foto') {
    const indice = Math.abs(i.id) % CORES_SEM_FOTO.length
    return (
      <div style={{ display: 'flex', gap: '0.75em', alignItems: 'center', padding: '0.3em 0', borderBottom: `1px solid ${e.linha}` }}>
        {i.imagem
          ? <img src={i.imagem} alt="" style={{ width: '3.4em', height: '3.4em', objectFit: 'cover', borderRadius: '50%', flexShrink: 0 }} />
          : <div aria-hidden style={{ width: '3.4em', height: '3.4em', borderRadius: '50%', flexShrink: 0, background: CORES_SEM_FOTO[indice], color: '#FFFFFF', display: 'flex', alignItems: 'center', justifyContent: 'center', fontWeight: 600 }}>{iniciais(i.nome)}</div>}
        <div style={{ flex: 1, minWidth: 0 }}>
          <div style={{ fontWeight: 600 }}>{i.nome}</div>
          {descricao}
        </div>
        <div style={valor}>{preco(i.preco)}</div>
      </div>
    )
  }

  const riscas = e.produto === 'riscas'
  const foto = menu.mostrarFotografias && i.imagem && !riscas
  return (
    <div style={{ display: 'flex', gap: '0.7em', alignItems: 'flex-start', padding: riscas ? '0.22em 0.5em' : '0 0 0.5em', background: riscas && par ? e.risca : undefined }}>
      {foto && <img src={i.imagem!} alt="" style={{ width: '3.2em', height: '3.2em', objectFit: 'cover', borderRadius: '0.4em', flexShrink: 0 }} />}
      <div style={{ flex: 1, minWidth: 0 }}>
        {/* O nome pode quebrar a linha sem empurrar o preço; o preço alinha com a última linha do nome. */}
        <div style={{ display: 'flex', alignItems: 'flex-end', gap: '0.4em' }}>
          <span style={{ minWidth: 0, overflowWrap: 'anywhere' }}>{i.nome}</span>
          <span aria-hidden style={{ flex: 1, minWidth: '1em', borderBottom: pontilhado ? `1px dotted ${e.linha}` : undefined, marginBottom: '0.32em' }} />
          <span style={valor}>{preco(i.preco)}</span>
        </div>
        {descricao}
      </div>
    </div>
  )
}

const CORES_SEM_FOTO = ['#F0997B', '#FAC775', '#97C459', '#85B7EB', '#AFA9EC', '#ED93B1']

/** Cartão do modelo com fotografias: todos os cartões de uma linha com a mesma altura, o preço no fundo. */
function Cartao({ i, c, cor }: { i: ItemMenu; c: Contexto; cor: string }) {
  const { e, menu, preco } = c
  return (
    <div style={{ border: `1px solid ${e.linha}`, borderRadius: '0.6em', overflow: 'hidden', background: '#FFFFFF', display: 'flex', flexDirection: 'column' }}>
      {i.imagem
        ? <img src={i.imagem} alt="" style={{ width: '100%', aspectRatio: '4 / 3', objectFit: 'cover', display: 'block' }} />
        : <div aria-hidden style={{ aspectRatio: '16 / 7', background: cor, display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#FFFFFF', fontSize: '1.6em', fontWeight: 600 }}>{iniciais(i.nome)}</div>}
      <div style={{ padding: '0.5em 0.7em 0.6em', display: 'flex', flexDirection: 'column', flex: 1 }}>
        <div style={{ fontWeight: 600 }}>{i.nome}</div>
        {menu.mostrarDescricoes && i.descricao && <div style={{ color: e.suave, fontSize: '0.82em' }}>{i.descricao}</div>}
        <div style={{ color: e.destaque, fontWeight: 600, marginTop: 'auto', paddingTop: '0.2em', fontVariantNumeric: 'tabular-nums' }}>{preco(i.preco)}</div>
      </div>
    </div>
  )
}
