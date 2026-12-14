import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { Inventarios } from './Inventarios'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Armazem, Artigo, Inventario, InventarioLinha } from '../../types/api'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ utilizador: { id: 1 }, tem: () => true }) }))

const armazens: Armazem[] = [{ id: 1, nome: 'Principal', principal: true, activo: true }]
const farinha = { id: 7, codigo: 'A007', nome: 'Farinha', unidade: 'kg', activo: true, porArmazem: [{ armazemId: 1, quantidade: 12 }] } as unknown as Artigo
const linhaFarinha: InventarioLinha = { id: 70, artigoId: 7, codigo: 'A007', artigo: 'Farinha', unidade: 'kg', quantidadeSistema: 12, quantidadeContada: 10.5, diferenca: -1.5 }
const inventario = (linhas: InventarioLinha[], rowVersion: string): Inventario => ({
  id: 3, armazemId: 1, armazem: 'Principal', estado: 'Aberto', criadoEmUtc: '2026-12-14T08:00:00Z', criadoPor: 'Gerente',
  confirmadoEmUtc: null, confirmadoPor: null, observacoes: null, linhas, rowVersion,
})

describe('inventário em branco', () => {
  afterEach(() => cleanup())

  it('abre a lista vazia e acrescenta, recusa repetido e retira artigos', async () => {
    let actual = inventario([], 'AAE=')
    const { pedidos } = servidorFalso({
      'GET /api/stock/inventarios': [],
      'POST /api/stock/inventarios': () => actual,
      'GET /api/stock/inventarios/3': () => actual,
      'GET /api/stock/artigos': { itens: [farinha], total: 1, pagina: 1, tamanho: 8 },
      'POST /api/stock/inventarios/3/linhas': () => (actual = inventario([linhaFarinha], 'AAI=')),
      'POST /api/stock/inventarios/3/linhas/70/retirar': () => (actual = inventario([], 'AAM=')),
    })
    desenhar(<AvisosProvider><Inventarios armazens={armazens} /></AvisosProvider>)

    fireEvent.click(await screen.findByRole('button', { name: /Novo inventário/ }))
    expect(screen.getByText(/A lista começa vazia/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: /Abrir inventário/ }))
    expect(await screen.findByText('A lista está vazia. Procure um artigo acima para o acrescentar.')).toBeInTheDocument()
    expect(pedidos.find((p) => p.metodo === 'POST' && p.url.endsWith('/api/stock/inventarios'))!.corpo).toEqual({ armazemId: 1, observacoes: null, zerar: false, vazio: true })
    expect(screen.getByRole('button', { name: /Confirmar e acertar stock/ })).toBeDisabled()

    // Procurar, escolher, escrever a quantidade e Enter.
    fireEvent.change(screen.getByLabelText('Acrescentar artigo'), { target: { value: 'fari' } })
    fireEvent.click(await screen.findByRole('button', { name: /Farinha/ }))
    const quantidade = screen.getByLabelText('Contado (kg)')
    fireEvent.change(quantidade, { target: { value: '10.5' } })
    fireEvent.keyDown(quantidade, { key: 'Enter' })
    expect(await screen.findByLabelText('Contado Farinha')).toHaveValue(10.5)
    expect(pedidos.find((p) => p.url.endsWith('/inventarios/3/linhas'))!.corpo).toEqual({ artigoId: 7, quantidadeContada: 10.5, rowVersion: 'AAE=' })
    expect(screen.getByLabelText('Acrescentar artigo')).toHaveValue('')

    // O mesmo artigo outra vez: não vai ao servidor e leva à linha dele.
    fireEvent.change(screen.getByLabelText('Acrescentar artigo'), { target: { value: 'fari' } })
    fireEvent.click(await screen.findByRole('button', { name: /Farinha.*A007/ }))
    fireEvent.change(screen.getByLabelText('Contado (kg)'), { target: { value: '1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Acrescentar' }))
    expect(await screen.findByText(/já está na lista/)).toBeInTheDocument()
    expect(pedidos.filter((p) => p.url.endsWith('/inventarios/3/linhas'))).toHaveLength(1)

    // Retirar da lista, com confirmação.
    fireEvent.click(screen.getByRole('button', { name: 'Retirar Farinha' }))
    const dialogo = screen.getAllByRole('dialog').at(-1)!
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Retirar' }))
    expect(await screen.findByText('A lista está vazia. Procure um artigo acima para o acrescentar.')).toBeInTheDocument()
    expect(pedidos.find((p) => p.url.endsWith('/linhas/70/retirar'))!.corpo).toEqual({ rowVersion: 'AAI=' })
  })
})
