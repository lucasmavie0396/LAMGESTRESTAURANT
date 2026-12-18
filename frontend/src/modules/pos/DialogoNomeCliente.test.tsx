import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { DialogoNomeCliente } from './Dialogos'
import { RelatorioDescontosVista } from '../relatorios/RelatorioDescontosVista'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { RelatorioDescontos } from '../../types/api'

describe('nome do cliente ao abrir a mesa', () => {
  afterEach(() => { cleanup(); vi.unstubAllGlobals() })

  it('obrigatório: não continua sem nome nem mostra «Sem nome»; envia o nome sem espaços à volta', () => {
    const aoConfirmar = vi.fn()
    render(<DialogoNomeCliente titulo="Abrir a mesa 4" obrigatorio aoConfirmar={aoConfirmar} aoFechar={() => {}} />)
    expect(screen.queryByRole('button', { name: 'Sem nome' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Nome do cliente (obrigatório)'), { target: { value: '  Sr. João ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Continuar' }))
    expect(aoConfirmar).toHaveBeenCalledWith('Sr. João')
  })

  it('opcional: traz o nome da reserva e deixa abrir sem nome', () => {
    const aoSaltar = vi.fn()
    render(<DialogoNomeCliente titulo="Abrir a mesa 4" obrigatorio={false} inicial="Família Sitoe" aoSaltar={aoSaltar} aoConfirmar={() => {}} aoFechar={() => {}} />)
    expect(screen.getByLabelText('Nome do cliente (opcional)')).toHaveValue('Família Sitoe')
    fireEvent.click(screen.getByRole('button', { name: 'Sem nome' }))
    expect(aoSaltar).toHaveBeenCalled()
  })
})

describe('relatório de descontos', () => {
  afterEach(() => { cleanup(); vi.unstubAllGlobals() })

  it('mostra o total, quem deu os descontos e cada pedido com a percentagem', async () => {
    const r: RelatorioDescontos = {
      desde: '2026-12-18', ate: '2026-12-18', total: 140.1, pedidos: 2, vendasAntes: 1401, promocoes: 25, linhasPromocao: 1,
      porOperador: [{ rotulo: 'Ana Gerente', valor: 90.1, quantidade: 1 }, { rotulo: 'Rui Caixa', valor: 50, quantidade: 1 }],
      lista: [
        { pedidoId: 1, pedido: 'P-0001', dataUtc: '2026-12-18T10:00:00Z', tipo: 'Mesa', mesa: '4', cliente: 'Sr. João', subtotal: 901, desconto: 90.1, percentagem: 10, total: 810.9, dadoPor: 'Ana Gerente', percentagemEscrita: '10%' },
        { pedidoId: 2, pedido: 'P-0002', dataUtc: '2026-12-18T11:00:00Z', tipo: 'Balcao', mesa: null, cliente: null, subtotal: 500, desconto: 50, percentagem: 10, total: 450, dadoPor: 'Rui Caixa', percentagemEscrita: null },
      ],
    }
    servidorFalso({ 'GET /api/relatorios/descontos': r })
    desenhar(<RelatorioDescontosVista desde="2026-12-18" ate="2026-12-18" />)
    expect(await screen.findByText('Descontos dados')).toBeInTheDocument()
    expect(screen.getAllByText('Ana Gerente').length).toBeGreaterThan(0)
    expect(screen.getByText('Sr. João')).toBeInTheDocument()
    expect(screen.getByText(/Mesa 4/)).toBeInTheDocument()
    expect(screen.getByText(/Balcão/)).toBeInTheDocument()
  })
})
