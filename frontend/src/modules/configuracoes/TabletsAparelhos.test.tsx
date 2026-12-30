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

  it('app dos tablets: actualiza daqui os que podem e diz quais se trocam à mão', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/configuracoes/postos/aparelhos': [
        { ...tablet, appActualizavel: true }, { ...tablet, id: 10, nome: 'Tablet Bar', appActualizavel: true },
        { ...tablet, id: 11, nome: 'Antigo' }, { ...tablet, id: 12, nome: 'Em dia', versaoApp: '1.0.81', appActualizavel: true },
        { ...tablet, id: 13, nome: 'Pedido', appActualizavel: true, actualizarPedidoEmUtc: '2026-12-29T10:00:00Z', actualizarErro: 'Sem espaço.' },
      ],
      'GET /api/configuracoes/postos/app-venda': { disponivel: true, tamanho: 1, actualizadaEmUtc: null, enderecos: [], versao: '1.0.81', chaveFixa: true },
      'GET /api/zonas': [],
      'POST /api/configuracoes/postos/aparelhos/actualizar-app': 2,
    })
    desenhar(<AvisosProvider><TabletsAparelhos postos={[posto]} aoMudar={() => {}} /></AvisosProvider>)
    const todos = await screen.findByRole('button', { name: 'Actualizar todos (2)' })
    expect(screen.queryByRole('button', { name: 'Actualizar a app de Antigo' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Actualizar a app de Em dia' })).toBeNull()
    expect(screen.getByText('Troque-a à mão, pelo QR code.')).toBeInTheDocument()
    expect(screen.getByText('Não actualizou: Sem espaço.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cancelar a actualização de Pedido' })).toBeInTheDocument()
    await waitFor(() => expect(todos).toBeEnabled())
    fireEvent.click(todos)
    await waitFor(() => expect(pedidos.find((p) => p.url.endsWith('/actualizar-app'))?.corpo).toEqual({ ids: [9, 10] }))
  })

  it.each([
    ['servidor sem versão da app', { versao: null, chaveFixa: false }, {}, /este servidor ainda não tem uma app que o permita/],
    ['chave provisória no servidor', { versao: '1.0.81', chaveFixa: false }, {}, /a app deste servidor tem uma chave provisória/],
    ['chave antiga no tablet', { versao: '1.0.81', chaveFixa: true }, {}, /a app instalada tem uma chave antiga/],
    ['tablets em dia', { versao: '1.0.81', chaveFixa: true }, { versaoApp: '1.0.81', appActualizavel: true }, /já têm a versão deste servidor/],
  ])('explica porque falta o botão «Actualizar»: %s', async (_, app, aparelho, texto) => {
    servidorFalso({
      'GET /api/configuracoes/postos/aparelhos': [{ ...tablet, ...aparelho }],
      'GET /api/configuracoes/postos/app-venda': { disponivel: true, tamanho: 1, actualizadaEmUtc: null, enderecos: [], ...app },
      'GET /api/zonas': [],
    })
    desenhar(<AvisosProvider><TabletsAparelhos postos={[posto]} aoMudar={() => {}} /></AvisosProvider>)
    expect(await screen.findByText(texto)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Actualizar/ })).toBeNull()
  })

  it('com o botão «Actualizar» à vista não há explicação', async () => {
    servidorFalso({
      'GET /api/configuracoes/postos/aparelhos': [{ ...tablet, appActualizavel: true }],
      'GET /api/configuracoes/postos/app-venda': { disponivel: true, tamanho: 1, actualizadaEmUtc: null, enderecos: [], versao: '1.0.81', chaveFixa: true },
      'GET /api/zonas': [],
    })
    desenhar(<AvisosProvider><TabletsAparelhos postos={[posto]} aoMudar={() => {}} /></AvisosProvider>)
    expect(await screen.findByRole('button', { name: 'Actualizar a app de Tablet Sala' })).toBeInTheDocument()
    expect(screen.queryByText(/botão|não se pode actualizar daqui/)).toBeNull()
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
