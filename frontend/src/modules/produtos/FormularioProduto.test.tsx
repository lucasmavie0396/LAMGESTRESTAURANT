import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { FormularioProduto } from './FormularioProduto'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Categoria, TaxaImposto } from '../../types/api'

const categorias = [
  { id: 1, nome: 'Pratos', categoriaPaiId: null, activo: true },
  { id: 2, nome: 'Bebidas', categoriaPaiId: null, activo: true },
] as unknown as Categoria[]
const taxas = [{ id: 5, nome: 'IVA 16%', percentagem: 16, activo: true }] as unknown as TaxaImposto[]

describe('ficha do produto', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('ao criar um produto, a ficha fica aberta com a categoria, o tipo e o imposto, e limpa o que é de cada produto', async () => {
    let codigo = 0
    const { pedidos } = servidorFalso({
      'GET /api/catalogo/impressoras': [],
      'GET /api/stock/unidades': [{ id: 3, codigo: 'un', nome: 'Unidade', dimensao: 'Unidade', factorParaBase: 1, activo: true, padrao: true }],
      'GET /api/stock/armazens': [],
      'GET /api/tabelas-preco': [],
      'GET /api/produtos/sugerir-codigo': () => ({ codigo: `P${++codigo}` }),
      'POST /api/produtos': { id: 10 },
    })
    const aoGuardar = vi.fn()
    const aoCriar = vi.fn()
    desenhar(
      <AvisosProvider>
        <FormularioProduto categorias={categorias} taxas={taxas} podeAlterarPreco podeLancarStock={false}
          aoFechar={() => undefined} aoGuardar={aoGuardar} aoCriar={aoCriar} />
      </AvisosProvider>,
    )
    const ficha = screen.getByRole('dialog')
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Código interno')).toHaveValue('P1'))
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Unidade')).toHaveValue('3'))
    fireEvent.change(within(ficha).getByLabelText('Nome'), { target: { value: 'Coca-Cola' } })
    fireEvent.change(within(ficha).getByLabelText('Categoria'), { target: { value: '2' } })
    fireEvent.change(within(ficha).getByLabelText('Tipo'), { target: { value: 'Bar' } })
    fireEvent.change(within(ficha).getByLabelText('Imposto'), { target: { value: '5' } })
    fireEvent.change(within(ficha).getByLabelText(/Preço de venda/), { target: { value: '80' } })
    fireEvent.click(within(ficha).getByRole('button', { name: 'Guardar' }))

    await vi.waitFor(() => expect(aoCriar).toHaveBeenCalledTimes(1))
    expect(aoGuardar).not.toHaveBeenCalled()
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toMatchObject({ nome: 'Coca-Cola', categoriaId: 2, tipo: 'Bar', taxaImpostoId: 5, precoVenda: 80 })

    // A ficha continua aberta: mantém as escolhas, limpa o nome e o preço e sugere outro código.
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(within(ficha).getByLabelText('Nome')).toHaveValue('')
    expect(within(ficha).getByLabelText('Categoria')).toHaveValue('2')
    expect(within(ficha).getByLabelText('Tipo')).toHaveValue('Bar')
    expect(within(ficha).getByLabelText('Imposto')).toHaveValue('5')
    expect(within(ficha).getByLabelText('Unidade')).toHaveValue('3')
    expect(within(ficha).getByLabelText(/Preço de venda/)).toHaveValue(0)
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Código interno')).toHaveValue('P2'))
    // «Cancelar» passa a «Fechar» (o produto já criado fica gravado).
    expect(within(ficha).queryByRole('button', { name: 'Cancelar' })).not.toBeInTheDocument()
    expect(within(ficha).getAllByRole('button', { name: 'Fechar' }).length).toBe(2)
  })
})
