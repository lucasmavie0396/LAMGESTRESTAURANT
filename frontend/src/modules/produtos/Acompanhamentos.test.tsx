import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { Acompanhamentos } from './Acompanhamentos'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Categoria, GrupoAcompanhamentos } from '../../types/api'

const categoria = (id: number, nome: string, pai: string | null): Categoria => ({
  id, nome, descricao: null, categoriaPaiId: pai ? 1 : null, categoriaPaiNome: pai, estacaoPreparacaoId: null, estacaoPreparacaoNome: null,
  cor: null, ordem: 0, activo: true, numeroProdutosActivos: 3, impressoraId: null, impressoraNome: null,
})
const grupo: GrupoAcompanhamentos = {
  id: 4, nome: 'Acompanhamento', minimo: 1, maximo: 1, activo: true,
  opcoes: [{ id: 1, nome: 'Arroz', linhas: [] }, { id: 2, nome: 'Batata', linhas: [] }],
  produtos: [{ id: 9, nome: 'Matapa' }],
  categorias: [{ id: 1, nome: 'Grelhados', pratos: 12 }],
  excepcoes: [{ id: 7, nome: 'Sopa do dia' }],
}

describe('acompanhamentos por categoria', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('mostra as categorias do grupo e grava categorias e excepções', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/acompanhamentos': [grupo],
      'GET /api/stock/artigos': { itens: [], total: 0, pagina: 1, tamanho: 200 },
      'GET /api/stock/unidades': [],
      'GET /api/stock/armazens': [],
      'GET /api/categorias': [categoria(1, 'Grelhados', null), categoria(2, 'Peixe', 'Grelhados'), categoria(3, 'Bebidas', null)],
      'PUT /api/acompanhamentos/4': grupo,
    })
    desenhar(<AvisosProvider><Acompanhamentos podeGerir /></AvisosProvider>)
    expect(await screen.findByText('Categorias: Grelhados (12 pratos) · Pratos: Matapa · Excepto: Sopa do dia')).toBeInTheDocument()

    const editar = screen.getByRole('button', { name: 'Editar Acompanhamento' })
    await waitFor(() => expect(editar).toBeEnabled())
    fireEvent.click(editar)
    const janela = await screen.findByRole('dialog')
    expect(within(janela).getByText('Sopa do dia')).toBeInTheDocument()
    const acrescentar = within(janela).getByRole('combobox', { name: 'Acrescentar categoria' })
    await waitFor(() => expect(within(acrescentar).getByRole('option', { name: 'Grelhados › Peixe' })).toBeInTheDocument())
    expect(within(acrescentar).queryByRole('option', { name: 'Grelhados' })).not.toBeInTheDocument()
    fireEvent.change(acrescentar, { target: { value: '3' } })
    expect(within(janela).getByText('Bebidas')).toBeInTheDocument()
    fireEvent.click(within(janela).getByRole('button', { name: /Guardar/ }))
    await waitFor(() => expect(pedidos.find((p) => p.metodo === 'PUT')).toBeDefined())
    expect(pedidos.find((p) => p.metodo === 'PUT')!.corpo).toMatchObject({ produtoIds: [9], categoriaIds: [1, 3], excepcaoIds: [7] })
  })

  it('sem categorias não mostra nem envia excepções', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/acompanhamentos': [grupo],
      'GET /api/stock/artigos': { itens: [], total: 0, pagina: 1, tamanho: 200 },
      'GET /api/stock/unidades': [],
      'GET /api/stock/armazens': [],
      'GET /api/categorias': [categoria(1, 'Grelhados', null)],
      'PUT /api/acompanhamentos/4': grupo,
    })
    desenhar(<AvisosProvider><Acompanhamentos podeGerir /></AvisosProvider>)
    const editar = await screen.findByRole('button', { name: 'Editar Acompanhamento' })
    await waitFor(() => expect(editar).toBeEnabled())
    fireEvent.click(editar)
    const janela = await screen.findByRole('dialog')
    fireEvent.click(within(janela).getByRole('button', { name: 'Retirar Grelhados' }))
    expect(within(janela).queryByText('Excepto estes pratos (das categorias escolhidas)')).not.toBeInTheDocument()
    fireEvent.click(within(janela).getByRole('button', { name: /Guardar/ }))
    await waitFor(() => expect(pedidos.find((p) => p.metodo === 'PUT')).toBeDefined())
    expect(pedidos.find((p) => p.metodo === 'PUT')!.corpo).toMatchObject({ categoriaIds: [], excepcaoIds: [] })
  })
})
