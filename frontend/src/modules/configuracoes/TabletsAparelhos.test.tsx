import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { TabletsAparelhos } from './TabletsAparelhos'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
import { api } from '../../api/cliente'
import { AvisosProvider } from '../../contexts/AvisosContext'
import type { Aparelho, PostoEstado } from '../../types/api'

const posto = { id: 4, nome: 'Caixa 1', ligacaoTablets: true, tabletsMaximo: 2, tabletsActivos: 1 } as unknown as PostoEstado
const tablet: Aparelho = {
  id: 9, terminalId: 4, posto: 'Caixa 1', nome: 'Tablet Sala', modelo: 'SUNMI V2s', versaoApp: '1.0.80', estado: 'Activo',
  emparelhadoEmUtc: '2026-12-10T08:00:00Z', online: true, vistoEmUtc: new Date().toISOString(), vistoEndereco: '192.168.1.40', vistoPor: 'Ana',
  bloqueadoEmUtc: null, bloqueadoPor: null, motivoBloqueio: null, zonas: [2],
}

describe('tablets emparelhados', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    delete window.LamgestPDA
  })

  it('lista cada tablet com estado, operador e zonas, e bloqueia com motivo', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/configuracoes/postos/aparelhos': [tablet],
      'GET /api/zonas': [{ id: 2, nome: 'Esplanada', ordem: 0, activo: true, numeroMesas: 4 }],
      'POST /api/configuracoes/postos/aparelhos/9/bloquear': new RespostaHttp(204),
    })
    vi.spyOn(window, 'prompt').mockReturnValue('Perdido')
    desenhar(<AvisosProvider><TabletsAparelhos postos={[posto]} aoMudar={() => {}} /></AvisosProvider>)

    expect(await screen.findByText('Tablet Sala')).toBeInTheDocument()
    expect(screen.getByText('Online')).toBeInTheDocument()
    expect(screen.getByText(/Ana · 192\.168\.1\.40/)).toBeInTheDocument()
    expect(await screen.findByText('Esplanada')).toBeInTheDocument()
    expect(screen.getByText(/1 activos no posto Caixa 1 \(máximo 2\)/)).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Bloquear Tablet Sala' }))
    await waitFor(() => expect(pedidos.some((p) => p.metodo === 'POST' && p.url.endsWith('/aparelhos/9/bloquear'))).toBe(true))
    expect(pedidos.find((p) => p.url.endsWith('/bloquear'))!.corpo).toEqual({ motivo: 'Perdido' })
  })

  it('aparelho bloqueado: a resposta do servidor avisa a app de venda', async () => {
    servidorFalso({
      'GET /api/mesas': new RespostaHttp(403, { type: 'aparelho-bloqueado', title: 'Aparelho', detail: 'Este aparelho (Tablet Sala) foi bloqueado: Perdido.' }),
    })
    const aparelhoBloqueado = vi.fn()
    window.LamgestPDA = { aparelhoBloqueado } as unknown as NonNullable<typeof window.LamgestPDA>
    await expect(api.get('/api/mesas')).rejects.toThrow()
    expect(aparelhoBloqueado).toHaveBeenCalledWith('Este aparelho (Tablet Sala) foi bloqueado: Perdido.')
  })
})
