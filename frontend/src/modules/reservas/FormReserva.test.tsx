import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
import type { Mesa } from '../../types/api'
import { localParaUtc } from '../../utils/datas'
import { FormReserva } from './FormReserva'

const mesa = (id: number, zonaId: number, capacidade: number) =>
  ({ id, nome: `M${id}`, zonaId, zonaNome: zonaId === 1 ? 'Sala' : 'Esplanada', capacidade, estado: 'Livre', activo: true }) as Mesa
const mesas = [mesa(1, 1, 4), mesa(2, 2, 6), mesa(3, 2, 4)]
const metodos = [
  { id: 1, nome: 'Dinheiro', codigo: 'DINHEIRO', activo: true, exigeReferencia: false },
  { id: 9, nome: 'Sinal de reserva', codigo: 'SINAL_RESERVA', activo: true, exigeReferencia: false },
]
const escrever = (rotulo: string, valor: string) => fireEvent.change(screen.getByLabelText(rotulo), { target: { value: valor } })

describe('formulário de reserva', () => {
  afterEach(() => { cleanup(); vi.unstubAllGlobals() })

  it('reserva uma zona com sinal: confirma a lotação e repete com a mesma chave', async () => {
    let resposta: unknown = new RespostaHttp(409, { detail: 'A zona Esplanada já tem reservas nesse horário: Rui.' })
    const { pedidos } = servidorFalso({ 'GET /api/caixa/metodos-pagamento': metodos, 'POST /api/reservas': () => resposta })
    const aoFechar = vi.fn()
    desenhar(<AvisosProvider><FormReserva diaInicial="2027-03-10" mesas={mesas} aoFechar={aoFechar} /></AvisosProvider>)
    fireEvent.click(screen.getByRole('button', { name: 'Zona' }))
    expect(screen.queryByLabelText('Mesa (opcional)')).not.toBeInTheDocument()
    expect(screen.getByRole('option', { name: 'Esplanada · 2 mesas · 10 lugares' })).toBeInTheDocument()
    escrever('Zona a reservar', '2')
    escrever('Nome do cliente', 'Ana')
    escrever('Pessoas', '12')
    escrever('Hora do início', '20:00') // o fim acompanha (2 h)
    expect(screen.getByLabelText('Hora do fim')).toHaveValue('22:00')
    escrever('Fim', '2027-03-11')
    escrever('Hora do fim', '01:00')
    escrever('Valor combinado (MT, opcional)', '5000')
    escrever('Sinal recebido agora (MT, opcional)', '1500')
    await screen.findByRole('option', { name: 'Dinheiro' })
    expect(screen.queryByRole('option', { name: 'Sinal de reserva' })).not.toBeInTheDocument()
    escrever('Método do sinal', '1')

    const guardar = screen.getByRole('button', { name: 'Guardar' })
    await waitFor(() => expect(guardar).toBeEnabled())
    fireEvent.click(guardar)
    expect(screen.getByText(/Há mais pessoas do que lugares/)).toBeInTheDocument()
    expect(pedidos.some((p) => p.metodo === 'POST')).toBe(false)
    fireEvent.click(screen.getByLabelText('Reservar mesmo assim'))
    fireEvent.click(guardar)
    expect(await screen.findByText(/já tem reservas nesse horário: Rui/)).toBeInTheDocument()
    resposta = { id: 7 }
    await waitFor(() => expect(guardar).toBeEnabled())
    fireEvent.click(guardar)
    await waitFor(() => expect(aoFechar).toHaveBeenCalledWith(true))

    const envios = pedidos.filter((p) => p.metodo === 'POST')
    expect(envios).toHaveLength(2)
    expect(envios[1].cabecalhos['Idempotency-Key']).toBe(envios[0].cabecalhos['Idempotency-Key'])
    expect(envios[1].corpo).toMatchObject({
      ambito: 'Zona', zonaId: 2, mesaId: null, numeroPessoas: 12, inicioUtc: localParaUtc('2027-03-10', '20:00'), duracaoMinutos: 300, valorCombinado: 5000, confirmarLotacao: true,
      sinal: { valor: 1500, metodoPagamentoId: 1 },
    })
  })
})
