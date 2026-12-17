import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { PaginaMenu } from './PaginaMenu'
import { RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
import type { MenuGerado } from '../../types/api'

const menu: MenuGerado = {
  id: 5, nome: 'Almoço', titulo: 'Ementa', rodape: null, modelo: 'Escuro', papel: 'A4', mostrarDescricoes: true, mostrarFotografias: false,
  mostrarQr: false, estabelecimento: 'Restaurante', logotipo: null, simboloMoeda: 'MT', chavePublica: null,
  seccoes: [{ categoriaId: 1, nome: 'Grelhados', descricao: null, caminho: [], itens: [{ id: 9, nome: 'Frango grelhado', descricao: null, preco: 550, imagem: null }] }],
}

describe('menu: imprimir e descarregar PDF', () => {
  let descarregado: string | null
  beforeEach(() => {
    window.history.pushState({}, '', '/menu/imprimir/5')
    descarregado = null
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:menu'), revokeObjectURL: vi.fn() }))
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { descarregado = this.download })
  })
  afterEach(() => {
    cleanup()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
    window.history.pushState({}, '', '/')
  })

  it('descarrega o PDF no papel escolhido', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/menus/5/gerado': menu, 'GET /api/menus/5/pdf': {} })
    render(<PaginaMenu />)
    const papel = await screen.findByRole('combobox', { name: 'Papel' })
    expect(papel).toHaveValue('A4')
    expect(screen.getAllByRole('option').map((o) => o.textContent)).toEqual(['A3', 'A4', 'A5'])
    fireEvent.change(papel, { target: { value: 'A3' } })
    fireEvent.click(screen.getByRole('button', { name: 'Descarregar PDF' }))
    await waitFor(() => expect(descarregado).toBe('Menu Almoço A3.pdf'))
    expect(pedidos.some((p) => p.url === '/api/menus/5/pdf?papel=A3')).toBe(true)
    expect(screen.getByRole('button', { name: 'Imprimir' })).toBeInTheDocument()
  })

  it('mostra o erro do servidor quando não consegue gerar o PDF', async () => {
    servidorFalso({
      'GET /api/menus/5/gerado': menu,
      'GET /api/menus/5/pdf': new RespostaHttp(422, { detail: 'O Microsoft Edge não está instalado neste servidor.' }),
    })
    render(<PaginaMenu />)
    fireEvent.click(await screen.findByRole('button', { name: 'Descarregar PDF' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('O Microsoft Edge não está instalado neste servidor.')
    expect(descarregado).toBeNull()
  })

  it('com a ficha do servidor lê o menu por ela, no papel pedido e sem a barra', async () => {
    window.history.pushState({}, '', '/menu/imprimir/5?papel=A5&ficha=abc%2B1')
    const { pedidos } = servidorFalso({ 'GET /api/menus/5/gerado-pdf': { ...menu, nome: 'Almoço PDF' } })
    render(<PaginaMenu />)
    // Impresso, o menu vem em páginas do tamanho da folha.
    await waitFor(() => expect(document.querySelector('.folha-menu')).toHaveTextContent('Frango grelhado'))
    expect(pedidos[0].url).toBe('/api/menus/5/gerado-pdf?ficha=abc%2B1')
    expect(screen.queryByRole('button', { name: 'Descarregar PDF' })).not.toBeInTheDocument()
    expect(document.querySelector('style')?.textContent).toContain('size: A5')
  })
})
