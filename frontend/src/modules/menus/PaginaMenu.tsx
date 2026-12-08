import { useEffect, useState } from 'react'
import type { MenuGerado } from '../../types/api'
import { MenuVisual } from './MenuVisual'
import { fundoModelo, rotaMenu, tamanhoPagina } from './modelos'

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

  useEffect(() => {
    const aoMudar = () => setTelemovel(window.innerWidth < 640)
    window.addEventListener('resize', aoMudar)
    return () => window.removeEventListener('resize', aoMudar)
  }, [])

  useEffect(() => {
    if (!rota) return
    const url = rota.tipo === 'imprimir' ? `/api/menus/${rota.id}/gerado` : `/api/menus/publico/${rota.chave}`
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

  if (!rota) return <Aviso texto="Endereço de menu inválido." />
  if (!menu) return erro ? <Aviso texto={erro} /> : <Aviso texto="A carregar o menu…" />

  const imprimir = rota.tipo === 'imprimir'
  const tv = rota.tipo === 'publico' && rota.tv
  return (
    <>
      {imprimir && (
        <>
          <style>{`@page { size: ${tamanhoPagina(menu.papel, menu.modelo)}; margin: 0 } @media print { .barra-menu { display: none !important } }`}</style>
          <div className="barra-menu" style={{ position: 'sticky', top: 0, zIndex: 10, display: 'flex', gap: 12, alignItems: 'center', justifyContent: 'center',
            flexWrap: 'wrap', padding: '10px 16px', background: '#0f172a', color: '#fff', fontFamily: '"Segoe UI", system-ui, sans-serif', fontSize: 14 }}>
            <span>{menu.nome} · {menu.papel === 'Ecra' ? 'A4 horizontal' : menu.modelo === 'Triptico' ? `${menu.papel} horizontal` : menu.papel}</span>
            <button type="button" onClick={() => window.print()}
              style={{ background: '#2563eb', color: '#fff', border: 0, borderRadius: 6, padding: '8px 14px', fontSize: 14, cursor: 'pointer' }}>
              Imprimir ou guardar em PDF
            </button>
            <span style={{ color: '#cbd5e1' }}>Para PDF, escolha «Guardar como PDF» na impressora. Ligue «Gráficos de fundo» para sair com as cores.</span>
          </div>
        </>
      )}
      <main style={{ maxWidth: imprimir || tv ? undefined : 900, margin: '0 auto' }}>
        <MenuVisual menu={menu} ecraCheio={tv} telemovel={!imprimir && !tv && telemovel} />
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
