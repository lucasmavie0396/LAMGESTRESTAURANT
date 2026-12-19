import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { DialogoSepararConta } from './DialogoSepararConta'
import { DialogoTransferir } from './DialogoTransferir'
import { PainelPedido, type AccoesPedido } from './PainelPedido'
import { desenhar, servidorFalso, type PedidoRecebido } from '../../testes/servidorFalso'
import type { Mesa, Pedido, PedidoResumo } from '../../types/api'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ tem: () => true, utilizador: { id: 1 } }) }))

const item = (id: number, nomeProduto: string, quantidade: number, total: number) => ({
  id, produtoId: id, nomeProduto, quantidade, total, precoUnitario: total / quantidade, unidade: 'un', cancelado: false,
  observacoes: null, enviaCozinha: true, estadoCozinha: 'Pendente', enviadoCozinhaEmUtc: null, motivoCancelamento: null,
})
const pedido = {
  id: 9, numero: 'P-0009', tipo: 'Mesa', estado: 'Aberto', mesaId: 1, mesaNome: '5', contaMesa: 0, subtotal: 1081, desconto: 0, taxaEntrega: 0, impostos: 0,
  total: 1081, totalPago: 0, emDivida: 1081, rowVersion: 'AAA=', itens: [item(21, 'Frango grelhado', 2, 901), item(22, 'Refrigerante', 3, 180)],
} as unknown as Pedido
const mesas = [
  { id: 1, nome: '5', zonaId: 1, zonaNome: 'Sala', estado: 'Ocupada', activo: true, totalAberto: 1081 },
  { id: 2, nome: '6', zonaId: 1, zonaNome: 'Sala', estado: 'Livre', activo: true, totalAberto: 0 },
  { id: 3, nome: '7', zonaId: 1, zonaNome: 'Sala', estado: 'Ocupada', activo: true, totalAberto: 820 },
] as unknown as Mesa[]
const conta = (id: number, contaMesa: number, total: number, nomeEntrega: string | null = null) =>
  ({ id, numero: `P-${id}`, tipo: 'Mesa', contaMesa, total, nomeEntrega, rowVersion: `v${id}` }) as unknown as PedidoResumo
/** Mesa 5: a conta no ecrã e a do Sr. João; mesa 7: uma ou duas contas. */
const contas = (mesa7 = [conta(30, 0, 820)], mesa5 = [conta(10, 1, 100, 'Sr. João'), conta(9, 0, 1081)]) => ({
  'GET /api/pedidos': (p: PedidoRecebido) => ({ itens: p.url.includes('mesaId=3') ? mesa7 : mesa5, total: 1, numeroPagina: 1, tamanhoPagina: 100 }),
})

const ESPACOS = new RegExp('[\u00a0\u202f]', 'g')
const normalizar = (s: string | null) => (s ?? '').replace(ESPACOS, ' ')
const enviado = (pedidos: PedidoRecebido[]) => pedidos.find((x) => x.metodo === 'POST')!

afterEach(() => cleanup())

describe('separar a conta', () => {
  it('escolhe parte de uma linha e outra inteira e separa para uma conta nova na mesa, com nome e chave de idempotência', async () => {
    const resultado = { origem: { ...pedido, total: 450.5 }, destino: { ...pedido, id: 11, contaMesa: 2, total: 630.5 } }
    const { pedidos } = servidorFalso({ ...contas(), 'POST /api/pedidos/9/separar': resultado })
    const aoSeparar = vi.fn()
    desenhar(<DialogoSepararConta pedido={pedido} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoSeparar={aoSeparar} />)

    expect(screen.getByRole('button', { name: 'Separar e pagar' })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Mais Frango grelhado' }))
    expect(screen.getByLabelText('Frango grelhado a separar')).toHaveTextContent('1 / 2')
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Refrigerante' }))
    expect(normalizar(screen.getByText('Valor a separar (aproximado)').nextElementSibling!.textContent)).toBe('630,50 MT')
    fireEvent.change(screen.getByLabelText('Nome da conta nova (opcional)'), { target: { value: ' Dona Ana ' } })

    fireEvent.click(screen.getByRole('button', { name: 'Separar e imprimir' }))
    await waitFor(() => expect(aoSeparar).toHaveBeenCalledWith(resultado, 'imprimir', ''))
    expect(enviado(pedidos).corpo).toEqual({ linhas: [{ itemId: 21, quantidade: 1 }, { itemId: 22, quantidade: 3 }], mesaDestinoId: null, pedidoDestinoId: null,
      novaConta: false, nome: 'Dona Ana', motivo: null, rowVersion: 'AAA=' })
    expect(enviado(pedidos).cabecalhos['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('mover um produto para uma mesa com consumo: mostra o total antes e depois e entra na conta escolhida', async () => {
    const { pedidos } = servidorFalso({ ...contas(), 'POST /api/pedidos/9/separar': { origem: pedido, destino: pedido } })
    const aoSeparar = vi.fn()
    desenhar(<DialogoSepararConta pedido={pedido} itens={[pedido.itens[0]]} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoSeparar={aoSeparar} />)
    expect(screen.getByRole('dialog', { name: 'Mover: Frango grelhado' })).toBeInTheDocument()
    expect(screen.queryByText('Refrigerante')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Menos Frango grelhado' }))

    fireEvent.click(screen.getByRole('button', { name: /Outra mesa/ }))
    expect(screen.queryByRole('button', { name: /^5/ })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: /^7/ }))
    expect(await screen.findByRole('button', { name: /Juntar: Conta da mesa/ })).toHaveAttribute('aria-pressed', 'true')
    expect(normalizar(screen.getByTestId('antes-depois').textContent).replace(/\./g, ' ')).toBe('Mesa 7 · Conta da mesa: 820,00 MT passa a 1270,50 MT')
    fireEvent.click(screen.getByRole('button', { name: 'Mover' }))
    await waitFor(() => expect(aoSeparar).toHaveBeenCalledWith(expect.anything(), 'mover', 'mesa 7'))
    expect(enviado(pedidos).corpo).toMatchObject({ linhas: [{ itemId: 21, quantidade: 1 }], pedidoDestinoId: 30, mesaDestinoId: null, novaConta: false })
  })

  it('com duas contas na outra mesa obriga a escolher; «Conta separada» abre mais uma lá', async () => {
    const { pedidos } = servidorFalso({ ...contas([conta(30, 0, 820), conta(31, 1, 60)]), 'POST /api/pedidos/9/separar': { origem: pedido, destino: pedido } })
    desenhar(<DialogoSepararConta pedido={pedido} itens={[pedido.itens[0]]} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoSeparar={() => {}} />)
    fireEvent.click(screen.getByRole('button', { name: /Outra mesa/ }))
    fireEvent.click(screen.getByRole('button', { name: /^7/ }))
    expect(await screen.findByRole('button', { name: /Juntar: Conta 2/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Mover' })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: /^Conta separada/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Mover' }))
    await waitFor(() => expect(enviado(pedidos).corpo).toMatchObject({ mesaDestinoId: 3, novaConta: true, pedidoDestinoId: null }))
  })

  it('tudo escolhido: não cria conta nova, mas passa a conta inteira para outra', async () => {
    const junta = { ...pedido, id: 10 }
    const { pedidos } = servidorFalso({ ...contas(), 'POST /api/pedidos/9/juntar': junta })
    const aoSeparar = vi.fn()
    desenhar(<DialogoSepararConta pedido={pedido} mesas={mesas} podeOutraMesa={false} aoFechar={() => {}} aoSeparar={aoSeparar} />)
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Frango grelhado' }))
    fireEvent.click(screen.getByRole('button', { name: 'Tudo de Refrigerante' }))
    expect(screen.getByText(/Escolheu tudo/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Separar e pagar' })).toBeDisabled()
    // Sem a permissão de transferir só há contas da mesma mesa.
    expect(screen.queryByRole('button', { name: /Outra mesa/ })).not.toBeInTheDocument()
    fireEvent.click(await screen.findByRole('button', { name: /Sr\. João/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Mover' }))
    await waitFor(() => expect(aoSeparar).toHaveBeenCalledWith({ origem: null, destino: junta }, 'mover', 'conta Sr. João'))
    expect(enviado(pedidos).corpo).toEqual({ pedidoDestinoId: 10, rowVersion: 'AAA=', rowVersionDestino: 'v10', motivo: null })
  })
})

describe('transferir', () => {
  it('só esta conta para uma mesa livre', async () => {
    const { pedidos } = servidorFalso({ ...contas(), 'POST /api/pedidos/9/transferir': pedido })
    const aoConcluir = vi.fn()
    desenhar(<DialogoTransferir pedido={pedido} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoConcluir={aoConcluir} />)
    fireEvent.click(await screen.findByRole('button', { name: /Outra mesa/ }))
    fireEvent.click(screen.getByRole('button', { name: /^6/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Transferir' }))
    await waitFor(() => expect(aoConcluir).toHaveBeenCalledWith(pedido, 'Pedido transferido para a mesa 6.'))
    expect(enviado(pedidos).corpo).toEqual({ mesaDestinoId: 2, motivo: null, rowVersion: 'AAA=', manterSeparada: false })
  })

  it('a mesa inteira para uma mesa com consumo, com as contas separadas', async () => {
    const { pedidos } = servidorFalso({ ...contas(), 'POST /api/pedidos/mover-mesa': pedido })
    const aoConcluir = vi.fn()
    desenhar(<DialogoTransferir pedido={pedido} mesas={mesas} podeOutraMesa aoFechar={() => {}} aoConcluir={aoConcluir} />)
    const inteira = await screen.findByRole('button', { name: /A mesa inteira/ })
    expect(inteira).toHaveTextContent('2 contas')
    fireEvent.click(inteira)
    fireEvent.click(screen.getByRole('button', { name: /^7/ }))
    fireEvent.click(await screen.findByRole('button', { name: /^Conta separada/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Transferir' }))
    await waitFor(() => expect(aoConcluir).toHaveBeenCalledWith(pedido, 'A mesa 5 passou para a mesa 7.'))
    expect(enviado(pedidos).corpo).toEqual({ mesaOrigemId: 1, mesaDestinoId: 3, contas: [{ pedidoId: 9, rowVersion: 'v9' }, { pedidoId: 10, rowVersion: 'v10' }],
      pedidoDestinoId: null, rowVersionDestino: null, motivo: null })
  })
})

describe('contas da mesa no pedido', () => {
  const permissoes = { desconto: true, cancelarItem: true, cancelarPedido: true, transferir: true, passarMesa: true, pagar: true, estornar: true }
  const desenharPainel = (contasMesa: PedidoResumo[]) => {
    const accoes = { abrirConta: vi.fn(), mover: vi.fn(), imprimirContas: vi.fn() }
    desenhar(<PainelPedido pedido={pedido} cabecalho="Mesa 5" aGravar={false} podeGravar permissoes={permissoes} contasMesa={contasMesa} accoes={accoes as unknown as AccoesPedido} />)
    return accoes
  }

  it('com várias contas muda de conta, move um produto e imprime todas', () => {
    const accoes = desenharPainel([conta(9, 0, 1081), conta(10, 1, 100, 'Sr. João')])
    const grupo = screen.getByRole('group', { name: 'Contas da mesa' })
    expect(within(grupo).getByRole('button', { name: /Conta da mesa/ })).toHaveAttribute('aria-pressed', 'true')
    fireEvent.click(within(grupo).getByRole('button', { name: /Sr\. João/ }))
    expect(accoes.abrirConta).toHaveBeenCalledWith(10)
    fireEvent.click(screen.getByRole('button', { name: 'Mover Refrigerante' }))
    expect(accoes.mover).toHaveBeenCalledWith([pedido.itens[1]])
    fireEvent.click(screen.getByRole('button', { name: 'Mais opções do pedido' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Imprimir todas as contas' }))
    expect(accoes.imprimirContas).toHaveBeenCalled()
  })

  it('com uma só conta não mostra a escolha de contas', () => {
    desenharPainel([conta(9, 0, 1081)])
    expect(screen.queryByRole('group', { name: 'Contas da mesa' })).not.toBeInTheDocument()
  })
})
