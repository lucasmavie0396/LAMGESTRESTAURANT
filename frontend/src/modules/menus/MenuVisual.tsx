import type { CSSProperties, ReactNode } from 'react'
import type { ItemMenu, MenuGerado, SeccaoMenu } from '../../types/api'
import { svgQr } from '../../utils/qrPagamento'
import { ESTILOS, colunas, enderecoPublico, iniciais, type Estilo } from './modelos'

/**
 * Desenho de um menu (todos os modelos). As cores são as do modelo e não mudam com o tema claro/escuro do sistema: o menu é
 * papel ou ecrã de cliente. O mesmo componente serve a pré-visualização, a impressão (PDF) e a página pública do QR.
 */

/** Altura da folha deitada (tríptico): a capa ocupa a folha toda. */
const ALTURA_DEITADA: Record<string, string> = { A4: '210mm', A5: '148mm', A3: '297mm', Ecra: '100vh' }

const formatador = new Intl.NumberFormat('pt-MZ', { minimumFractionDigits: 2, maximumFractionDigits: 2 })


/**
 * `ecraCheio`: ocupa a janela (televisor; letra maior no modelo ecrã). `telemovel`: uma coluna (duas nos cartões), para o
 * QR aberto num telemóvel.
 */
export function MenuVisual({ menu, ecraCheio = false, telemovel = false }: { menu: MenuGerado; ecraCheio?: boolean; telemovel?: boolean }) {
  // A cor de destaque do menu (se escolhida) substitui a do modelo.
  const e: Estilo = { ...ESTILOS[menu.modelo], ...(menu.corDestaque ? { destaque: menu.corDestaque } : {}) }
  const ecra = !telemovel && (menu.modelo === 'Ecra' || menu.papel === 'Ecra')
  // No telemóvel, o tríptico mostra-se como uma lista normal (com a capa no topo).
  const triptico = menu.modelo === 'Triptico' && !telemovel
  const escala = menu.letraGrande ? 1.2 : 1
  const pad = telemovel ? { v: 1.4, h: 1.1 } : ecra ? { v: 2.2, h: 2.6 } : { v: 2.4, h: 2.6 }
  const n = telemovel ? (menu.modelo === 'Fotografias' ? 2 : 1) : colunas(menu.modelo, menu.papel)
  const grande = ecra && ecraCheio
  const preco = (v: number) => `${formatador.format(v)}${menu.modelo === 'Ecra' ? '' : ` ${menu.simboloMoeda}`}`
  // No telemóvel o cliente já abriu o QR: não se mostra outra vez.
  const qr = menu.mostrarQr && menu.chavePublica && !telemovel ? svgQr(enderecoPublico(menu.chavePublica), '100%') : null

  const raiz: CSSProperties = {
    background: e.fundo,
    color: e.texto,
    fontFamily: e.letra,
    fontSize: grande ? `${1.35 * escala}rem` : `${(ecra ? 15 : menu.papel === 'A5' ? 13 : 14) * escala}px`,
    lineHeight: 1.35,
    padding: `${pad.v}em ${pad.h}em`,
    minHeight: ecraCheio ? '100vh' : undefined,
    printColorAdjust: 'exact',
    WebkitPrintColorAdjust: 'exact',
    boxSizing: 'border-box',
  }

  const lado = e.cabecalho === 'faixa' || e.cabecalho === 'jornal' ? e.cabecalho
    : ecra && !grande ? 'esquerda' : e.cabecalho ?? (menu.modelo === 'Escuro' || menu.modelo === 'Fotografias' ? 'esquerda' : 'centro')
  const cabecalho = <Cabecalho menu={menu} e={e} lado={lado} pad={pad} />
  const pratosDoDia = menu.pratosDoDia ?? (menu.pratoDoDia ? [menu.pratoDoDia] : [])
  const prato = pratosDoDia.length > 0 ? <PratosDoDia itens={pratosDoDia} menu={menu} e={e} preco={(v) => preco(v)} /> : null

  const corpo = menu.seccoes.length === 0
    ? <p style={{ color: e.suave, textAlign: 'center', marginTop: '3em' }}>Este menu ainda não tem produtos.</p>
    : menu.modelo === 'Fotografias'
      ? <Cartoes menu={menu} e={e} n={n} preco={preco} />
      : (
        <div style={{ columnCount: n, columnGap: '2.4em', marginTop: e.painel || triptico ? 0 : '1.6em', columnRule: e.regua ? `1px solid ${e.linha}` : triptico ? `1px dashed ${e.linha}` : undefined }}>
          {menu.seccoes.map((s) => <Seccao key={s.categoriaId} s={s} menu={menu} e={e} preco={preco} />)}
        </div>
      )

  if (triptico)
    return (
      <div className="tema-claro menu-visual" style={{ ...raiz, display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', columnGap: '2.4em', minHeight: ALTURA_DEITADA[menu.papel] }} data-modelo={menu.modelo}>
        <div style={{ gridColumn: 'span 2', borderRight: `1px dashed ${e.linha}`, paddingRight: '1.2em', marginRight: '-1.2em' }}>{corpo}</div>
        <Capa menu={menu} e={e} prato={prato} qr={qr} />
      </div>
    )

  return (
    <div className="tema-claro menu-visual" style={raiz} data-modelo={menu.modelo}>
      {cabecalho}
      {prato && <div style={{ marginTop: '1.2em' }}>{prato}</div>}
      {e.painel ? <div style={{ background: e.painel, borderRadius: '14px', padding: '1.4em 1.6em', marginTop: '1.2em' }}>{corpo}</div> : corpo}
      {(menu.rodape || qr) && (
        <div style={{ marginTop: '2em', display: 'flex', alignItems: 'center', justifyContent: 'center', gap: '1.2em', breakInside: 'avoid' }}>
          {qr && (
            <div style={{ width: grande ? '7em' : '6em', flexShrink: 0, background: '#fff', padding: '0.25em', borderRadius: '4px' }}
              dangerouslySetInnerHTML={{ __html: qr }} aria-label="QR do menu" role="img" />
          )}
          <div style={{ color: e.suave, fontSize: '0.85em', textAlign: qr ? 'left' : 'center', fontStyle: menu.modelo === 'Classico' ? 'italic' : undefined }}>
            {menu.rodape && <p style={{ margin: 0 }}>{menu.rodape}</p>}
            {qr && <p style={{ margin: menu.rodape ? '0.3em 0 0' : 0 }}>Leia o QR para ver o menu no telemóvel.</p>}
          </div>
        </div>
      )}
      {e.faixaFim && <div aria-hidden style={{ height: '0.9em', background: e.faixaFim, margin: `2em -${pad.h}em -${pad.v}em` }} />}
    </div>
  )
}

/** Capa do tríptico (a parte da direita, que fica à frente depois de dobrado). */
function Capa({ menu, e, prato, qr }: { menu: MenuGerado; e: Estilo; prato: ReactNode; qr: string | null }) {
  return (
    <div style={{ background: e.destaque, color: '#FFFFFF', borderRadius: '0.8em', padding: '2em 1.4em', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: '1em', textAlign: 'center', breakInside: 'avoid' }}>
      {menu.logotipo
        ? <img src={menu.logotipo} alt="" style={{ height: '5em', maxWidth: '10em', objectFit: 'contain', background: '#FFFFFF', borderRadius: '0.5em', padding: '0.3em' }} />
        : <div aria-hidden style={{ width: '4em', height: '4em', borderRadius: '50%', background: '#FFFFFF', color: e.destaque, display: 'flex', alignItems: 'center', justifyContent: 'center', fontWeight: 600, fontSize: '1.2em' }}>{iniciais(menu.estabelecimento || menu.nome)}</div>}
      <div>
        <div style={{ fontSize: '1.8em', fontWeight: 600 }}>{menu.estabelecimento || menu.nome}</div>
        {menu.titulo && <div style={{ opacity: 0.9 }}>{menu.titulo}</div>}
      </div>
      {prato && <div style={{ width: '100%', textAlign: 'left', color: e.texto }}>{prato}</div>}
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
function PratosDoDia({ itens, menu, e, preco }: { itens: ItemMenu[]; menu: MenuGerado; e: Estilo; preco: (v: number) => string }) {
  const giz = e.seccao === 'giz'
  const titulo = <div style={{ color: e.destaque, fontSize: '0.75em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600 }}>{itens.length > 1 ? 'Pratos do dia' : 'Prato do dia'}</div>
  const foto = (i: ItemMenu) => menu.mostrarFotografias && i.imagem && <img src={i.imagem} alt="" style={{ width: '3.6em', height: '3.6em', objectFit: 'cover', borderRadius: '0.4em' }} />
  const linha = (i: ItemMenu) => (
    <>
      <div style={{ display: 'flex', alignItems: 'baseline', gap: '0.6em' }}>
        <span style={{ flex: 1, fontSize: '1.1em', fontWeight: 600 }}>{i.nome}</span>
        <span style={{ color: e.destaque, fontWeight: 600, whiteSpace: 'nowrap' }}>{preco(i.preco)}</span>
      </div>
      {menu.mostrarDescricoes && i.descricao && <div style={{ color: e.suave, fontSize: '0.85em' }}>{i.descricao}</div>}
    </>
  )
  const caixa = { border: `1.5px ${giz ? 'dashed' : 'solid'} ${e.destaque}`, borderRadius: '0.6em', padding: '0.7em 0.9em', background: menu.modelo === 'Triptico' ? '#FFFFFF' : undefined, breakInside: 'avoid' as const }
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
      <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5em', marginTop: '0.3em' }}>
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

type LadoCabecalho = 'centro' | 'esquerda' | 'faixa' | 'jornal'

function Cabecalho({ menu, e, lado, pad }: { menu: MenuGerado; e: Estilo; lado: LadoCabecalho; pad: { v: number; h: number } }) {
  const classico = menu.modelo === 'Classico'
  const faixa = lado === 'faixa'
  const logotipo = menu.logotipo
    ? <img src={menu.logotipo} alt="" style={{ height: '4.2em', maxWidth: '9em', objectFit: 'contain' }} />
    : (
      <div aria-hidden style={{
        width: '3.4em', height: '3.4em', borderRadius: menu.modelo === 'Escuro' ? '0.5em' : '50%', display: 'flex', alignItems: 'center', justifyContent: 'center',
        border: classico ? `1.5px solid ${e.destaque}` : undefined, background: classico ? undefined : faixa ? '#FFFFFF' : e.destaque,
        color: classico || faixa ? e.destaque : e.fundo === '#FFFFFF' || e.painel ? '#FFFFFF' : e.fundo, fontWeight: 600, fontSize: '1.05em',
      }}>{iniciais(menu.estabelecimento || menu.nome)}</div>
    )
  const nome = (
    <div>
      <div style={{ fontSize: '1.7em', fontWeight: classico ? 400 : 600, letterSpacing: classico ? '0.12em' : undefined, textTransform: classico ? 'uppercase' : undefined }}>
        {menu.estabelecimento || menu.nome}
      </div>
      {menu.titulo && <div style={{ color: faixa ? '#FFFFFF' : e.destaque, opacity: faixa ? 0.85 : undefined, fontStyle: classico ? 'italic' : undefined, fontSize: '0.95em' }}>{menu.titulo}</div>}
    </div>
  )
  if (faixa)
    return (
      <header style={{ background: e.destaque, color: '#FFFFFF', margin: `-${pad.v}em -${pad.h}em 0`, padding: `1.4em ${pad.h}em 1.2em`, textAlign: 'center', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: '0.5em' }}>
        {logotipo}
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
        {logotipo}
        {nome}
        <div style={{ width: e.seccao === 'espacado' ? '100%' : '4em', borderTop: `1px solid ${e.destaque}`, marginTop: '0.4em' }} />
      </header>
    )
  return (
    <header style={{ display: 'flex', alignItems: 'center', gap: '0.9em', paddingBottom: '0.9em', borderBottom: `1px solid ${e.destaque}` }}>
      {logotipo}
      {nome}
    </header>
  )
}

function tituloSeccao(s: SeccaoMenu) {
  return [...s.caminho, s.nome].join(' · ')
}

/** Aspecto do título de cada categoria, conforme o modelo. */
function estiloTitulo(e: Estilo): CSSProperties {
  const base: CSSProperties = { color: e.destaque, margin: '0 0 0.5em', breakAfter: 'avoid' }
  switch (e.seccao) {
    case 'espacado': return { ...base, color: e.texto, fontSize: '0.8em', letterSpacing: '0.3em', textTransform: 'uppercase', fontWeight: 400 }
    case 'giz': return { ...base, fontSize: '1.2em', fontWeight: 400 }
    case 'sublinhado': return { ...base, fontSize: '0.95em', fontWeight: 700, borderBottom: `1px solid ${e.linha}`, paddingBottom: '0.15em' }
    case 'italico': return { ...base, fontSize: '1.1em', fontWeight: 400, fontStyle: 'italic' }
    default: return { ...base, fontSize: '0.85em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600 }
  }
}

function Seccao({ s, menu, e, preco }: { s: SeccaoMenu; menu: MenuGerado; e: Estilo; preco: (v: number) => string }) {
  const classico = menu.modelo === 'Classico' || !!e.pontilhado
  return (
    <section style={{ breakInside: 'avoid-column', marginBottom: '1.4em' }}>
      <h2 style={estiloTitulo(e)}>
        {tituloSeccao(s)}
      </h2>
      {menu.mostrarDescricoes && s.descricao && <p style={{ color: e.suave, fontSize: '0.85em', margin: '-0.3em 0 0.5em' }}>{s.descricao}</p>}
      {s.itens.map((i) => <Linha key={i.id} i={i} menu={menu} e={e} preco={preco} pontilhado={classico} />)}
    </section>
  )
}

function Linha({ i, menu, e, preco, pontilhado }: { i: ItemMenu; menu: MenuGerado; e: Estilo; preco: (v: number) => string; pontilhado: boolean }) {
  const foto = menu.mostrarFotografias && i.imagem
  return (
    <div style={{ display: 'flex', gap: '0.7em', alignItems: 'flex-start', marginBottom: '0.55em', breakInside: 'avoid' }}>
      {foto && <img src={i.imagem!} alt="" style={{ width: '3.2em', height: '3.2em', objectFit: 'cover', borderRadius: '0.4em', flexShrink: 0 }} />}
      <div style={{ flex: 1, minWidth: 0 }}>
        <div style={{ display: 'flex', alignItems: 'baseline', gap: '0.4em' }}>
          <span>{i.nome}</span>
          <span style={{ flex: 1, borderBottom: pontilhado ? `1px dotted ${e.linha}` : undefined, minWidth: '1em', transform: 'translateY(-0.25em)' }} />
          <span style={{ color: pontilhado ? e.texto : e.destaque, fontWeight: 600, whiteSpace: 'nowrap' }}>{preco(i.preco)}</span>
        </div>
        {menu.mostrarDescricoes && i.descricao && (
          <div style={{ color: e.suave, fontSize: '0.85em', fontStyle: pontilhado ? 'italic' : undefined }}>{i.descricao}</div>
        )}
      </div>
    </div>
  )
}

const CORES_SEM_FOTO = ['#F0997B', '#FAC775', '#97C459', '#85B7EB', '#AFA9EC', '#ED93B1']

function Cartoes({ menu, e, n, preco }: { menu: MenuGerado; e: Estilo; n: number; preco: (v: number) => string }) {
  return (
    <div style={{ marginTop: '1.2em' }}>
      {menu.seccoes.map((s) => (
        <section key={s.categoriaId} style={{ marginBottom: '1.4em' }}>
          <h2 style={{ display: 'inline-block', background: e.destaque, color: '#FFFFFF', borderRadius: '999px', padding: '0.2em 0.9em', fontSize: '0.85em', fontWeight: 600, margin: '0 0 0.7em', breakAfter: 'avoid' }}>
            {tituloSeccao(s)}
          </h2>
          <div style={{ display: 'grid', gridTemplateColumns: `repeat(${n}, minmax(0, 1fr))`, gap: '0.8em' }}>
            {s.itens.map((i, k) => (
              <Cartao key={i.id} e={e}>
                {i.imagem
                  ? <img src={i.imagem} alt="" style={{ width: '100%', aspectRatio: '4 / 3', objectFit: 'cover', display: 'block' }} />
                  : <div aria-hidden style={{ aspectRatio: '16 / 7', background: CORES_SEM_FOTO[k % CORES_SEM_FOTO.length], display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#FFFFFF', fontSize: '1.6em', fontWeight: 600 }}>{iniciais(i.nome)}</div>}
                <div style={{ padding: '0.5em 0.7em 0.6em' }}>
                  <div style={{ fontWeight: 600 }}>{i.nome}</div>
                  {menu.mostrarDescricoes && i.descricao && <div style={{ color: e.suave, fontSize: '0.82em' }}>{i.descricao}</div>}
                  <div style={{ color: e.destaque, fontWeight: 600, marginTop: '0.2em' }}>{preco(i.preco)}</div>
                </div>
              </Cartao>
            ))}
          </div>
        </section>
      ))}
    </div>
  )
}

function Cartao({ children, e }: { children: ReactNode; e: Estilo }) {
  return <div style={{ border: `1px solid ${e.linha}`, borderRadius: '0.6em', overflow: 'hidden', breakInside: 'avoid', background: '#FFFFFF' }}>{children}</div>
}
