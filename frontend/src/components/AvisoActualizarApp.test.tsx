import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { AvisoActualizarApp } from './AvisoActualizarApp'
import { desenhar, servidorFalso } from '../testes/servidorFalso'
import { definirVendaEmCurso } from '../utils/vendaEmCurso'
import { versaoAnterior } from '../utils/versoes'

const nova = { versao: '1.0.18', codigo: 18, chaveFixa: true, tamanho: 2000, sha256: 'ab' }
const app = (accoes: object) => {
  window.LamgestPDA = { versaoApp: () => '{"versao":"1.0.17","codigo":17,"chaveFixa":true}', ...accoes } as unknown as NonNullable<typeof window.LamgestPDA>
}
const andar = (estado: string, mensagem = '') =>
  act(() => { window.dispatchEvent(new CustomEvent('lamgest-actualizacao', { detail: JSON.stringify({ estado, mensagem }) })) })

describe('actualização da app do tablet', () => {
  beforeEach(() => definirVendaEmCurso(false))
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    delete window.LamgestPDA
  })

  it('compara as versões número a número', () => {
    expect(versaoAnterior('1.0.9', '1.0.10')).toBe(true)
    expect(versaoAnterior('1.0.10', '1.0.10')).toBe(false)
    expect(versaoAnterior('1.0.11', '1.0.10')).toBe(false)
    expect(versaoAnterior('teste', '1.0.10')).toBe(false)
    expect(versaoAnterior('1.0.9', null)).toBe(false)
  })

  it('diz a versão ao servidor, espera que a venda acabe e entrega o pedido à app; uma falha chega à gestão', async () => {
    const { pedidos } = servidorFalso({ 'POST /api/tablets/aparelho/app': { actualizacao: nova } })
    const actualizarApp = vi.fn()
    app({ actualizarApp })
    definirVendaEmCurso(true)
    desenhar(<AvisoActualizarApp />)
    await waitFor(() => expect(pedidos.find((p) => p.url.endsWith('/aparelho/app'))?.corpo).toEqual({ versao: '1.0.17', chaveFixa: true, erro: null }))
    expect(screen.queryByRole('button', { name: 'Actualizar agora' })).toBeNull()

    act(() => definirVendaEmCurso(false))
    fireEvent.click(await screen.findByRole('button', { name: 'Actualizar agora' }))
    expect(JSON.parse(actualizarApp.mock.calls[0][0] as string)).toEqual(nova)
    andar('a-descarregar')
    expect(screen.getByRole('button', { name: 'A descarregar…' })).toBeDisabled()
    andar('a-instalar')
    expect(screen.getByRole('button', { name: 'Actualizar agora' })).toBeEnabled()
    andar('erro', 'Sem espaço livre no aparelho.')
    expect(screen.getByText('Sem espaço livre no aparelho.')).toBeInTheDocument()
    await waitFor(() => expect(pedidos.some((p) => (p.corpo as { erro?: string } | null)?.erro === 'Sem espaço livre no aparelho.')).toBe(true))
  })

  it('no computador e nas apps antigas não pergunta nada', async () => {
    const { pedidos } = servidorFalso({})
    app({}) // sem «actualizarApp»
    desenhar(<AvisoActualizarApp />)
    await act(() => new Promise((r) => setTimeout(r, 300)))
    expect(pedidos.some((p) => p.url.includes('/aparelho/app'))).toBe(false)
  })
})
