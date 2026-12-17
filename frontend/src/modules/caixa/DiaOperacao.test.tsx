import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { PainelDia } from './DiaOperacao'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { EstadoDiaOperacao } from '../../types/api'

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
      sessaoId: 4, contagens: [{ metodoPagamentoId: 1, valorContado: 900 }], observacoes: null, rowVersion: 'BBBB',
    })
  })
})
