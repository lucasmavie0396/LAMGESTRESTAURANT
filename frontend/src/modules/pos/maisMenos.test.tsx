import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { desenhar } from '../../testes/servidorFalso'
import type { Pedido, PedidoItem } from '../../types/api'
import { DialogoAnularItem } from './DialogoAnularItem'
import { agruparLinhas, repartirAnulacao } from './linhasPedido'
import { PainelPedido, type AccoesPedido } from './PainelPedido'

const linha = (id: number, quantidade: number, estadoCozinha: string, extra: Partial<PedidoItem> = {}) => ({
  id, produtoId: 7, nomeProduto: 'Cerveja', quantidade, total: quantidade * 100, precoUnitario: 100, unidade: 'un', cancelado: false,
  observacoes: null, enviaCozinha: true, estadoCozinha, enviadoCozinhaEmUtc: null, motivoCancelamento: null, ...extra,
}) as PedidoItem
const permissoes = { desconto: true, cancelarItem: true, cancelarPedido: true, transferir: true, passarMesa: true, pagar: true, estornar: true }
const painel = (itens: PedidoItem[], cancelarItem = true) => {
  const pedido = { id: 9, numero: 'P-9', tipo: 'Mesa', estado: 'Aberto', mesaId: 1, mesaNome: '5', subtotal: 300, desconto: 0, taxaEntrega: 0, impostos: 0, total: 300,
    totalPago: 0, emDivida: 300, rowVersion: 'A', itens } as unknown as Pedido
  const accoes = { maisUm: vi.fn(), anularItem: vi.fn(), alterarQuantidade: vi.fn(), remover: vi.fn() }
  desenhar(<PainelPedido pedido={pedido} cabecalho="Mesa 5" aGravar={false} podeGravar permissoes={{ ...permissoes, cancelarItem }} accoes={accoes as unknown as AccoesPedido} />)
  return accoes
}
const carregar = (nome: string) => fireEvent.click(screen.getByRole('button', { name: nome }))

afterEach(() => cleanup())

describe('− e + depois do envio', () => {
  it('tudo enviado: o + pede mais uma e o − abre a anulação de uma', () => {
    const enviada = linha(1, 2, 'Pendente')
    const accoes = painel([enviada])
    carregar('Aumentar Cerveja')
    expect(accoes.maisUm).toHaveBeenCalledWith(enviada)
    carregar('Diminuir Cerveja')
    expect(accoes.anularItem).toHaveBeenCalledWith([enviada], 1)
    carregar('Cancelar item Cerveja')
    expect(accoes.anularItem).toHaveBeenLastCalledWith([enviada], 2)
  })

  it('junta o enviado e o que está por enviar, e mexe primeiro no que está por enviar', () => {
    const nova = linha(2, 1, 'NaoEnviado')
    const accoes = painel([linha(1, 2, 'Pendente'), nova])
    expect(screen.getAllByTestId('quantidade-item')).toHaveLength(1)
    expect(screen.getByTestId('quantidade-item')).toHaveTextContent('3')
    expect(screen.getByText('2 · Pendente')).toBeInTheDocument()
    expect(screen.getByText('1 · Por enviar')).toBeInTheDocument()
    carregar('Aumentar Cerveja')
    expect(accoes.alterarQuantidade).toHaveBeenCalledWith(nova, 2)
    carregar('Diminuir Cerveja')
    expect(accoes.remover).toHaveBeenCalledWith(nova)
    expect(accoes.anularItem).not.toHaveBeenCalled()
  })

  it('sem permissão para cancelar, o − só tira o que está por enviar', () => {
    const accoes = painel([linha(1, 2, 'Pendente')], false)
    expect(screen.getByRole('button', { name: 'Diminuir Cerveja' })).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Cancelar item Cerveja' })).not.toBeInTheDocument()
    carregar('Aumentar Cerveja')
    expect(accoes.maisUm).toHaveBeenCalled()
  })

  it('não junta linhas com outro preço, comentário ou acompanhamentos, e as canceladas ficam à parte', () => {
    const grupos = agruparLinhas([linha(1, 1, 'Pendente'), linha(2, 1, 'Pendente', { precoUnitario: 90 }), linha(3, 1, 'Pendente', { observacoes: 'Sem gelo' }),
      linha(4, 1, 'Pendente', { acompanhamentos: 'Arroz' }), linha(5, 1, 'Pendente', { cancelado: true, motivoCancelamento: 'Engano' }), linha(6, 1, 'Pronto'),
      linha(7, 2, 'Pendente', { cancelado: true, motivoCancelamento: 'Engano' }), linha(8, 1, 'Pendente', { cancelado: true, motivoCancelamento: 'Desistiu' })])
    expect(grupos.map((g) => g.linhas.map((i) => i.id))).toEqual([[1, 6], [2], [3], [4], [5, 7], [8]])
  })

  it('a anulação começa pelo último envio', () => {
    const enviadas = [linha(1, 2, 'Pendente'), linha(5, 1, 'Pendente')]
    expect(repartirAnulacao(enviadas, 1)).toEqual([{ itemId: 5, quantidade: 1 }])
    expect(repartirAnulacao(enviadas, 3)).toEqual([{ itemId: 5, quantidade: 1 }, { itemId: 1, quantidade: 2 }])
    expect(repartirAnulacao([linha(1, 0.485, 'Pendente')], 0.185)).toEqual([{ itemId: 1, quantidade: 0.185 }])
  })

  it('janela de anulação: quantidade até ao máximo e motivo obrigatório', async () => {
    const aoConfirmar = vi.fn().mockResolvedValue(undefined)
    desenhar(<DialogoAnularItem enviadas={[linha(1, 3, 'Pendente')]} inicial={1} aoConfirmar={aoConfirmar} aoFechar={() => {}} />)
    expect(screen.getByRole('button', { name: 'Anular 1' })).toBeDisabled()
    carregar('Cliente desistiu')
    carregar('Anular mais')
    fireEvent.change(screen.getByLabelText('Quantidade a anular'), { target: { value: '4' } })
    expect(screen.getByText('Escreva uma quantidade até 3.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anular' })).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Quantidade a anular'), { target: { value: '1,5' } })
    carregar('Anular 1,5')
    await waitFor(() => expect(aoConfirmar).toHaveBeenCalledWith(1.5, 'Cliente desistiu'))
  })
})
