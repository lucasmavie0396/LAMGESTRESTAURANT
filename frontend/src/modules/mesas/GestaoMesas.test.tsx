import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { CartaoMesa, GestaoSala } from './PaginaMesas'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Mesa, Zona } from '../../types/api'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ utilizador: { id: 1 }, tem: () => true }) }))

const zonas = [{ id: 1, nome: 'Salão', ordem: 1, activo: true, numeroMesas: 1, tabelaPrecoId: null, postos: [] }] as unknown as Zona[]
const mesa = (extra: Partial<Mesa> = {}) =>
  ({ id: 5, nome: 'M5', zonaId: 1, zonaNome: 'Salão', capacidade: 4, estado: 'Livre', activo: true, totalAberto: 0, pedidosAbertos: 0, rowVersion: 'AAE=', ...extra }) as Mesa

describe('gestão de mesas e zonas', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('apaga uma mesa livre (com confirmação); ocupada não mostra o botão; a retirada é explicada', async () => {
    const { pedidos } = servidorFalso({ 'POST /api/mesas/5/apagar': { apagada: false } })
    const confirmar = vi.fn(() => true)
    vi.stubGlobal('confirm', confirmar)
    const aoAlterar = vi.fn(async () => undefined)
    desenhar(<AvisosProvider><CartaoMesa mesa={mesa()} agora={Date.now()} modoGestao zonas={zonas} aoAlterar={aoAlterar} /></AvisosProvider>)
    await vi.waitFor(() => expect(screen.getByRole('button', { name: 'Apagar mesa M5' })).toBeEnabled())
    fireEvent.click(screen.getByRole('button', { name: 'Apagar mesa M5' }))
    await vi.waitFor(() => expect(aoAlterar).toHaveBeenCalled())
    expect(confirmar.mock.calls[0]).toEqual([expect.stringContaining('Apagar a mesa M5?')])
    expect(pedidos.find((p) => p.url.endsWith('/apagar'))!.corpo).toEqual({ rowVersion: 'AAE=' })
    expect(await screen.findByText('Mesa M5 retirada: já tinha vendas ou reservas, fica só no histórico.')).toBeInTheDocument()
    cleanup()

    desenhar(<AvisosProvider><CartaoMesa mesa={mesa({ estado: 'Ocupada' })} agora={Date.now()} modoGestao zonas={zonas} aoAlterar={aoAlterar} /></AvisosProvider>)
    expect(screen.queryByRole('button', { name: 'Apagar mesa M5' })).not.toBeInTheDocument()
  })

  it('edita o nome e a ordem da zona e apaga a zona', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/tabelas-preco': [],
      'GET /api/terminais': [],
      'PUT /api/zonas/1': { id: 1 },
      'DELETE /api/zonas/1': { apagada: true },
    })
    vi.stubGlobal('confirm', () => true)
    const aoAlterar = vi.fn(async () => undefined)
    desenhar(<AvisosProvider><GestaoSala zonas={zonas} mesas={[mesa()]} aoAlterar={aoAlterar} /></AvisosProvider>)
    await vi.waitFor(() => expect(screen.getByRole('button', { name: 'Editar zona Salão' })).toBeEnabled())
    fireEvent.click(screen.getByRole('button', { name: 'Editar zona Salão' }))
    const ficha = screen.getByRole('dialog')
    fireEvent.change(within(ficha).getByLabelText('Nome'), { target: { value: 'Sala principal' } })
    fireEvent.change(within(ficha).getByLabelText(/Ordem/), { target: { value: '3' } })
    fireEvent.click(within(ficha).getByRole('button', { name: 'Guardar' }))
    await vi.waitFor(() => expect(aoAlterar).toHaveBeenCalledTimes(1))
    expect(pedidos.find((p) => p.metodo === 'PUT')!.corpo).toEqual({ nome: 'Sala principal', ordem: 3, tabelaPrecoId: null, tipo: 'Restaurante' })

    fireEvent.click(screen.getByRole('button', { name: 'Apagar zona Salão' }))
    await vi.waitFor(() => expect(aoAlterar).toHaveBeenCalledTimes(2))
    expect(pedidos.some((p) => p.metodo === 'DELETE' && p.url.endsWith('/api/zonas/1'))).toBe(true)
    expect(await screen.findByText('Zona Salão apagada.')).toBeInTheDocument()
  })
})
