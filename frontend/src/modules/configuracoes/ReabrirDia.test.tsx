import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { ReabrirDia } from './ReabrirDia'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { DiaOperacao, EstadoDiaOperacao } from '../../types/api'

const permissoes = vi.hoisted(() => ({ lista: new Set<string>() }))
vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ tem: (p: string) => permissoes.lista.has(p) }) }))

const fechado: DiaOperacao = {
  id: 7, data: '2026-12-16', estado: 'Fechado', numero: 'FD-2026-000012', abertoPor: 'Ana', abertoEmUtc: '2026-12-16T06:00:00Z',
  fechadoPor: 'Ana', fechadoEmUtc: '2026-12-16T14:00:00Z', caixas: 2, caixasAbertos: 0, rowVersion: 'AAAA',
}
const estado = (aberto: DiaOperacao | null): EstadoDiaOperacao => ({ exigir: true, aberto, ultimoFechado: fechado, hoje: '2026-12-16', agoraUtc: '2026-12-16T15:00:00Z' })

describe('Configurações → Sistema: reabrir dia fechado por engano', () => {
  afterEach(() => {
    cleanup()
    permissoes.lista.clear()
    vi.unstubAllGlobals()
  })

  it('não aparece sem a permissão (só o administrador a tem)', () => {
    servidorFalso({ 'GET /api/caixa/dias/estado': estado(null) })
    desenhar(<AvisosProvider><ReabrirDia /></AvisosProvider>)
    expect(screen.queryByText('Reabrir dia fechado por engano')).not.toBeInTheDocument()
  })

  it('reabre o último dia fechado com motivo e confirmação', async () => {
    permissoes.lista.add('caixa.dia-reabrir')
    const { pedidos } = servidorFalso({
      'GET /api/caixa/dias/estado': estado(null),
      'POST /api/caixa/dias/7/reabrir': { ...fechado, estado: 'Aberto', numero: null, reaberturas: 1 },
    })
    desenhar(<AvisosProvider><ReabrirDia /></AvisosProvider>)
    expect(await screen.findByText('Dia 16/12/2026 · FD-2026-000012')).toBeInTheDocument()
    const botao = screen.getByRole('button', { name: 'Reabrir o dia 16/12/2026' })
    expect(botao).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Motivo (obrigatório)'), { target: { value: 'Fechado a meio do turno' } })
    fireEvent.click(botao)
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Reabrir o dia' }))
    expect(await screen.findByText(/está aberto de novo/)).toBeInTheDocument()
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toEqual({ motivo: 'Fechado a meio do turno', rowVersion: 'AAAA' })
  })

  it('com um dia aberto não há nada a reabrir', async () => {
    permissoes.lista.add('caixa.dia-reabrir')
    servidorFalso({ 'GET /api/caixa/dias/estado': estado({ ...fechado, id: 8, data: '2026-12-17', estado: 'Aberto', numero: null }) })
    desenhar(<AvisosProvider><ReabrirDia /></AvisosProvider>)
    expect(await screen.findByText(/O dia 17\/12\/2026 está aberto: não há nada a reabrir/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Reabrir o dia/ })).not.toBeInTheDocument()
  })
})
