import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { RedeTablets } from './RedeTablets'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'

const CABO = { rede: '192.168.1.0/24', nome: 'Ethernet', endereco: '192.168.1.10', semFios: false }
const WIFI = { rede: '192.168.50.0/24', nome: 'Wi-Fi', endereco: '192.168.50.10', semFios: true }
const rede = (redes: object[], redeTablets: string | null = null) => ({ enderecos: [], porta: 8080, enderecosVpn: [], redes, redeTablets })

describe('rede dos tablets', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('mostra as redes do servidor e guarda a escolhida', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/configuracoes/postos/rede': rede([CABO, WIFI]), 'PUT /api/configuracoes': [] })
    const aoMudar = vi.fn()
    desenhar(<AvisosProvider><RedeTablets aoMudar={aoMudar} /></AvisosProvider>)

    const escolha = await screen.findByLabelText('Rede para ligar os tablets')
    expect(escolha).toHaveValue('')
    expect(screen.getByRole('button', { name: 'Guardar' })).toBeDisabled()
    expect(screen.getByRole('option', { name: 'Wi-Fi · 192.168.50.10 (192.168.50.0/24)' })).toBeInTheDocument()

    fireEvent.change(escolha, { target: { value: WIFI.rede } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar' }))
    await waitFor(() => expect(aoMudar).toHaveBeenCalled())
    expect(pedidos.find((p) => p.metodo === 'PUT')?.corpo).toEqual({ valores: { 'tablets.rede': '192.168.50.0/24' } })
  })

  it('avisa quando o servidor não está na rede escolhida, mesmo que só reste uma', async () => {
    servidorFalso({ 'GET /api/configuracoes/postos/rede': rede([CABO], WIFI.rede) })
    desenhar(<AvisosProvider><RedeTablets aoMudar={() => {}} /></AvisosProvider>)

    expect(await screen.findByText(/não está ligado à rede escolhida para os tablets/)).toBeInTheDocument()
    expect(screen.getByLabelText('Rede para ligar os tablets')).toHaveValue(WIFI.rede)
  })

  it('com uma só rede e nada escolhido não aparece', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/configuracoes/postos/rede': rede([CABO]) })
    desenhar(<AvisosProvider><RedeTablets aoMudar={() => {}} /></AvisosProvider>)

    await waitFor(() => expect(pedidos).toHaveLength(1))
    await new Promise((r) => setTimeout(r, 20))
    expect(screen.queryByText('Rede dos tablets')).not.toBeInTheDocument()
  })
})
