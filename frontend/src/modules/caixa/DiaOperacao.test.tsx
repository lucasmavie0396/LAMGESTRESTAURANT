import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { PainelDia, ResumoDiaVista } from './DiaOperacao'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { EstadoDiaOperacao, ResumoDia } from '../../types/api'

const permissoes = vi.hoisted(() => ({ lista: new Set<string>() }))
vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ tem: (p: string) => permissoes.lista.has(p) }) }))
vi.mock('../../utils/fechoAutomatico', () => ({ imprimirFechoAutomatico: vi.fn(async () => undefined) }))

const estado: EstadoDiaOperacao = {
  exigir: true, aberto: null, ultimoFechado: null, hoje: '2026-12-17', agoraUtc: '2026-12-17T08:00:00Z',
  caixasEmAtraso: [{ sessaoId: 4, terminal: 'CAIXA', abertaPor: 'Ana', abertaEmUtc: '2026-11-08T07:00:00Z', data: '2026-11-08', dataOcupada: false }],
}
const sessao = {
  id: 4, terminalId: 1, terminal: 'CAIXA', estado: 'Aberta', abertaPor: 'Ana', abertaEmUtc: '2026-11-08T07:00:00Z', fundoInicial: 0,
  observacoesAbertura: null, fechadaPor: null, fechadaEmUtc: null, observacoesFecho: null, pedidosPagos: 3, totalRecebido: null, totalEsperado: null,
  totalContado: null, totalDiferenca: null, movimentos: [], rowVersion: 'BBBB',
  porMetodo: [{ metodoPagamentoId: 1, metodo: 'Dinheiro', contar: true }, { metodoPagamentoId: 2, metodo: 'M-Pesa', contar: false }],
}

const resumo = (caixas: object[], pedidosAbertos: object[]) => ({
  diaId: 5, numero: null, data: '2026-12-17', estado: 'Aberto', abertoPor: 'Rui', abertoEmUtc: '2026-12-17T06:00:00Z', fechadoPor: null, fechadoEmUtc: null,
  observacoes: null, pedidos: 0, vendasBrutas: 0, descontos: 0, taxasEntrega: 0, vendasLiquidas: 0, impostos: 0, ticketMedio: 0, totalRecebido: 0, totalEntrado: 0,
  totalSaido: 0, diferenca: null, caixas, metodos: [], movimentos: [], categorias: [],
  controlo: { descontos: 0, valorDescontos: 0, itensAnulados: 0, valorItensAnulados: 0, estornos: 0, valorEstornos: 0, pagamentosAnulados: 0, valorPagamentosAnulados: 0, pedidosEmAberto: pedidosAbertos.length },
  pendencias: [...pedidosAbertos.filter((p) => (p as { impede?: boolean }).impede).map(() => 'conta'), ...caixas.filter((c) => (c as { aberta: boolean }).aberta).map(() => 'caixa')], pedidosAbertos,
})
const caixaDia = (sessaoId: number, terminal: string, operador: string, podeFechar: boolean, aberta = true) => ({
  sessaoId, terminal, operador, abertaEmUtc: '2026-12-17T06:30:00Z', fechadaEmUtc: null, aberta, pedidos: 0, recebido: 0, fundo: 0,
  esperado: aberta ? null : 0, contado: aberta ? null : 0, diferenca: aberta ? null : 0, podeFechar,
})

describe('Fechar Dia com caixas abertos', () => {
  const comDia: EstadoDiaOperacao = { ...estado, caixasEmAtraso: [], aberto: {
    id: 5, data: '2026-12-17', estado: 'Aberto', numero: null, abertoPor: 'Rui', abertoEmUtc: '2026-12-17T06:00:00Z', fechadoPor: null, fechadoEmUtc: null,
    caixas: 2, caixasAbertos: 2, rowVersion: 'AAAA' } }
  afterEach(() => {
    cleanup()
    permissoes.lista.clear()
    vi.unstubAllGlobals()
  })
  const abrir = async () => {
    permissoes.lista.add('caixa.dia')
    const aoFecharCaixa = vi.fn()
    desenhar(<AvisosProvider><PainelDia estado={comDia} aoMudar={() => undefined} aoFecharCaixa={aoFecharCaixa} /></AvisosProvider>)
    const botao = screen.getByRole('button', { name: 'Fechar Dia' })
    await vi.waitFor(() => expect(botao).toBeEnabled())
    fireEvent.click(botao)
    return { janela: await screen.findByRole('dialog'), aoFecharCaixa }
  }

  it('com uma mesa por receber, nem o dia nem os caixas se fecham', async () => {
    servidorFalso({ 'GET /api/caixa/dias/5/resumo': resumo([caixaDia(4, 'CAIXA', 'Ana', true)],
      [{ pedidoId: 1, numero: 'P-1', local: 'Mesa 7', responsavel: 'Ana', total: 500, pago: 0, impede: true }]) })
    const { janela } = await abrir()
    expect(await within(janela).findByText(/Receba primeiro as contas em aberto: Mesa 7/)).toBeInTheDocument()
    expect(within(janela).getByRole('button', { name: 'Fechar este caixa' })).toBeDisabled()
    expect(within(janela).getByRole('button', { name: 'Fechar Dia' })).toBeDisabled()
  })

  it('com a opção ligada, a mesa passa para o dia seguinte só depois de confirmada', async () => {
    const mesa = (pedidoId: number, local: string) => ({ pedidoId, numero: `P-${pedidoId}`, local, responsavel: 'Ana', total: 500, pago: 100, impede: false, confirmar: true })
    let contas = [mesa(1, 'Mesa 7')]
    const { pedidos } = servidorFalso({
      'GET /api/caixa/dias/5/resumo': () => resumo([], contas),
      'POST /api/caixa/dias/5/fechar': () => {
        if (contas.length === 1) { // entretanto abriram outra mesa noutro posto
          contas = [...contas, mesa(2, 'Mesa 8')]
          throw new Error('mesa nova')
        }
        return { ...resumo([], contas), numero: 'FD-1', estado: 'Fechado' }
      },
    })
    const { janela } = await abrir()
    const confirmo = await within(janela).findByRole('checkbox', { name: /Confirmo que estas mesas passam para o dia seguinte: Mesa 7/ })
    const fechar = within(janela).getByRole('button', { name: 'Fechar Dia' })
    expect(confirmo).not.toBeChecked()
    expect(fechar).toBeDisabled()
    fireEvent.click(confirmo)
    expect(fechar).toBeEnabled()
    fireEvent.click(fechar)
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar fecho do dia' }))

    // A mesa nova não foi confirmada: a confirmação volta a ser pedida, com as duas.
    const outra = await within(janela).findByRole('checkbox', { name: /Mesa 7, Mesa 8/ })
    expect(outra).not.toBeChecked()
    expect(fechar).toBeDisabled()
    fireEvent.click(outra)
    fireEvent.click(fechar)
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar fecho do dia' }))
    await vi.waitFor(() => expect(pedidos.filter((p) => p.metodo === 'POST')).toHaveLength(2))
    expect(pedidos.filter((p) => p.metodo === 'POST').map((p) => (p.corpo as { mesasConfirmadas: number[] }).mesasConfirmadas)).toEqual([[1], [1, 2]])
  })

  it('conta e fecha o caixa na própria janela e depois deixa fechar o dia', async () => {
    let fechado = false
    const { pedidos } = servidorFalso({
      'GET /api/caixa/dias/5/resumo': () => resumo([caixaDia(4, 'CAIXA', 'Ana', !fechado, !fechado)], []),
      'GET /api/caixa/sessoes/4': sessao,
      'POST /api/caixa/sessoes/4/fechar': () => { fechado = true; return { ...sessao, estado: 'Fechada' } },
    })
    const { janela, aoFecharCaixa } = await abrir()
    fireEvent.click(await within(janela).findByRole('button', { name: 'Fechar este caixa' }))
    const contagem = await screen.findByRole('dialog', { name: 'Fechar caixa · CAIXA (Ana)' })
    fireEvent.click(within(contagem).getByRole('button', { name: 'Fechar caixa' }))
    expect(await within(contagem).findByText(/Indique o valor contado em: Dinheiro/)).toBeInTheDocument() // nunca fecha sem contar
    fireEvent.change(within(contagem).getByLabelText('Valor contado em Dinheiro'), { target: { value: '900' } })
    fireEvent.click(within(contagem).getByRole('button', { name: 'Fechar caixa' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar fecho' }))

    const dia = await screen.findByRole('dialog', { name: 'Fechar Dia 17/12/2026' })
    await vi.waitFor(() => expect(within(dia).getByRole('button', { name: 'Fechar Dia' })).toBeEnabled())
    expect(within(dia).queryByRole('table', { name: 'Caixas ainda abertos' })).not.toBeInTheDocument()
    expect(aoFecharCaixa).toHaveBeenCalledOnce()
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toMatchObject({ contagens: [{ metodoPagamentoId: 1, valorContado: 900 }], rowVersion: 'BBBB' })
  })

  it('sem permissão sobre o caixa de outro, diz quem o deve fechar', async () => {
    servidorFalso({ 'GET /api/caixa/dias/5/resumo': resumo([caixaDia(4, 'CAIXA', 'Ana', false)], []) })
    const { janela } = await abrir()
    expect(await within(janela).findByText(/Tem de ser fechado por Ana ou pelo gerente/)).toBeInTheDocument()
    expect(within(janela).queryByRole('button', { name: 'Fechar este caixa' })).not.toBeInTheDocument()
    expect(within(janela).getByRole('button', { name: 'Fechar Dia' })).toBeDisabled()
  })
})

describe('resumo do dia: produtos vendidos', () => {
  afterEach(cleanup)
  const comProdutos = { ...resumo([], []), categorias: [{ categoria: 'Pratos', quantidade: 2, total: 900, produtos: [{ produto: 'Frango', quantidade: 2, total: 900 }] }] }

  it('aparecem de origem e desaparecem com a opção desligada', () => {
    const { unmount } = desenhar(<ResumoDiaVista resumo={comProdutos as unknown as ResumoDia} />)
    expect(screen.getByText('Produtos vendidos por categoria')).toBeInTheDocument()
    expect(screen.getByText('Frango')).toBeInTheDocument()
    unmount()
    desenhar(<ResumoDiaVista resumo={{ ...comProdutos, categorias: [], mostrarProdutos: false } as unknown as ResumoDia} />)
    expect(screen.getByText('Controlo')).toBeInTheDocument()
    expect(screen.queryByText('Produtos vendidos por categoria')).not.toBeInTheDocument()
    expect(screen.queryByText('Sem vendas fechadas neste dia.')).not.toBeInTheDocument()
  })
})

describe('menu Caixa: caixa esquecido aberto desde um dia anterior', () => {
  afterEach(() => {
    cleanup()
    permissoes.lista.clear()
    vi.unstubAllGlobals()
  })

  it('sem a permissão do dia só avisa; com ela fecha o dia com a data do caixa', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/caixa/sessoes/4': sessao,
      'POST /api/caixa/dias/atraso': {
        diaId: 9, numero: 'FD-2026-000013', data: '2026-11-08', estado: 'Fechado', abertoPor: 'Ana', abertoEmUtc: '2026-11-08T07:00:00Z', fechadoPor: 'Rui',
        fechadoEmUtc: '2026-12-17T08:05:00Z', observacoes: null, pedidos: 3, vendasBrutas: 900, descontos: 0, taxasEntrega: 0, vendasLiquidas: 900, impostos: 124.14,
        ticketMedio: 300, totalRecebido: 900, totalEntrado: 900, totalSaido: 0, diferenca: 0, caixas: [], metodos: [], movimentos: [], categorias: [],
        controlo: { descontos: 0, valorDescontos: 0, itensAnulados: 0, valorItensAnulados: 0, estornos: 0, valorEstornos: 0, pagamentosAnulados: 0, valorPagamentosAnulados: 0, pedidosEmAberto: 0 },
        pendencias: [], fechadoEmAtraso: true,
      },
    })
    const { unmount } = desenhar(<AvisosProvider><PainelDia estado={estado} aoMudar={() => undefined} /></AvisosProvider>)
    expect(screen.getByText('Caixa aberto desde 08/11/2026')).toBeInTheDocument()
    expect(screen.getByText(/Peça ao gerente para fechar esse dia/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Fechar o dia 08/11/2026' })).not.toBeInTheDocument()
    unmount()

    permissoes.lista.add('caixa.dia')
    desenhar(<AvisosProvider><PainelDia estado={estado} aoMudar={() => undefined} /></AvisosProvider>)
    const abrir = screen.getByRole('button', { name: 'Fechar o dia 08/11/2026' })
    await vi.waitFor(() => expect(abrir).toBeEnabled())
    fireEvent.click(abrir)
    const janela = await screen.findByRole('dialog')
    fireEvent.change(await within(janela).findByLabelText('Valor contado em Dinheiro'), { target: { value: '900' } })
    expect(within(janela).queryByLabelText('Valor contado em M-Pesa')).not.toBeInTheDocument()
    fireEvent.click(within(janela).getByRole('button', { name: 'Fechar o dia 08/11/2026' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar fecho' }))
    expect(await screen.findByText('Fechado em atraso')).toBeInTheDocument()
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toEqual({
      sessaoId: 4, contagens: [{ metodoPagamentoId: 1, valorContado: 900 }], observacoes: null, rowVersion: 'BBBB', mesasConfirmadas: [],
    })
  })

  it('com mesas desse dia que transitam, só fecha depois de as confirmar', async () => {
    servidorFalso({ 'GET /api/caixa/sessoes/4': sessao })
    permissoes.lista.add('caixa.dia')
    const comMesa = { ...estado, caixasEmAtraso: [{ ...estado.caixasEmAtraso![0],
      mesas: [{ pedidoId: 3, numero: 'P-3', local: 'Mesa 2', responsavel: 'Ana', total: 60, pago: 0, confirmar: true }] }] }
    desenhar(<AvisosProvider><PainelDia estado={comMesa} aoMudar={() => undefined} /></AvisosProvider>)
    const abrir = screen.getByRole('button', { name: 'Fechar o dia 08/11/2026' })
    await vi.waitFor(() => expect(abrir).toBeEnabled())
    fireEvent.click(abrir)
    const janela = await screen.findByRole('dialog')
    await within(janela).findByLabelText('Valor contado em Dinheiro')
    const fechar = within(janela).getByRole('button', { name: 'Fechar o dia 08/11/2026' })
    expect(fechar).toBeDisabled()
    fireEvent.click(within(janela).getByRole('checkbox', { name: /Mesa 2/ }))
    expect(fechar).toBeEnabled()
  })
})
