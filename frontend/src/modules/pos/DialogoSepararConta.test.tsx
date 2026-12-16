import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { DialogoSepararConta } from './DialogoSepararConta'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { Mesa, Pedido } from '../../types/api'

const item = (id: number, nomeProduto: string, quantidade: number, total: number) => ({
  id, produtoId: id, nomeProduto, quantidade, total, precoUnitario: total / quantidade, unidade: 'un', cancelado: false,
  observacoes: null, enviaCozinha: true, estadoCozinha: 'Pendente', enviadoCozinhaEmUtc: null, motivoCancelamento: null,
})
const pedido = {
  id: 9, numero: 'P-0009', tipo: 'Mesa', mesaId: 1, mesaNome: '5', desconto: 0, total: 1081, rowVersion: 'AAA=',
  itens: [item(21, 'Frango grelhado', 2, 901), item(22, 'Refrigerante', 3, 180)],
} as unknown as Pedido
const mesas = [
  { id: 1, nome: '5', zonaNome: 'Sala', estado: 'Ocupada', activo: true },
  { id: 2, nome: '6', zonaNome: 'Sala', estado: 'Livre', activo: true },
  { id: 3, nome: '7', zonaNome: 'Esplanada', estado: 'Ocupada', activo: true },
] as unknown as Mesa[]

const ESPACOS = new RegExp('[\u00a0\u202f]', 'g')
const normalizar = (s: string | null) => (s ?? '').replace(ESPACOS, ' ')

describe('separar a conta', () => {
  afterEach(() => cleanup())

  it('escolhe parte de uma linha e outra inteira e separa para uma conta à parte, com a chave de idempotência', async () => {
    const resultado = { origem: { ...pedido, total: 450.5 }, destino: { ...pedido, id: 10, tipo: 'Balcao', mesaId: null, total: 630.5 } }
    const { pedidos } = servidorFalso({ 'POST /api/pedidos/9/separar': resultado })
    const aoSeparar = vi.fn()
    desenhar(<DialogoSepararConta pedido={pedido} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoSeparar={aoSeparar} />)

    const separar = screen.getByRole('button', { name: 'Separar e pagar' })
    expect(separar).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Mais Frango grelhado' }))
    expect(screen.getByLabelText('Frango grelhado a separar')).toHaveTextContent('1 / 2')
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Refrigerante' }))
    expect(normalizar(screen.getByText('Valor a separar (aproximado)').nextElementSibling!.textContent)).toBe('630,50 MT')

    fireEvent.click(separar)
    await waitFor(() => expect(aoSeparar).toHaveBeenCalledWith(resultado, null))
    const envio = pedidos.find((x) => x.metodo === 'POST')!
    expect(envio.corpo).toEqual({ linhas: [{ itemId: 21, quantidade: 1 }, { itemId: 22, quantidade: 3 }], mesaDestinoId: null, motivo: null, rowVersion: 'AAA=' })
    expect(envio.cabecalhos['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('tudo escolhido avisa e não separa; outra mesa mostra livres e ocupadas (sem a própria)', async () => {
    const { pedidos } = servidorFalso({ 'POST /api/pedidos/9/separar': { origem: pedido, destino: pedido } })
    const aoSeparar = vi.fn()
    desenhar(<DialogoSepararConta pedido={pedido} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoSeparar={aoSeparar} />)

    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Frango grelhado' }))
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Refrigerante' }))
    expect(screen.getByText(/Escolheu tudo/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Separar e pagar' })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Frango grelhado' }))

    fireEvent.click(screen.getByLabelText(/Outra mesa/))
    const mesa = screen.getByLabelText('Mesa de destino')
    expect([...mesa.querySelectorAll('option')].map((o) => o.textContent)).toEqual(
      ['Escolha a mesa…', '6 · Sala · livre: conta nova', '7 · Esplanada · ocupada: junta à conta dela'])
    const passar = screen.getByRole('button', { name: 'Passar para a mesa' })
    expect(passar).toBeDisabled()
    fireEvent.change(mesa, { target: { value: '3' } })
    fireEvent.click(passar)
    await waitFor(() => expect(aoSeparar).toHaveBeenCalledWith(expect.anything(), mesas[2]))
    expect((pedidos.find((x) => x.metodo === 'POST')!.corpo as { mesaDestinoId: number }).mesaDestinoId).toBe(3)
  })

  it('sem permissão de transferir não oferece outra mesa', () => {
    servidorFalso({})
    desenhar(<DialogoSepararConta pedido={pedido} mesas={mesas} podeOutraMesa={false} aoFechar={() => {}} aoSeparar={() => {}} />)
    expect(screen.queryByLabelText(/Outra mesa/)).not.toBeInTheDocument()
  })
})
