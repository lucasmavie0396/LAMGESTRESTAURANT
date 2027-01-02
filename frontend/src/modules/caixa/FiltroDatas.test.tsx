import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen } from '@testing-library/react'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import { nomeComDatas, textoDatas } from './datasFiltro'
import { HistoricoDias } from './DiaOperacao'
import { Historico } from './PaginaCaixa'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ tem: () => true }) }))

const sessao = (id: number) => ({ id, terminal: `Posto ${id}`, estado: 'Fechada', abertaPor: 'Ana', abertaEmUtc: '2026-12-10T08:00:00Z', fechadaEmUtc: '2026-12-10T18:00:00Z', fundoInicial: 0, totalDiferenca: 0 })
const dia = (id: number) => ({ id, data: '2026-12-10', estado: 'Fechado', numero: `FD-${id}`, abertoPor: 'Ana', abertoEmUtc: '2026-12-10T06:00:00Z', fechadoPor: 'Ana', fechadoEmUtc: '2026-12-10T20:00:00Z', caixas: 1, caixasAbertos: 0, rowVersion: 'A' })
const escrever = (rotulo: string, valor: string) => fireEvent.change(screen.getByLabelText(rotulo), { target: { value: valor } })

describe('filtro de datas dos históricos do Caixa', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it.each([
    ['sessões', '/api/caixa/sessoes', <Historico />, sessao, 'Posto 1', 'Sem sessões de caixa nestas datas.'],
    ['dias', '/api/caixa/dias', <HistoricoDias />, dia, 'FD-1', 'Sem dias de operação nestas datas.'],
  ] as const)('%s: começa com tudo, filtra, volta à página 1 e limpa', async (_, url, ecra, linha, texto, vazio) => {
    const { pedidos } = servidorFalso({ [`GET ${url}`]: (p: { url: string }) => (p.url.includes('ate=2026-12-05') ? { itens: [], total: 0 } : { itens: [linha(1)], total: 45 }) })
    const ultimo = () => pedidos.at(-1)?.url
    desenhar(<AvisosProvider>{ecra}</AvisosProvider>)
    expect(await screen.findByText(texto)).toBeInTheDocument()
    expect(ultimo()).toBe(`${url}?pagina=1&tamanho=20`)

    fireEvent.click(screen.getByRole('button', { name: /seguinte/i }))
    await vi.waitFor(() => expect(ultimo()).toContain('pagina=2'))
    escrever('De', '2026-12-01')
    await vi.waitFor(() => expect(ultimo()).toBe(`${url}?desde=2026-12-01&pagina=1&tamanho=20`))

    const antes = pedidos.length
    escrever('Até', '0002-12-05') // ano ainda a meio
    escrever('Até', '2026-11-05') // antes do «De»
    expect(screen.getByRole('alert')).toHaveTextContent('posterior')
    expect(pedidos).toHaveLength(antes)

    escrever('Até', '2026-12-05')
    expect(await screen.findByText(vazio)).toBeInTheDocument()
    expect(ultimo()).toBe(`${url}?desde=2026-12-01&ate=2026-12-05&pagina=1&tamanho=20`)
    fireEvent.click(screen.getByRole('button', { name: 'Limpar datas' }))
    expect(await screen.findByText(texto)).toBeInTheDocument()
    expect(ultimo()).toBe(`${url}?pagina=1&tamanho=20`)
    expect(screen.queryByRole('button', { name: 'Limpar datas' })).not.toBeInTheDocument()
  })

  it('a lista exportada diz as datas escolhidas', () => {
    expect(textoDatas({ desde: '', ate: '' })).toBeNull()
    expect(textoDatas({ desde: '2026-12-01', ate: '2026-12-05' })).toMatch(/^De .*2026 a .*2026$/)
    expect(textoDatas({ desde: '', ate: '2026-12-05' })).toMatch(/^Até /)
    expect(nomeComDatas('dias-operacao', { desde: '2026-12-01', ate: '' })).toBe('dias-operacao_de-2026-12-01')
  })
})
