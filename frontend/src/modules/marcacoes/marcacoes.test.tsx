import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, RespostaHttp, servidorFalso, type Rotas } from '../../testes/servidorFalso'
import type { MarcacaoAgenda, Profissional } from '../../types/api'
import { localParaUtc, somarDias } from '../../utils/datas'
import { atende, ausenciasDoDia, inicioSemana, limitesDoDia } from './agenda'
import { PaginaMarcacoes } from './PaginaMarcacoes'

vi.mock('../../contexts/TempoRealContext', () => ({ useEvento: () => {} }))
const permissoes = vi.hoisted(() => ({ lista: [] as string[] }))
vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ utilizador: { id: 1 }, tem: (p: string) => permissoes.lista.includes(p) }) }))

/** Segunda-feira no futuro: as horas da grelha nunca estão passadas. */
const DIA = somarDias(inicioSemana(new Date().toISOString().slice(0, 10)), 14)
const ANA: Profissional = {
  id: 1, nome: 'Ana', funcionarioId: null, ordem: 1, activo: true, servicos: [], rowVersion: 'AA==',
  horarios: [{ diaSemana: 1, inicio: '09:00', fim: '12:30', pausaInicio: '10:00', pausaFim: '10:30' }],
}
const marcacao = (dados: Partial<MarcacaoAgenda> = {}): MarcacaoAgenda => ({
  id: 7, clienteId: null, nomeCliente: 'Marta', telefone: '84 000 0000', inicioUtc: localParaUtc(DIA, '11:00'), fimUtc: localParaUtc(DIA, '11:30'), estado: 'Pendente',
  observacoes: null, motivoCancelamento: null, totalPrevisto: 600, pedidoId: null, pedidoNumero: null, pedidoEstado: null, rowVersion: 'BB==',
  servicos: [{
    id: 70, produtoId: 5, servico: 'Corte', precoPrevisto: 600, profissionalId: 1, profissional: 'Ana', profissionalEscolhido: true, lugarId: 3, lugar: 'Cadeira 1',
    inicioUtc: localParaUtc(DIA, '11:00'), fimUtc: localParaUtc(DIA, '11:30'),
  }],
  ...dados,
})

function abrir(rotas: Rotas = {}, quais = ['marcacoes.gerir', 'pos.usar']) {
  permissoes.lista = quais
  const servidor = servidorFalso({
    'GET /api/agenda/servicos': [{ id: 50, produtoId: 5, nome: 'Corte', categoria: 'Cabelo', preco: 600, duracaoMinutos: 30, activo: true, lugares: [] }],
    'GET /api/agenda/profissionais': [ANA],
    'GET /api/agenda/lugares': [{ id: 3, nome: 'Cadeira 1', zonaId: 1, zonaNome: 'Salão' }],
    'GET /api/agenda/ausencias': [],
    'GET /api/marcacoes': [marcacao()],
    'POST /api/marcacoes/vagas': [{ inicioUtc: localParaUtc(DIA, '09:00'), fimUtc: localParaUtc(DIA, '09:30'), profissionais: ['Ana'] }],
    ...rotas,
  })
  desenhar(<AvisosProvider><PaginaMarcacoes /></AvisosProvider>)
  return servidor
}
const irParaODia = async () => {
  fireEvent.change(screen.getByLabelText('Dia'), { target: { value: DIA } })
  await screen.findByRole('button', { name: /^Marta, Corte, 11:00/ })
}

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('contas da agenda', () => {
  it('horas visíveis: do horário às marcações fora dele, arredondadas à hora', () => {
    expect(limitesDoDia(DIA, [ANA], [])).toEqual({ inicio: 540, fim: 780 })
    const tarde = marcacao()
    tarde.servicos[0].inicioUtc = localParaUtc(DIA, '17:45')
    tarde.servicos[0].fimUtc = localParaUtc(DIA, '18:15')
    expect(limitesDoDia(DIA, [ANA], [tarde])).toEqual({ inicio: 540, fim: 1140 })
    // As canceladas não alargam a agenda; num dia de folga mostra-se das 8h às 18h.
    expect(limitesDoDia(somarDias(DIA, 1), [ANA], [{ ...tarde, estado: 'Cancelada' }])).toEqual({ inicio: 480, fim: 1080 })
  })

  it('atende dentro do horário e fora da pausa; a ausência de vários dias corta-se ao dia', () => {
    expect([530, 540, 600, 629, 630, 749, 750].map((m) => atende(ANA, DIA, m))).toEqual([false, true, false, false, true, true, false])
    const ferias = { id: 1, profissionalId: 1, profissional: 'Ana', inicioUtc: localParaUtc(somarDias(DIA, -2), '00:00'), fimUtc: localParaUtc(DIA, '10:00'), motivo: null }
    expect(ausenciasDoDia([ferias], 1, DIA)).toMatchObject([{ de: 0, ate: 600 }])
    expect(ausenciasDoDia([ferias], 1, somarDias(DIA, 1))).toEqual([])
    // Domingo pertence à semana que começou na segunda anterior.
    expect(inicioSemana('2026-12-20')).toBe('2026-12-14')
  })
})

describe('página das marcações', () => {
  it('tocar numa hora livre marca com esse profissional e essa hora; o conflito fica à vista e a chave mantém-se', async () => {
    let tentativas = 0
    const { pedidos } = abrir({
      'POST /api/marcacoes': () => (++tentativas === 1 ? new RespostaHttp(409, { title: 'Conflito', detail: 'Ana já tem uma marcação nesse horário.' }) : marcacao({ id: 8 })),
    })
    await irParaODia()
    expect(screen.getByRole('button', { name: 'Marcar com Ana às 10:00' })).toHaveProperty('disabled', true) // pausa
    fireEvent.click(screen.getByRole('button', { name: 'Marcar com Ana às 11:30' }))
    const ficha = within(await screen.findByRole('dialog', { name: 'Nova marcação' }))
    fireEvent.change(ficha.getByLabelText('Nome do cliente'), { target: { value: 'Rui' } })
    fireEvent.change(ficha.getByLabelText('Serviço 1'), { target: { value: '5' } })
    expect(ficha.getByText('Acaba às 12:00')).toBeTruthy()
    fireEvent.click(await ficha.findByRole('button', { name: '09:00' }))
    fireEvent.click(ficha.getByRole('button', { name: 'Guardar' }))
    expect(await ficha.findByText('Ana já tem uma marcação nesse horário.')).toBeTruthy()
    fireEvent.click(ficha.getByRole('button', { name: 'Guardar' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    const enviados = pedidos.filter((p) => p.metodo === 'POST' && p.url === '/api/marcacoes')
    expect(enviados).toHaveLength(2)
    expect(enviados[0].corpo).toEqual({
      clienteId: null, nomeCliente: 'Rui', telefone: null, inicioUtc: localParaUtc(DIA, '09:00'), observacoes: null, foraHorario: false, rowVersion: null,
      servicos: [{ produtoId: 5, profissionalId: 1, lugarId: null, duracaoMinutos: null }],
    })
    expect(enviados[0].cabecalhos['Idempotency-Key']).toBeTruthy()
    expect(enviados[1].cabecalhos['Idempotency-Key']).toBe(enviados[0].cabecalhos['Idempotency-Key'])
  })

  it('abre a marcação: cancelar pede o motivo; a falta só aparece depois da hora', async () => {
    const { pedidos } = abrir({ 'POST /api/marcacoes/7/estado': marcacao({ estado: 'Cancelada', motivoCancelamento: 'Adoeceu' }) })
    await irParaODia()
    fireEvent.click(screen.getByRole('button', { name: /^Marta, Corte/ }))
    const ficha = within(await screen.findByRole('dialog', { name: 'Marta' }))
    expect(ficha.getByRole('button', { name: 'Chegou: abrir conta' })).toBeTruthy()
    expect(ficha.queryByRole('button', { name: 'Faltou' })).toBeNull()
    fireEvent.click(ficha.getByRole('button', { name: 'Cancelar marcação' }))
    const motivo = within(await screen.findByRole('dialog', { name: 'Cancelar marcação de Marta' }))
    fireEvent.change(motivo.getByLabelText('Motivo (obrigatório)'), { target: { value: 'Adoeceu' } })
    fireEvent.click(motivo.getByRole('button', { name: 'Cancelar marcação' }))
    expect(await screen.findByText('Adoeceu')).toBeTruthy()
    expect(pedidos.find((p) => p.url.endsWith('/estado'))!.corpo).toEqual({ estado: 'Cancelada', motivo: 'Adoeceu', rowVersion: 'BB==' })
  })

  it('sem serviços nem profissionais explica o que falta e não deixa marcar; preparar só com a permissão', async () => {
    abrir({ 'GET /api/agenda/servicos': [], 'GET /api/agenda/profissionais': [], 'GET /api/marcacoes': [] })
    expect(await screen.findByText('A agenda ainda não está preparada')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Nova marcação' })).toHaveProperty('disabled', true)
    expect(screen.queryByRole('button', { name: 'Serviços e profissionais' })).toBeNull()
  })

  it('cria um profissional com o horário da semana', async () => {
    const { pedidos } = abrir({ 'GET /api/agenda/funcionarios': [], 'POST /api/agenda/profissionais': ANA }, ['marcacoes.preparar'])
    fireEvent.click(await screen.findByRole('button', { name: 'Novo profissional' }))
    const ficha = within(await screen.findByRole('dialog', { name: 'Novo profissional' }))
    fireEvent.change(ficha.getByLabelText('Nome'), { target: { value: 'Rosa' } })
    for (const d of ['Terça', 'Quarta', 'Quinta', 'Sexta']) fireEvent.click(ficha.getByLabelText(d))
    fireEvent.change(ficha.getByLabelText('Segunda: entrada'), { target: { value: '10:00' } })
    fireEvent.change(ficha.getByLabelText('Segunda: início da pausa'), { target: { value: '' } })
    fireEvent.change(ficha.getByLabelText('Segunda: fim da pausa'), { target: { value: '' } })
    fireEvent.click(ficha.getByLabelText('Sábado'))
    fireEvent.click(ficha.getByRole('button', { name: 'Guardar' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toMatchObject({
      nome: 'Rosa', servicos: [], horarios: [1, 6].map((diaSemana) => ({ diaSemana, inicio: '10:00', fim: '17:00', pausaInicio: null, pausaFim: null })),
    })
  })
})
