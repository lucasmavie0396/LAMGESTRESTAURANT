import type { CSSProperties, ReactNode } from 'react'
import type { ItemMenu, MenuGerado, SeccaoMenu } from '../../types/api'
import { svgQr } from '../../utils/qrPagamento'
import { ESTILOS, colunas, enderecoPublico, iniciais, type Estilo } from './modelos'

/**
 * Desenho de um menu (os cinco modelos). As cores são as do modelo e não mudam com o tema claro/escuro do sistema: o menu é
 * papel ou ecrã de cliente. O mesmo componente serve a pré-visualização, a impressão (PDF) e a página pública do QR.
 */

const formatador = new Intl.NumberFormat('pt-MZ', { minimumFractionDigits: 2, maximumFractionDigits: 2 })


/**
 * `ecraCheio`: ocupa a janela (televisor; letra maior no modelo ecrã). `telemovel`: uma coluna (duas nos cartões), para o
 * QR aberto num telemóvel.
 */
export function MenuVisual({ menu, ecraCheio = false, telemovel = false }: { menu: MenuGerado; ecraCheio?: boolean; telemovel?: boolean }) {
  const e = ESTILOS[menu.modelo]
  const ecra = !telemovel && (menu.modelo === 'Ecra' || menu.papel === 'Ecra')
  const n = telemovel ? (menu.modelo === 'Fotografias' ? 2 : 1) : colunas(menu.modelo, menu.papel)
  const grande = ecra && ecraCheio
  const preco = (v: number) => `${formatador.format(v)}${menu.modelo === 'Ecra' ? '' : ` ${menu.simboloMoeda}`}`
  // No telemóvel o cliente já abriu o QR: não se mostra outra vez.
  const qr = menu.mostrarQr && menu.chavePublica && !telemovel ? svgQr(enderecoPublico(menu.chavePublica), '100%') : null

  const raiz: CSSProperties = {
    background: e.fundo,
    color: e.texto,
    fontFamily: e.letra,
    fontSize: grande ? '1.35rem' : ecra ? '15px' : menu.papel === 'A5' ? '13px' : '14px',
    lineHeight: 1.35,
    padding: telemovel ? '1.4em 1.1em' : ecra ? '2.2em 2.6em' : '2.4em 2.6em',
    minHeight: ecraCheio ? '100vh' : undefined,
    printColorAdjust: 'exact',
    WebkitPrintColorAdjust: 'exact',
    boxSizing: 'border-box',
  }

  const cabecalho = (
    <Cabecalho menu={menu} e={e} lado={ecra && !grande ? 'esquerda' : menu.modelo === 'Escuro' || menu.modelo === 'Fotografias' ? 'esquerda' : 'centro'} />
  )

  const corpo = menu.seccoes.length === 0
    ? <p style={{ color: e.suave, textAlign: 'center', marginTop: '3em' }}>Este menu ainda não tem produtos.</p>
    : menu.modelo === 'Fotografias'
      ? <Cartoes menu={menu} e={e} n={n} preco={preco} />
      : (
        <div style={{ columnCount: n, columnGap: '2.4em', marginTop: e.painel ? 0 : '1.6em' }}>
          {menu.seccoes.map((s) => <Seccao key={s.categoriaId} s={s} menu={menu} e={e} preco={preco} />)}
        </div>
      )

  return (
    <div className="tema-claro menu-visual" style={raiz} data-modelo={menu.modelo}>
      {cabecalho}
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
    </div>
  )
}

function Cabecalho({ menu, e, lado }: { menu: MenuGerado; e: Estilo; lado: 'centro' | 'esquerda' }) {
  const classico = menu.modelo === 'Classico'
  const logotipo = menu.logotipo
    ? <img src={menu.logotipo} alt="" style={{ height: '4.2em', maxWidth: '9em', objectFit: 'contain' }} />
    : (
      <div aria-hidden style={{
        width: '3.4em', height: '3.4em', borderRadius: menu.modelo === 'Escuro' ? '0.5em' : '50%', display: 'flex', alignItems: 'center', justifyContent: 'center',
        border: classico ? `1.5px solid ${e.destaque}` : undefined, background: classico ? undefined : e.destaque,
        color: classico ? e.destaque : e.fundo === '#FFFFFF' || e.painel ? '#FFFFFF' : e.fundo, fontWeight: 600, fontSize: '1.05em',
      }}>{iniciais(menu.estabelecimento || menu.nome)}</div>
    )
  const nome = (
    <div>
      <div style={{ fontSize: '1.7em', fontWeight: classico ? 400 : 600, letterSpacing: classico ? '0.12em' : undefined, textTransform: classico ? 'uppercase' : undefined }}>
        {menu.estabelecimento || menu.nome}
      </div>
      {menu.titulo && <div style={{ color: e.destaque, fontStyle: classico ? 'italic' : undefined, fontSize: '0.95em' }}>{menu.titulo}</div>}
    </div>
  )
  if (lado === 'centro')
    return (
      <header style={{ textAlign: 'center', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: '0.5em' }}>
        {logotipo}
        {nome}
        <div style={{ width: '4em', borderTop: `1px solid ${e.destaque}`, marginTop: '0.4em' }} />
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

function Seccao({ s, menu, e, preco }: { s: SeccaoMenu; menu: MenuGerado; e: Estilo; preco: (v: number) => string }) {
  const classico = menu.modelo === 'Classico'
  return (
    <section style={{ breakInside: 'avoid-column', marginBottom: '1.4em' }}>
      <h2 style={{ color: e.destaque, fontSize: '0.85em', letterSpacing: '0.12em', textTransform: 'uppercase', fontWeight: 600, margin: '0 0 0.5em', breakAfter: 'avoid' }}>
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
