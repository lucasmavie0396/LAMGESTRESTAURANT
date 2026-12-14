import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { LimpezaSistema } from './LimpezaSistema'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { EstadoLimpeza } from '../../types/api'

const estado = (valor: number): EstadoLimpeza => ({
  baseMb: 120, limiteMb: 10240, registoTransaccoesMb: 40, tabelas: [],
  itens: [{
    tipo: 'ImagensSemUso', titulo: 'Fotos que já não são usadas', descricao: 'Fotos guardadas na base que nada usa.',
    quantidade: 4, mb: 0.3, disponivel: true, motivo: null, minimo: 7, valor, local: null,
  }],
})

describe('limpeza: fotos sem uso', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('muda os dias, mostra quantas fotos e limpa com confirmação', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/sistema/limpeza': (p: { url: string }) => estado(Number(new URL(p.url, 'http://x').searchParams.get('diasImagens'))),
      'POST /api/sistema/limpeza': { tipo: 'ImagensSemUso', apagados: 4, mbLibertados: 0.3, mensagem: '4 fotos sem uso guardadas há mais de 60 dias apagadas.' },
    })
    const confirmar = vi.fn(() => true)
    vi.stubGlobal('confirm', confirmar)
    desenhar(<AvisosProvider><LimpezaSistema /></AvisosProvider>)

    const item = (await screen.findByText('Fotos que já não são usadas')).closest('li')!
    expect(within(item).getByText('4 · 0,3 MB')).toBeInTheDocument()
    expect(pedidos[0].url).toContain('diasImagens=30')
    fireEvent.change(within(item).getByRole('combobox'), { target: { value: '60' } })
    await vi.waitFor(() => expect(pedidos.some((p) => p.url.includes('diasImagens=60'))).toBe(true))

    const botao = within((await screen.findByText('Fotos que já não são usadas')).closest('li')!).getByRole('button', { name: /Limpar/ })
    await vi.waitFor(() => expect(botao).toBeEnabled())
    fireEvent.click(botao)
    expect(await screen.findByText(/4 fotos sem uso guardadas há mais de 60 dias apagadas/)).toBeInTheDocument()
    expect(confirmar.mock.calls[0]).toEqual([expect.stringContaining('apagar 4 fotos')])
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toEqual({ tipo: 'ImagensSemUso', valor: 60 })
  })
})
