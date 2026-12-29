import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'
import type { Categoria, Mesa, Produto } from '../../types/api'
import type { ContaCopia } from '../../types/vendas'
import { guardarEspera, lerEspera, novaEspera, reporEspera, usePedidosEspera, type PedidoEspera } from '../../utils/pedidosEspera'
import { situacaoEspera } from './destinosEspera'
import { PainelSemServidor } from './PainelSemServidor'
import type { CopiaMenu, CopiaMesas } from './useCopiaMesas'

const mesa = (id: number, nome: string, m: Partial<Mesa> = {}) => ({ id, nome, zonaId: 1, zonaNome: 'Sala', estado: 'Livre', activo: true, pedidosAbertos: 0, totalAberto: 0, ...m }) as Mesa
const conta: ContaCopia = { id: 50, numero: 'PED-1', mesaId: 1, mesaNome: 'M1', contaMesa: 0, nomeEntrega: 'Sr. João', total: 510.5, emDivida: 510.5,
  itens: [{ nomeProduto: 'Frango', quantidade: 1, total: 450.5, observacoes: 'sem sal', acompanhamentos: 'Arroz', enviado: true }, { nomeProduto: 'Água', quantidade: 1, total: 60, observacoes: null, acompanhamentos: null, enviado: false }] }
const ocupada = mesa(1, 'M1', { estado: 'Ocupada', pedidosAbertos: 1, totalAberto: 510.5, responsavelId: 7, responsavel: 'Ana' })
const mesas: CopiaMesas = { geradaEmUtc: '2026-12-29T18:41:00Z', zonas: [{ id: 1, nome: 'Sala', ordem: 0, activo: true, numeroMesas: 2 }], contas: [conta], mesas: [ocupada, mesa(2, 'M2')] }
const produto = (id: number, nome: string, p: Partial<Produto> = {}) => ({ id, nome, codigo: `P${id}`, categoriaId: 9, precoVenda: 100, disponivel: true, pedeQuantidade: false, ...p }) as Produto
const menu: CopiaMenu = { nomeCliente: 'nao', categorias: [{ id: 9, nome: 'Bar', categoriaPaiId: null } as Categoria],
  produtos: [produto(1, 'Sumo'), produto(2, 'Bife'), produto(3, 'Peixe do dia', { pedePreco: true })],
  acompanhamentos: { 2: [{ id: 4, nome: 'Guarnição', minimo: 1, maximo: 1, opcoes: [{ id: 41, nome: 'Batata' }] }] } }
const ana = { id: 7, nomeCompleto: 'Ana' }

function Ecra(p: { ligado?: boolean; copia?: CopiaMesas; actual?: boolean; veOutros?: boolean }) {
  const espera = usePedidosEspera()
  return <AvisosProvider><PainelSemServidor ligado={p.ligado ?? false} mesas={p.copia ?? mesas} menu={menu} actual={p.actual ?? true} espera={espera} utilizador={ana}
    veOutros={p.veOutros ?? false} aoActualizar={() => Promise.resolve()} aoFechar={() => undefined} /></AvisosProvider>
}
const emEspera = (m: Partial<PedidoEspera> = {}): PedidoEspera => ({
  ...novaEspera({ mesaId: 1, mesaNome: 'M1', pedidoId: 50, conta: 'Sr. João', utilizadorId: 7, utilizador: 'Ana' }),
  itens: [{ produtoId: 1, nome: 'Sumo', quantidade: 2, preco: 100, observacoes: '', acompanhamentos: [], acompanhamentosTexto: '' }], ...m })
const enviar = () => fireEvent.click(screen.getByRole('button', { name: 'Enviar' }))

describe('tablet sem servidor', () => {
  beforeEach(() => { localStorage.clear(); reporEspera() })
  afterEach(() => { cleanup(); vi.unstubAllGlobals(); delete window.LamgestPDA; localStorage.clear(); reporEspera() })

  it('mostra a hora da cópia e as contas da mesa com os produtos', () => {
    servidorFalso({})
    desenhar(<Ecra />)
    expect(screen.getByText('Dados das 20:41')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: /M1/ }))
    const artigo = screen.getByRole('article', { name: 'Conta PED-1' })
    expect(artigo).toHaveTextContent('Sr. João')
    expect(artigo).toHaveTextContent('Arroz · sem sal')
    expect(within(artigo).getAllByText('Por enviar')).toHaveLength(1)
    expect(screen.queryByRole('button', { name: /Pagar|Anular|Transferir/ })).not.toBeInTheDocument()
  })

  it('não abre a mesa de outro utilizador', () => {
    servidorFalso({})
    desenhar(<Ecra copia={{ ...mesas, contas: [], mesas: [{ ...ocupada, responsavelId: 8, responsavel: 'Rui' }] }} />)
    fireEvent.click(screen.getByRole('button', { name: /M1/ }))
    expect(screen.getByRole('alert')).toHaveTextContent('foi aberta por Rui')
    expect(screen.queryByRole('button', { name: 'Anotar pedido' })).not.toBeInTheDocument()
  })

  it('anota produtos, com acompanhamentos, e cada toque fica gravado no aparelho', async () => {
    const { pedidos } = servidorFalso({})
    desenhar(<Ecra />)
    fireEvent.click(screen.getByRole('button', { name: /M1/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Anotar pedido' }))
    fireEvent.click(screen.getByRole('tab', { name: 'Todas' }))
    fireEvent.click(screen.getByRole('button', { name: /^Sumo/ }))
    fireEvent.click(screen.getByRole('button', { name: /^Sumo/ }))
    fireEvent.click(screen.getByRole('button', { name: /^Bife/ }))
    fireEvent.click(await screen.findByRole('button', { name: 'Batata' }))
    fireEvent.click(screen.getByRole('button', { name: 'Lançar' }))
    fireEvent.click(screen.getByRole('button', { name: /^Peixe do dia/ }))
    expect(screen.getByRole('alert')).toHaveTextContent('preço livre')
    // Tablet desligado a meio: o que se anotou volta a ler-se do aparelho.
    reporEspera()
    expect(lerEspera()).toHaveLength(1)
    expect(lerEspera()[0]).toMatchObject({ mesaId: 1, pedidoId: 50, utilizadorId: 7 })
    expect(lerEspera()[0].itens.map((i) => [i.nome, i.quantidade, i.acompanhamentos])).toEqual([['Sumo', 2, []], ['Bife', 1, [41]]])
    expect(pedidos).toHaveLength(0)
  })

  it('na app Android grava no armazenamento da app; se este falhar, avisa', () => {
    const guardado: Record<string, string> = {}
    let funciona = true
    window.LamgestPDA = { ler: (k: string) => guardado[k] ?? '', guardar: (k: string, t: string) => { if (funciona) guardado[k] = t; return funciona } } as unknown as NonNullable<typeof window.LamgestPDA>
    expect(guardarEspera(emEspera())).toBe(true)
    expect(JSON.parse(guardado['lamgest.pedidos-espera'])).toHaveLength(1)
    expect(localStorage.getItem('lamgest.pedidos-espera')).toBeNull()
    funciona = false
    expect(guardarEspera(emEspera())).toBe(false)
    expect(lerEspera()).toHaveLength(1)
  })

  it('envia com a chave do pedido e retira-o da lista', async () => {
    const p = emEspera()
    guardarEspera(p)
    const { pedidos } = servidorFalso({ 'POST /api/pedidos/espera': { pedido: {}, aviso: null } })
    desenhar(<Ecra ligado />)
    enviar()
    await waitFor(() => expect(lerEspera()).toHaveLength(0))
    expect(pedidos[0].cabecalhos['Idempotency-Key']).toBe(p.chave)
    expect(pedidos[0].corpo).toMatchObject({ mesaId: 1, pedidoId: 50, itens: [{ produtoId: 1, quantidade: 2 }] })
  })

  it('recusa do servidor: mostra o motivo e continua a poder alterar-se', async () => {
    guardarEspera(emEspera())
    servidorFalso({ 'POST /api/pedidos/espera': new RespostaHttp(422, { title: 'Regra', detail: 'Sumo está esgotado.' }) })
    desenhar(<Ecra ligado />)
    enviar()
    await waitFor(() => expect(lerEspera()[0]).toMatchObject({ semResposta: false, erro: 'Sumo está esgotado.' }))
    expect(screen.getByRole('button', { name: 'Alterar' })).toBeInTheDocument()
  })

  it('sem resposta: não se altera, repete-se com a mesma chave e o mesmo destino', async () => {
    const p = emEspera()
    guardarEspera(p)
    let cai = true
    const { pedidos } = servidorFalso({ 'POST /api/pedidos/espera': () => { if (cai) throw new TypeError('rede'); return { pedido: {}, aviso: null } } })
    const { rerender } = desenhar(<Ecra ligado />)
    enviar()
    await waitFor(() => expect(lerEspera()[0]).toMatchObject({ semResposta: true, chave: p.chave }))
    expect(screen.queryByRole('button', { name: 'Alterar' })).not.toBeInTheDocument()
    // A conta aparece fechada (pode ter sido paga já com este pedido): mesmo assim só se repete o mesmo envio.
    rerender(<Ecra ligado copia={{ ...mesas, contas: [], mesas: [mesa(1, 'M1')] }} />)
    cai = false
    const repetir = screen.getByRole('button', { name: 'Enviar de novo' })
    await waitFor(() => expect(repetir).toBeEnabled())
    fireEvent.click(repetir)
    await waitFor(() => expect(lerEspera()).toHaveLength(0))
    expect(pedidos.map((x) => x.cabecalhos['Idempotency-Key'])).toEqual([p.chave, p.chave])
    expect(pedidos[1].corpo).toEqual(pedidos[0].corpo)
  })

  it('enquanto as mesas não foram relidas, não deixa enviar', () => {
    guardarEspera(emEspera())
    servidorFalso({})
    desenhar(<Ecra ligado actual={false} />)
    expect(screen.queryByRole('button', { name: 'Enviar' })).not.toBeInTheDocument()
  })

  it('a mesa mudou: pede para escolher em vez de lançar sozinho', () => {
    const s = (p: PedidoEspera, m: Partial<CopiaMesas>) => situacaoEspera(p, { ...mesas, ...m }, 7, false)
    expect(s(emEspera(), {}).previsto?.pedidoId).toBe(50)
    // Conta fechada, mesa livre.
    const fechada = s(emEspera(), { contas: [], mesas: [mesa(1, 'M1')] })
    expect([fechada.previsto, fechada.escolhas.map((e) => e.pedidoId)]).toEqual([null, [null]])
    // Anotado com a mesa livre, entretanto aberta.
    const aberta = s(emEspera({ pedidoId: null }), {})
    expect([aberta.previsto, aberta.escolhas.map((e) => e.pedidoId)]).toEqual([null, [50]])
    // Aberta por outro que este utilizador não pode ver.
    expect(s(emEspera({ pedidoId: null }), { mesas: [{ ...ocupada, responsavelId: 8, responsavel: 'Rui' }] })).toMatchObject({ previsto: null, escolhas: [] })
  })
})
