import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { ModalConsumoInterno } from './ModalConsumoInterno'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Pedido } from '../../types/api'

const pedido = { id: 7, numero: 'P-0007', total: 450.5, totalPago: 0, emDivida: 450.5, rowVersion: 'AAA=' } as unknown as Pedido

describe('consumo interno no POS', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('refeição do pessoal exige o funcionário e envia o pedido com a chave de idempotência', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/funcionarios/nomes': [{ id: 3, nome: 'Ana Cozinha' }],
      'POST /api/pedidos/7/consumo-interno': () => ({ ...pedido, estado: 'ConsumoInterno', consumo: { tipo: 'RefeicaoPessoal', funcionario: 'Ana Cozinha' } }),
    })
    const aoRegistar = vi.fn()
    desenhar(<ModalConsumoInterno pedido={pedido} aoFechar={() => {}} aoRegistar={aoRegistar} />)

    const confirmar = screen.getByRole('button', { name: /Fechar como consumo interno/ })
    expect(confirmar).toBeDisabled() // sem tipo escolhido
    fireEvent.click(screen.getByRole('button', { name: /Refeição do pessoal/ }))
    expect(confirmar).toBeDisabled() // falta o funcionário
    await screen.findByRole('option', { name: 'Ana Cozinha' })
    fireEvent.change(screen.getByLabelText('Funcionário'), { target: { value: '3' } })
    await waitFor(() => expect(confirmar).toBeEnabled())
    fireEvent.click(confirmar)
    await waitFor(() => expect(aoRegistar).toHaveBeenCalledOnce())

    const envio = pedidos.find((p) => p.metodo === 'POST')!
    expect(envio.corpo).toEqual({ tipo: 'RefeicaoPessoal', funcionarioId: 3, beneficiario: null, motivo: null, rowVersion: 'AAA=' })
    expect(envio.cabecalhos['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('oferta a cliente só confirma com o motivo', async () => {
    servidorFalso({ 'GET /api/funcionarios/nomes': [] })
    desenhar(<ModalConsumoInterno pedido={pedido} aoFechar={() => {}} aoRegistar={() => {}} />)
    fireEvent.click(screen.getByRole('button', { name: /Oferta a cliente/ }))
    const confirmar = screen.getByRole('button', { name: /Fechar como consumo interno/ })
    expect(confirmar).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Motivo'), { target: { value: 'Aniversário' } })
    await waitFor(() => expect(confirmar).toBeEnabled())
  })
})
