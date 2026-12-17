import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { Categorias } from './Categorias'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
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

describe('categorias: apagar', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })
  const bebidas = { ...categoria(1, 'Bebidas', []), numeroProdutosActivos: 0, numeroProdutos: 0 }
  const cervejas = { ...categoria(2, 'Cervejas', [], 1), categoriaPaiNome: 'Bebidas', numeroProdutosActivos: 3, numeroProdutos: 3 }
  const pratos = { ...categoria(3, 'Pratos', []), numeroProdutos: 5 }
  const montar = () => {
    const servidor = servidorFalso({
      'GET /api/categorias': [bebidas, cervejas, pratos],
      'GET /api/catalogo/estacoes': [],
      'GET /api/catalogo/impressoras': [],
      'GET /api/terminais': [],
      'DELETE /api/categorias/2': new RespostaHttp(204),
    })
    desenhar(<AvisosProvider><Categorias podeGerir /></AvisosProvider>)
    return servidor
  }

  it('a categoria com subcategorias pede para as apagar primeiro', async () => {
    montar()
    const apagar = await screen.findByRole('button', { name: 'Apagar Bebidas' })
    await waitFor(() => expect(apagar).toBeEnabled())
    fireEvent.click(apagar)
    expect(await screen.findByText(/tem subcategorias \(Cervejas\): apague-as primeiro/)).toBeInTheDocument()
  })

  it('a subcategoria com produtos só se apaga depois de escolher para onde passam', async () => {
    const { pedidos } = montar()
    const apagar = await screen.findByRole('button', { name: 'Apagar Cervejas' })
    await waitFor(() => expect(apagar).toBeEnabled())
    fireEvent.click(apagar)
    const janela = await screen.findByRole('dialog')
    fireEvent.click(within(janela).getByRole('button', { name: 'Apagar' }))
    expect(await within(janela).findByText('Escolha para que categoria passam os produtos.')).toBeInTheDocument()
    expect(pedidos.some((p) => p.metodo === 'DELETE')).toBe(false)

    const destino = within(janela).getByLabelText('Os 3 produto(s) desta categoria passam para')
    expect(within(destino).queryByRole('option', { name: 'Bebidas › Cervejas' })).not.toBeInTheDocument()
    fireEvent.change(destino, { target: { value: '3' } })
    fireEvent.click(within(janela).getByRole('button', { name: 'Apagar' }))
    await waitFor(() => expect(pedidos.find((p) => p.metodo === 'DELETE')?.url).toContain('/api/categorias/2?moverPara=3'))
  })
})
