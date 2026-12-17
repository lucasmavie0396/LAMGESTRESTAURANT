import { useEffect, useMemo, useState } from 'react'
import type { MenuGerado, PapelMenu } from '../../types/api'
import { MenuVisual } from './MenuVisual'
import { fundoModelo, rotaMenu, tamanhoPagina } from './modelos'

/** Papéis que se podem escolher na hora de imprimir ou descarregar o PDF. */
const PAPEIS_IMPRESSAO: PapelMenu[] = ['A3', 'A4', 'A5']
const ePapel = (v: string | null): v is PapelMenu => v === 'A3' || v === 'A4' || v === 'A5' || v === 'Ecra'

/** De quanto em quanto tempo o televisor volta a buscar o menu (preços e produtos esgotados). */
const ACTUALIZAR_TV_MS = 60_000

async function obter(url: string): Promise<MenuGerado> {
  const r = await fetch(url, { credentials: 'same-origin', cache: 'no-store' })
  if (r.ok) return (await r.json()) as MenuGerado
  if (r.status === 401) throw new Error('Inicie sessão no LAMGest e volte a abrir o menu.')
  if (r.status === 403) throw new Error('Não tem permissão para ver os menus.')
  const corpo = (await r.json().catch(() => null)) as { detail?: string } | null
  throw new Error(corpo?.detail ?? 'Este menu não está disponível.')
}

/**
 * Página do menu fora da aplicação (sem barra nem menus do LAMGest): o QR das mesas, o televisor do balcão e a folha para
 * imprimir ou guardar em PDF.
 */
export function PaginaMenu() {
  const rota = rotaMenu(window.location.pathname, window.location.search)
  const [menu, setMenu] = useState<MenuGerado | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [telemovel, setTelemovel] = useState(() => window.innerWidth < 640)
  // Impressão: `papel` muda só esta folha (o menu gravado fica igual); `ficha` vem quando é o servidor a gerar o PDF.
  const parametros = new URLSearchParams(window.location.search)
  const ficha = parametros.get('ficha')
  const papelPedido = parametros.get('papel')
  const [papel, setPapel] = useState<PapelMenu | null>(ePapel(papelPedido) ? papelPedido : null)
  const [aGerar, setAGerar] = useState(false)
  const [erroPdf, setErroPdf] = useState<string | null>(null)

  useEffect(() => {
    const aoMudar = () => setTelemovel(window.innerWidth < 640)
    window.addEventListener('resize', aoMudar)
    return () => window.removeEventListener('resize', aoMudar)
  }, [])

  useEffect(() => {
    if (!rota) return
    const url = rota.tipo === 'imprimir'
      ? ficha ? `/api/menus/${rota.id}/gerado-pdf?ficha=${encodeURIComponent(ficha)}` : `/api/menus/${rota.id}/gerado`
      : `/api/menus/publico/${rota.chave}`
    let vivo = true
    const carregar = () =>
      obter(url).then(
        (m) => { if (vivo) { setMenu(m); setErro(null) } },
        // No televisor, uma falha passageira (rede, servidor a reiniciar) não apaga o menu que está no ecrã.
        (e: unknown) => { if (vivo) setErro(e instanceof Error ? e.message : 'Este menu não está disponível.') },
      )
    void carregar()
    const tv = rota.tipo === 'publico' && rota.tv
    const temporizador = tv ? window.setInterval(() => void carregar(), ACTUALIZAR_TV_MS) : undefined
    return () => { vivo = false; window.clearInterval(temporizador) }
    // A rota vem do endereço e não muda enquanto a página está aberta.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  useEffect(() => {
    if (!menu) return
    document.title = `${menu.nome} · ${menu.estabelecimento || 'Menu'}`
    document.body.style.background = fundoModelo(menu.modelo)
    document.body.style.margin = '0'
  }, [menu])

  // O mesmo objecto enquanto o menu e o papel não mudam (a paginação só se refaz quando mudam).
  const comPapel = useMemo(() => (menu && rota?.tipo === 'imprimir' && papel && papel !== menu.papel ? { ...menu, papel } : menu), [menu, papel, rota?.tipo])

  if (!rota) return <Aviso texto="Endereço de menu inválido." />
  if (!menu) return erro ? <Aviso texto={erro} /> : <Aviso texto="A carregar o menu…" />

  const imprimir = rota.tipo === 'imprimir'
  const tv = rota.tipo === 'publico' && rota.tv
  const folha = imprimir && papel ? papel : menu.papel
  const desenhado = comPapel ?? menu
  const papeis = menu.papel === 'Ecra' ? [...PAPEIS_IMPRESSAO, 'Ecra' as const] : PAPEIS_IMPRESSAO
  const nomePapel = (p: PapelMenu) => (p === 'Ecra' ? 'Ecrã (A4 horizontal)' : menu.modelo === 'Triptico' ? `${p} horizontal` : p)

  const descarregar = async () => {
    if (rota.tipo !== 'imprimir') return
    setAGerar(true)
    setErroPdf(null)
    try {
      const r = await fetch(`/api/menus/${rota.id}/pdf?papel=${folha}`, { credentials: 'same-origin', cache: 'no-store' })
      if (!r.ok) {
        const corpo = (await r.json().catch(() => null)) as { detail?: string } | null
        throw new Error(corpo?.detail ?? 'Não foi possível gerar o PDF. Use «Imprimir» e escolha «Guardar como PDF» na impressora.')
      }
      const endereco = URL.createObjectURL(await r.blob())
      const a = document.createElement('a')
      a.href = endereco
      a.download = `Menu ${menu.nome.replace(/[\\/:*?"<>|]/g, '-')} ${folha === 'Ecra' ? 'Ecra' : folha}.pdf`
      document.body.appendChild(a)
      a.click()
      a.remove()
      window.setTimeout(() => URL.revokeObjectURL(endereco), 60_000)
    } catch (e) {
      setErroPdf(e instanceof Error ? e.message : 'Não foi possível gerar o PDF.')
    } finally {
      setAGerar(false)
    }
  }

  const botao = { border: 0, borderRadius: 6, padding: '8px 14px', fontSize: 14, cursor: 'pointer' } as const
  return (
    <>
      {imprimir && (
        <>
          {/* `print-color-adjust`: as cores e fotografias de fundo saem sem ligar «Gráficos de fundo». */}
          <style>{`@page { size: ${tamanhoPagina(folha, menu.modelo)}; margin: 0 } @media print { .barra-menu { display: none !important } }
            html, body { -webkit-print-color-adjust: exact; print-color-adjust: exact }`}</style>
          {!ficha && (
            <div className="barra-menu" style={{ position: 'sticky', top: 0, zIndex: 10, display: 'flex', gap: 12, alignItems: 'center', justifyContent: 'center',
              flexWrap: 'wrap', padding: '10px 16px', background: '#0f172a', color: '#fff', fontFamily: '"Segoe UI", system-ui, sans-serif', fontSize: 14 }}>
              <span>{menu.nome}</span>
              <label style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
                Papel
                <select value={folha} onChange={(e) => setPapel(e.target.value as PapelMenu)} disabled={aGerar}
                  style={{ borderRadius: 6, padding: '6px 8px', fontSize: 14, color: '#0f172a' }}>
                  {papeis.map((p) => <option key={p} value={p}>{nomePapel(p)}</option>)}
                </select>
              </label>
              <button type="button" onClick={() => void descarregar()} disabled={aGerar}
                style={{ ...botao, background: '#2563eb', color: '#fff', opacity: aGerar ? 0.7 : 1 }}>
                {aGerar ? 'A gerar o PDF…' : 'Descarregar PDF'}
              </button>
              <button type="button" onClick={() => window.print()} disabled={aGerar} style={{ ...botao, background: '#e2e8f0', color: '#0f172a' }}>
                Imprimir
              </button>
              {erroPdf && <span role="alert" style={{ color: '#fecaca', flexBasis: '100%', textAlign: 'center' }}>{erroPdf}</span>}
            </div>
          )}
        </>
      )}
      <main style={{ maxWidth: imprimir || tv ? undefined : 900, margin: '0 auto' }}>
        <MenuVisual menu={desenhado} ecraCheio={tv} telemovel={!imprimir && !tv && telemovel} paginado={imprimir} />
      </main>
    </>
  )
}

function Aviso({ texto }: { texto: string }) {
  return (
    <div style={{ minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center', padding: 24, textAlign: 'center',
      fontFamily: '"Segoe UI", system-ui, sans-serif', color: '#334155', background: '#f8fafc' }}>
      <p style={{ maxWidth: 420, fontSize: 16 }}>{texto}</p>
    </div>
  )
}
