import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { DialogoEstorno } from './DialogoEstorno'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import { guardarTerminalLocal } from '../../utils/terminalLocal'
import type { Pedido } from '../../types/api'

const item = (id: number, nomeProduto: string, quantidade: number, total: number) => ({ id, produtoId: id, nomeProduto, quantidade, total, unidade: 'un', cancelado: false })
const pedido = {
  id: 9, numero: 'P-0009', tipo: 'Mesa', estado: 'Pago', reciboNumero: 'VD-2026-000001', subtotal: 1000, desconto: 100, total: 900, totalPago: 900, rowVersion: 'AAA=',
  itens: [item(21, 'Frango', 2, 800), item(22, 'Sumo', 2, 200)], pagamentos: [{ id: 1, metodo: 'Dinheiro', valor: 900, estado: 'Valido' }],
} as unknown as Pedido
const rotas = {
  'GET /api/caixa/terminais/3/sessao-aberta': { id: 7, terminal: 'Caixa 1' },
  'GET /api/caixa/metodos-pagamento': [{ id: 1, codigo: 'DINHEIRO', nome: 'Dinheiro', activo: true }],
}
const texto = (e: HTMLElement) => e.textContent!.replace(/[\u00a0\u202f]/g, ' ').trim()

beforeEach(() => guardarTerminalLocal(3))
afterEach(() => { cleanup(); guardarTerminalLocal(null) })

describe('estornar', () => {
  it('só alguns produtos: envia a escolha, com chave de idempotência, e diz o valor da nota de crédito', async () => {
    const resposta = { pedido: { ...pedido, total: 540 }, devolucao: 'P-0010', valor: 360, notaCredito: 'NC-2026-000001' }
    const { pedidos } = servidorFalso({ ...rotas, 'POST /api/pedidos/9/devolver': resposta })
    const aoEstornar = vi.fn()
    desenhar(<DialogoEstorno pedido={pedido} aoFechar={() => {}} aoEstornar={aoEstornar} />)
    fireEvent.click(await screen.findByRole('button', { name: /^Só alguns produtos/ }))
    fireEvent.change(screen.getByLabelText('Motivo (obrigatório)'), { target: { value: 'Frango frio' } })
    const devolver = screen.getByRole('button', { name: /^Devolver ≈/ })
    expect(devolver).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Mais Frango' }))
    expect(texto(devolver)).toBe('Devolver ≈ 360,00 MT') // 400 menos 10% de desconto
    fireEvent.click(screen.getByRole('checkbox', { name: /Repor o stock/ }))
    await waitFor(() => expect(devolver).toBeEnabled())
    fireEvent.click(devolver)
    await waitFor(() => expect(aoEstornar).toHaveBeenCalled())
    expect(aoEstornar.mock.calls[0][1].replace(/[\u00a0\u202f]/g, ' ')).toBe('Devolva 360,00 MT ao cliente. Nota de crédito NC-2026-000001.')
    const enviado = pedidos.find((p) => p.metodo === 'POST')!
    expect(enviado.corpo).toEqual({ sessaoCaixaId: 7, metodoPagamentoId: 1, motivo: 'Frango frio', rowVersion: 'AAA=', linhas: [{ itemId: 21, quantidade: 1 }], reporStock: false })
    expect(enviado.cabecalhos['Idempotency-Key']).toBeTruthy()
  })

  it('com tudo escolhido manda estornar o pedido todo, que segue pelo caminho de sempre', async () => {
    const { pedidos } = servidorFalso({ ...rotas, 'POST /api/pedidos/9/estornar': { ...pedido, estado: 'Estornado' } })
    const aoEstornar = vi.fn()
    desenhar(<DialogoEstorno pedido={pedido} aoFechar={() => {}} aoEstornar={aoEstornar} />)
    fireEvent.click(await screen.findByRole('button', { name: /^Só alguns produtos/ }))
    fireEvent.change(screen.getByLabelText('Motivo (obrigatório)'), { target: { value: 'Engano' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Frango' }))
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Sumo' }))
    expect(screen.getByText(/Escolheu todos os produtos/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /^Devolver ≈/ })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: /^O pedido todo/ }))
    const estornar = screen.getByRole('button', { name: /^Estornar 900/ })
    await waitFor(() => expect(estornar).toBeEnabled())
    fireEvent.click(estornar)
    await waitFor(() => expect(aoEstornar).toHaveBeenCalledWith(expect.anything(), 'Pedido P-0009 estornado.'))
    expect(pedidos.filter((p) => p.metodo === 'POST').map((p) => p.url)).toEqual(['/api/pedidos/9/estornar'])
  })
})
