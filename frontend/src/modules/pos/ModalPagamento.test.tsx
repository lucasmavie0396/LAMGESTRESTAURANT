import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { ModalPagamento } from './ModalPagamento'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
import type { MetodoPagamento, Pedido } from '../../types/api'

const metodos = [
  { id: 1, nome: 'Numerário', codigo: 'NUMERARIO', activo: true, permiteTroco: true, exigeReferencia: false },
  { id: 2, nome: 'M-Pesa', codigo: 'MPESA', activo: true, permiteTroco: false, exigeReferencia: true },
] as unknown as MetodoPagamento[]

const pedido = {
  id: 7, numero: 'P-0007', total: 450.5, totalPago: 0, emDivida: 450.5, clienteId: null, clienteNome: null,
} as unknown as Pedido

// Separadores de milhares do Intl (espaço inseparável U+00A0 ou fino U+202F) passam a espaço normal.
const ESPACOS = new RegExp('[\u00a0\u202f]', 'g')
const normalizar = (s: string | null) => (s ?? '').replace(ESPACOS, ' ')

describe('pagamento no POS', () => {
  beforeEach(() => {
    localStorage.setItem('lamgest.terminalId', '3')
  })
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    localStorage.clear()
  })

  function servidor(pagamento: (corpo: unknown, chave: string) => unknown = () => ({ ...pedido, totalPago: 450.5, emDivida: 0, estado: 'Pago' })) {
    return servidorFalso({
      'GET /api/caixa/terminais/3/sessao-aberta': { id: 11, terminal: 'Caixa 1' },
      'GET /api/caixa/metodos-pagamento': metodos,
      'POST /api/pedidos/7/pagamentos/multiplos': (p: { corpo: unknown; cabecalhos: Record<string, string> }) => pagamento(p.corpo, p.cabecalhos['Idempotency-Key']),
    })
  }

  it('numerário com troco: mostra o troco e envia o valor recebido com a chave de idempotência', async () => {
    const { pedidos } = servidor()
    const aoPagar = vi.fn()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={aoPagar} aoFechar={() => {}} />)

    const recebido = await screen.findByLabelText('Valor recebido (MT)')
    fireEvent.change(recebido, { target: { value: '500' } })
    expect(normalizar(screen.getByText(/^Troco:/).textContent)).toBe('Troco: 49,50 MT')

    const confirmar = screen.getByRole('button', { name: /Confirmar/ })
    await waitFor(() => expect(confirmar).toBeEnabled()) // depois de confirmar a ligação ao servidor
    fireEvent.click(confirmar)
    await waitFor(() => expect(aoPagar).toHaveBeenCalledOnce())

    const envio = pedidos.find((p) => p.metodo === 'POST')!
    expect(envio.corpo).toEqual({
      sessaoCaixaId: 11,
      linhas: [{ metodoPagamentoId: 1, valor: 450.5, valorRecebido: 500, referencia: null, gorjeta: 0 }],
      reciboNoDispositivo: false,
      clienteId: null,
    })
    expect(envio.cabecalhos['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('M-Pesa exige a referência e recebido inferior ao valor bloqueia a confirmação', async () => {
    servidor()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} />)
    const recebido = await screen.findByLabelText('Valor recebido (MT)')
    fireEvent.change(recebido, { target: { value: '400' } })
    expect(screen.getByText('O valor recebido é inferior ao valor a pagar.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Confirmar/ })).toBeDisabled()

    fireEvent.click(screen.getByRole('button', { name: 'M-Pesa' }))
    expect(screen.getByText('Indique a referência M-Pesa.')).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Referência da transacção'), { target: { value: 'ABC123' } })
    await waitFor(() => expect(screen.getByRole('button', { name: /Confirmar/ })).toBeEnabled())
  })

  it('gorjetas ligadas: pergunta se o troco é gorjeta e só confirma depois de responder', async () => {
    const { pedidos } = servidor()
    const aoMudarRecebido = vi.fn()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} gorjetas aoMudarRecebido={aoMudarRecebido} />)
    fireEvent.change(await screen.findByLabelText('Valor recebido (MT)'), { target: { value: '500' } })
    expect(normalizar(screen.getByText(/é gorjeta\?$/).textContent)).toBe('O troco de 49,50 MT é gorjeta?')
    const confirmar = screen.getByRole('button', { name: /Confirmar/ })
    expect(confirmar).toBeDisabled()

    // «Sim, todo»: sem troco a devolver.
    fireEvent.click(screen.getByRole('button', { name: 'Sim, todo' }))
    expect(normalizar(screen.getByText(/^Gorjeta:/).textContent)).toBe('Gorjeta: 49,50 MT')
    expect(screen.queryByText(/^Troco:|^Devolver ao cliente:/)).not.toBeInTheDocument()

    // «Só uma parte»: 20 de gorjeta, 29,50 a devolver; mais do que o troco não deixa confirmar.
    fireEvent.click(screen.getByRole('button', { name: 'Só uma parte' }))
    const valor = screen.getByLabelText('Valor da gorjeta (MT)')
    fireEvent.change(valor, { target: { value: '60' } })
    expect(normalizar(screen.getByText(/^Escreva a gorjeta/).textContent)).toBe('Escreva a gorjeta: mais de 0 e até 49,50 MT.')
    expect(confirmar).toBeDisabled()
    fireEvent.change(valor, { target: { value: '20' } })
    expect(normalizar(screen.getByText(/^Devolver ao cliente:/).textContent)).toBe('Devolver ao cliente: 29,50 MT')
    await waitFor(() => expect(aoMudarRecebido).toHaveBeenLastCalledWith(500, 20)) // o visor desconta a gorjeta do troco

    await waitFor(() => expect(confirmar).toBeEnabled())
    fireEvent.click(confirmar)
    await waitFor(() => expect(pedidos.some((p) => p.metodo === 'POST')).toBe(true))
    expect((pedidos.find((p) => p.metodo === 'POST')!.corpo as { linhas: unknown[] }).linhas)
      .toEqual([{ metodoPagamentoId: 1, valor: 450.5, valorRecebido: 500, referencia: null, gorjeta: 20 }])
  })

  it('gorjetas ligadas: no M-Pesa a gorjeta soma-se ao valor cobrado', async () => {
    const { pedidos } = servidor()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} gorjetas />)
    fireEvent.click(await screen.findByRole('button', { name: 'M-Pesa' }))
    fireEvent.change(screen.getByLabelText('Referência da transacção'), { target: { value: 'ABC123' } })
    fireEvent.change(screen.getByLabelText('Gorjeta (MT, opcional)'), { target: { value: '50' } })
    expect(normalizar(screen.getByText(/^A cobrar:/).textContent)).toBe('A cobrar: 500,50 MT (conta 450,50 MT + gorjeta 50,00 MT)')
    const confirmar = screen.getByRole('button', { name: /Confirmar/ })
    await waitFor(() => expect(confirmar).toBeEnabled())
    fireEvent.click(confirmar)
    await waitFor(() => expect(pedidos.some((p) => p.metodo === 'POST')).toBe(true))
    expect((pedidos.find((p) => p.metodo === 'POST')!.corpo as { linhas: unknown[] }).linhas)
      .toEqual([{ metodoPagamentoId: 2, valor: 450.5, valorRecebido: 500.5, referencia: 'ABC123', gorjeta: 50 }])
  })

  it('pagamento dividido em dois métodos não pode exceder o saldo em dívida', async () => {
    servidor()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} />)
    const valor = await screen.findByLabelText('Valor (MT)')
    fireEvent.change(valor, { target: { value: '300' } })
    fireEvent.click(screen.getByRole('button', { name: /Juntar outro método/ }))
    // A segunda linha propõe o que falta (150,50) com o método seguinte.
    const valores = screen.getAllByLabelText('Valor (MT)')
    expect(valores[1]).toHaveValue(150.5)
    fireEvent.change(valores[1], { target: { value: '200' } })
    fireEvent.change(screen.getByLabelText('Referência da transacção'), { target: { value: 'MP-1' } })
    expect(normalizar(screen.getByText(/excede o saldo em dívida/).textContent)).toContain('500,00 MT')
  })

  it('erro de rede mantém a mesma chave: repetir não duplica o pagamento', async () => {
    const chaves: string[] = []
    let tentativa = 0
    servidor((_, chave) => {
      chaves.push(chave)
      if (++tentativa === 1) return new RespostaHttp(500, { title: 'Erro', detail: 'Falha momentânea.' })
      return { ...pedido, totalPago: 450.5, emDivida: 0, estado: 'Pago' }
    })
    const aoPagar = vi.fn()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={aoPagar} aoFechar={() => {}} />)
    const confirmar = await screen.findByRole('button', { name: /Confirmar/ })
    await waitFor(() => expect(confirmar).toBeEnabled())
    fireEvent.click(confirmar)
    expect(await screen.findByText('Falha momentânea.')).toBeInTheDocument()
    fireEvent.click(confirmar)
    await waitFor(() => expect(aoPagar).toHaveBeenCalledOnce())
    expect(chaves).toHaveLength(2)
    expect(chaves[1]).toBe(chaves[0])
  })

  it('sem sessão de caixa aberta no terminal, avisa e não deixa confirmar', async () => {
    servidorFalso({
      'GET /api/caixa/terminais/3/sessao-aberta': new RespostaHttp(204),
      'GET /api/caixa/metodos-pagamento': metodos,
    })
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} />)
    expect(await screen.findByText('Caixa não aberto')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Confirmar/ })).toBeDisabled()
  })

  it('dividir em partes iguais: valor de cada parte, a última com os cêntimos, e uma parte a menos depois de pagar', async () => {
    const conta = { ...pedido, total: 1000, emDivida: 1000, numeroPessoas: 3, estado: 'Aberto' } as unknown as Pedido
    const { pedidos } = servidor(() => ({ ...conta, totalPago: 333.33, emDivida: 666.67 }))
    const aoPagar = vi.fn()
    desenhar(<ModalPagamento pedido={conta} aoPagar={aoPagar} aoFechar={() => {}} />)

    expect(await screen.findByTestId('partes')).toHaveTextContent('3')
    expect(normalizar(screen.getByTestId('valor-parte').textContent)).toBe('3 × 333,33 MT (a última 333,34 MT)')
    fireEvent.click(screen.getByRole('button', { name: 'Pagar uma parte' }))
    expect(screen.getByLabelText('Valor (MT)')).toHaveValue(333.33)

    const confirmar = screen.getByRole('button', { name: /Confirmar/ })
    await waitFor(() => expect(confirmar).toBeEnabled())
    fireEvent.click(confirmar)
    await waitFor(() => expect(aoPagar).toHaveBeenCalledOnce())
    expect((pedidos.find((x) => x.metodo === 'POST')!.corpo as { linhas: { valor: number }[] }).linhas[0].valor).toBe(333.33)

    // Na vez seguinte (mesmo posto) faltam 2 partes do que ficou em dívida.
    cleanup()
    desenhar(<ModalPagamento pedido={{ ...conta, totalPago: 333.33, emDivida: 666.67 }} aoPagar={() => {}} aoFechar={() => {}} />)
    expect(await screen.findByTestId('partes')).toHaveTextContent('2')
    expect(normalizar(screen.getByTestId('valor-parte').textContent)).toBe('2 × 333,33 MT (a última 333,34 MT)')
    fireEvent.click(screen.getByRole('button', { name: 'Menos uma parte' }))
    expect(normalizar(screen.getByTestId('valor-parte').textContent)).toBe('666,67 MT')
    sessionStorage.clear()
  })

  it('sinal de reserva: só aparece quando há sinais por usar, limita ao saldo e envia a reserva', async () => {
    const reserva = { id: 5, nomeCliente: 'Ana', evento: 'Casamento', ambito: 'Zona', local: 'Esplanada', inicioUtc: '2026-12-24T17:00:00Z', saldo: 300, mesaId: null }
    const comSinal = [...metodos, { id: 9, nome: 'Sinal de reserva', codigo: 'SINAL_RESERVA', activo: true, permiteTroco: false, exigeReferencia: false }]
    let sinais: unknown[] = []
    const { pedidos } = servidorFalso({
      'GET /api/caixa/terminais/3/sessao-aberta': { id: 11, terminal: 'Caixa 1' },
      'GET /api/caixa/metodos-pagamento': comSinal,
      'GET /api/sinais-reservas': () => sinais,
      'POST /api/pedidos/7/pagamentos/multiplos': { ...pedido, totalPago: 300, emDivida: 150.5, estado: 'Aberto' },
    })
    desenhar(<ModalPagamento pedido={pedido} aoPagar={() => {}} aoFechar={() => {}} gorjetas />)
    await screen.findByRole('button', { name: 'M-Pesa' })
    expect(screen.queryByRole('button', { name: 'Sinal de reserva' })).not.toBeInTheDocument()

    cleanup()
    sinais = [reserva, { ...reserva, id: 6, nomeCliente: 'Rui', saldo: 50 }]
    const aoPagar = vi.fn()
    desenhar(<ModalPagamento pedido={pedido} aoPagar={aoPagar} aoFechar={() => {}} gorjetas />)
    fireEvent.click(await screen.findByRole('button', { name: 'Sinal de reserva' }))
    expect(screen.getByText('Escolha a reserva do sinal.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Gorjeta (MT, opcional)')).not.toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Reserva'), { target: { value: '5' } })
    expect(screen.getByLabelText('Valor (MT)')).toHaveValue(300) // o que há no sinal
    fireEvent.change(screen.getByLabelText('Valor (MT)'), { target: { value: '301' } })
    expect(screen.getByRole('button', { name: /Confirmar/ })).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Valor (MT)'), { target: { value: '300' } })
    await waitFor(() => expect(screen.getByRole('button', { name: /Confirmar/ })).toBeEnabled())
    fireEvent.click(screen.getByRole('button', { name: /Confirmar/ }))
    await waitFor(() => expect(aoPagar).toHaveBeenCalledOnce())
    expect((pedidos.find((x) => x.metodo === 'POST')!.corpo as { linhas: unknown[] }).linhas).toEqual([{ metodoPagamentoId: 9, valor: 300, valorRecebido: 300, referencia: '5', gorjeta: 0 }])
  })
})
