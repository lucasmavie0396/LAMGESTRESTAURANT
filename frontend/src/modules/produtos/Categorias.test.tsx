import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { Categorias } from './Categorias'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Categoria, Terminal } from '../../types/api'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ utilizador: { id: 1 }, tem: () => true }) }))

const categoria = (id: number, nome: string, postos: number[], pai: number | null = null): Categoria => ({
  id, nome, descricao: null, categoriaPaiId: pai, categoriaPaiNome: null, estacaoPreparacaoId: null, estacaoPreparacaoNome: null,
  cor: '#2563EB', ordem: 0, activo: true, numeroProdutosActivos: 1, impressoraId: null, impressoraNome: null, ocultaNoPos: false, postos,
})
const terminais = [
  { id: 1, nome: 'Caixa esplanada', activo: true, numero: 1 },
  { id: 2, nome: 'Bar', activo: true, numero: 2 },
] as unknown as Terminal[]

describe('categorias por posto', () => {
  afterEach(() => cleanup())

  it('mostra os postos da categoria e grava os escolhidos', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/categorias': [categoria(5, 'Garrafeira', [2]), categoria(6, 'Tintos', [], 5)],
      'GET /api/catalogo/estacoes': [],
      'GET /api/catalogo/impressoras': [],
      'GET /api/terminais': terminais,
      'PUT /api/categorias/5': () => categoria(5, 'Garrafeira', [2, 1]),
      'PUT /api/categorias/6': () => categoria(6, 'Tintos', [], 5),
    })
    desenhar(<AvisosProvider><Categorias podeGerir /></AvisosProvider>)

    expect(await screen.findByText('Só em: Bar')).toBeInTheDocument()

    // A principal: marcar mais um posto e gravar.
    fireEvent.click(screen.getByRole('button', { name: 'Editar Garrafeira' }))
    expect(screen.getByRole('checkbox', { name: /Bar/ })).toBeChecked()
    fireEvent.click(screen.getByRole('checkbox', { name: /Caixa esplanada/ }))
    fireEvent.click(screen.getByRole('button', { name: /Guardar/ }))
    await waitFor(() => expect(pedidos.find((p) => p.metodo === 'PUT' && p.url.endsWith('/api/categorias/5'))).toBeDefined())
    expect((pedidos.find((p) => p.metodo === 'PUT' && p.url.endsWith('/api/categorias/5'))!.corpo as { postos: number[] }).postos).toEqual([2, 1])

    // A subcategoria avisa que respeita os postos da principal.
    fireEvent.click(await screen.findByRole('button', { name: 'Editar Tintos' }))
    expect(screen.getByText(/só aparece em Bar: esta subcategoria também fica limitada/)).toBeInTheDocument()
  })
})
