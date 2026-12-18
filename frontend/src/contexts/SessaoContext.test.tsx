import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import { SessaoProvider, useSessao } from './SessaoContext'
import { reporJanela } from '../utils/janelaSistema'
import { RespostaHttp, servidorFalso } from '../testes/servidorFalso'

const ana = { id: 1, nomeCompleto: 'Ana Gerente', permissoes: [] }

function Ecra() {
  const { utilizador, aCarregar, erroArranque } = useSessao()
  return <p>{aCarregar ? 'a carregar' : utilizador ? 'dentro' : erroArranque ? 'erro' : 'entrada'}</p>
}
const abrir = () => render(<SessaoProvider><Ecra /></SessaoProvider>)

/** Canal falso: com outra janela do sistema aberta, responde a quem pergunta. */
function outrasJanelas(aberta: boolean) {
  vi.stubGlobal('BroadcastChannel', class extends EventTarget {
    postMessage(m: string) {
      if (aberta && m === 'ha-alguem') setTimeout(() => this.dispatchEvent(new MessageEvent('message', { data: 'estou-aqui' })))
    }
    close() {}
  })
}

describe('sessão ao voltar a abrir o sistema', () => {
  beforeEach(() => { sessionStorage.clear(); reporJanela(); outrasJanelas(false) })
  afterEach(() => { cleanup(); reporJanela(); sessionStorage.clear(); vi.unstubAllGlobals() })

  const servidor = (logout: unknown = new RespostaHttp(204)) => servidorFalso({ 'GET /api/auth/me': ana, 'POST /api/auth/logout': logout })
  const saiu = (pedidos: { url: string }[]) => pedidos.some((p) => p.url === '/api/auth/logout')

  it('aberto de novo com a sessão anterior ainda no navegador: termina-a e pede a entrada', async () => {
    const { pedidos } = servidor()
    abrir()
    expect(await screen.findByText('entrada', undefined, { timeout: 3000 })).toBeInTheDocument()
    expect(saiu(pedidos)).toBe(true)
  })

  it('recarregar a página mantém a sessão', async () => {
    sessionStorage.setItem('lamgest.janela', '1')
    sessionStorage.setItem('lamgest.janela-saida', String(Date.now() - 1000))
    const { pedidos } = servidor()
    abrir()
    expect(await screen.findByText('dentro')).toBeInTheDocument()
    expect(saiu(pedidos)).toBe(false)
  })

  it('janela reposta pelo navegador muito depois de fechada pede a entrada', async () => {
    sessionStorage.setItem('lamgest.janela', '1')
    sessionStorage.setItem('lamgest.janela-saida', String(Date.now() - 60_000))
    servidor()
    abrir()
    expect(await screen.findByText('entrada', undefined, { timeout: 3000 })).toBeInTheDocument()
  })

  it('segunda janela com o sistema aberto aproveita a sessão', async () => {
    outrasJanelas(true)
    const { pedidos } = servidor()
    abrir()
    expect(await screen.findByText('dentro')).toBeInTheDocument()
    expect(saiu(pedidos)).toBe(false)
  })

  it('se não conseguir terminar a sessão antiga, não entra com ela', async () => {
    servidor(new RespostaHttp(500, { title: 'Erro' }))
    abrir()
    await waitFor(() => expect(screen.getByText('erro')).toBeInTheDocument(), { timeout: 3000 })
  })
})
