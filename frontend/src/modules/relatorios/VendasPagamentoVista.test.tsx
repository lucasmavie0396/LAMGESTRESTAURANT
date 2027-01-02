import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { RelatorioVendasPagamento } from '../../types/api'
import { VendasPagamentoVista } from './VendasPagamentoVista'

const relatorio: RelatorioVendasPagamento = {
  desde: '2026-12-21', ate: '2026-12-22', pagamentos: 60, total: 2000, media: 33.33, semEntrada: 500, filtrado: false, totalGeral: 2000,
  tipos: [
    { id: 1, nome: 'Dinheiro', semEntrada: false, pagamentos: 40, total: 1500, media: 37.5, dias: [{ dia: '2026-12-21', total: 900, pedidos: 20 }, { dia: '2026-12-22', total: 600, pedidos: 20 }], postos: [{ rotulo: 'Bar', valor: 1500, quantidade: 40 }] },
    { id: 9, nome: 'Factura a crédito', semEntrada: true, pagamentos: 20, total: 500, media: 25, dias: [{ dia: '2026-12-22', total: 500, pedidos: 20 }], postos: [{ rotulo: 'Sala', valor: 500, quantidade: 20 }] },
  ],
  opcoes: [{ id: 1, nome: 'Dinheiro', escolhido: false }, { id: 3, nome: 'M-Pesa', escolhido: false }, { id: 9, nome: 'Factura a crédito', escolhido: false }],
  lista: { itens: [{ id: 5, pedidoId: 7, pedido: 'PED-2026-000007', dataUtc: '2026-12-22T10:00:00Z', posto: 'Bar', tipo: 'Dinheiro', referencia: null, valor: 120 }], total: 60, numeroPagina: 1, tamanhoPagina: 50 } as RelatorioVendasPagamento['lista'],
}
const quadro = async (nome: string) => within((await screen.findByRole('heading', { name: nome })).closest('section')!)

describe('vendas por tipo de pagamento', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('compara os tipos, cruza com os dias e os postos e separa o que não é dinheiro novo', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/vendas-pagamento': relatorio })
    const aoEscolher = vi.fn()
    desenhar(<VendasPagamentoVista desde="2026-12-21" ate="2026-12-22" escolhidos={null} aoEscolher={aoEscolher} />)
    const tipos = await quadro('Vendas por tipo de pagamento')
    expect(tipos.getByText('Dinheiro').closest('tr')).toHaveTextContent('75%')
    expect(tipos.getByText('não é dinheiro novo').closest('tr')).toHaveTextContent('Factura a crédito')
    expect(screen.getByText('Sem dinheiro novo')).toBeInTheDocument()
    // No primeiro dia não houve crédito.
    expect((await quadro('Por dia')).getAllByRole('row')[1]).toHaveTextContent(/900,00.*—.*900,00/)
    expect((await quadro('Por posto')).getByText('Sala').closest('tr')).toHaveTextContent(/—.*500,00/)
    expect((await quadro('Pagamentos, um a um')).getByText('PED-2026-000007')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'M-Pesa' }))
    expect(aoEscolher).toHaveBeenLastCalledWith('3')
    fireEvent.click(screen.getByRole('button', { name: /seguinte/i }))
    await waitFor(() => expect(pedidos.at(-1)!.url).toContain('pagina=2'))
  })

  it('só os escolhidos, num só dia: diz que é parcial e não repete o quadro por dia', async () => {
    servidorFalso({ 'GET /api/relatorios/vendas-pagamento': { ...relatorio, tipos: [relatorio.tipos[0]], total: 1500, filtrado: true } })
    desenhar(<VendasPagamentoVista desde="2026-12-21" ate="2026-12-21" escolhidos="1" aoEscolher={() => {}} />)
    await quadro('Vendas por tipo de pagamento (1 de 3)')
    expect(screen.getByText(/Os tipos escolhidos são 75% de tudo o que foi pago/)).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Por dia' })).not.toBeInTheDocument()
  })
})
