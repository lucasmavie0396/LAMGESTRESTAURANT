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
    expect(pedidos.find((p) => p.metodo === 'PUT')?.corpo).toEqual({ valores: { 'tablets.rede': '192.168.50.0/24', 'tablets.rede-por-router': 'false' } })
  })

  it('avisa quando o servidor não está na rede escolhida, mesmo que só reste uma', async () => {
    servidorFalso({ 'GET /api/configuracoes/postos/rede': rede([CABO], WIFI.rede) })
    desenhar(<AvisosProvider><RedeTablets aoMudar={() => {}} /></AvisosProvider>)

    expect(await screen.findByText(/não está ligado à rede escolhida para os tablets/)).toBeInTheDocument()
    expect(screen.getByLabelText('Rede para ligar os tablets')).toHaveValue(WIFI.rede)
  })

  it('com o servidor só no cabo, indica-se o Wi-Fi atrás de outro router pelo IP de um tablet', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/configuracoes/postos/rede': rede([CABO]), 'PUT /api/configuracoes': [] })
    desenhar(<AvisosProvider><RedeTablets aoMudar={() => {}} /></AvisosProvider>)

    fireEvent.change(await screen.findByLabelText('Rede para ligar os tablets'), { target: { value: 'router' } })
    expect(screen.getByText('192.168.1.10:8080')).toBeInTheDocument() // o endereço a experimentar no tablet
    const gravar = screen.getByRole('button', { name: 'Guardar' })
    expect(gravar).toBeDisabled()
    fireEvent.change(screen.getByLabelText('IP de um tablet ou rede dele'), { target: { value: '192.168.50.23' } })
    fireEvent.click(gravar)
    await waitFor(() => expect(pedidos.find((p) => p.metodo === 'PUT')?.corpo)
      .toEqual({ valores: { 'tablets.rede': '192.168.50.0/24', 'tablets.rede-por-router': 'true' } }))
  })

  it('rede atrás de um router já guardada: não aparece como desligada', async () => {
    servidorFalso({ 'GET /api/configuracoes/postos/rede': { ...rede([CABO], WIFI.rede), porRouter: true } })
    desenhar(<AvisosProvider><RedeTablets aoMudar={() => {}} /></AvisosProvider>)

    expect(await screen.findByLabelText('IP de um tablet ou rede dele')).toHaveValue(WIFI.rede)
    expect(screen.getByText('Escolhida')).toBeInTheDocument()
    expect(screen.queryByText(/não está ligado à rede escolhida/)).not.toBeInTheDocument()
  })
})
