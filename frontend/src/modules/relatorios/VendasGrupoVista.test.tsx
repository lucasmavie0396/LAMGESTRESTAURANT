import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { GrupoVendas, RelatorioVendasGrupo } from '../../types/api'
import { VendasGrupoVista } from './VendasGrupoVista'

const grupo = (nome: string, vendas: number, total: number, cruzado: string): GrupoVendas => ({
  id: { Bar: 1, Sala: 2, Esplanada: 3 }[nome] ?? 0, nome, totais: { vendas, total, semIva: total - 100, iva: 100, descontos: 0, media: total / vendas },
  metodos: [{ rotulo: 'Dinheiro', valor: total, quantidade: vendas }], cruzado: [{ rotulo: cruzado, valor: total, quantidade: vendas }],
  dias: [{ dia: '2026-12-21', total, pedidos: vendas }],
  produtos: Array.from({ length: 12 }, (_, i) => ({ codigo: `P${i}`, produto: `Prato ${nome} ${i}`, unidade: 'un', quantidade: 1, total: 50 })),
})
const relatorio = (agrupamento: 'Posto' | 'Zona', grupos: GrupoVendas[]): RelatorioVendasGrupo => ({
  desde: '2026-12-21', ate: '2026-12-22', agrupamento, grupos, totais: { vendas: 5, total: 2000, semIva: 1800, iva: 200, descontos: 0, media: 400 },
  opcoes: [{ id: 1, nome: 'Bar', escolhido: false }, { id: 2, nome: 'Sala', escolhido: false }, { id: 0, nome: 'Sem mesa', escolhido: false }], filtrado: false, totalGeral: 2000,
})
const todos = { escolhidos: null, aoEscolher: () => {} }

describe('vendas por posto e por zona', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('por posto: compara os postos, com a parte de cada um, as zonas e os 10 primeiros produtos', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/vendas-grupo': relatorio('Posto', [grupo('Bar', 3, 1500, 'Esplanada'), grupo('Sala', 2, 500, 'Sem mesa')]) })
    desenhar(<VendasGrupoVista desde="2026-12-21" ate="2026-12-22" agrupamento="Posto" {...todos} />)
    const quadro = (await screen.findByRole('heading', { name: 'Vendas por posto' })).closest('section')!
    expect(within(quadro).getByText('Bar').closest('tr')).toHaveTextContent('75%')
    expect(within(quadro).getByText('Total', { selector: 'td' }).closest('tr')).toHaveTextContent('100%')
    expect(screen.getByText('Esplanada')).toBeInTheDocument()
    expect(screen.getByText('Prato Bar 9')).toBeInTheDocument()
    expect(screen.queryByText('Prato Bar 10')).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Por dia' })).toBeInTheDocument()
    expect(pedidos[0].url).toContain('agrupamento=Posto')
  })

  it('escolher zonas: um toque acrescenta ou tira, «Todas» limpa, e o total diz que é parcial', async () => {
    const dados = { ...relatorio('Zona', [grupo('Bar', 5, 2000, 'Caixa'), { ...grupo('Sala', 0, 0, ''), produtos: [], dias: [], metodos: [], cruzado: [] }]), filtrado: true, totalGeral: 8000 }
    dados.opcoes = dados.opcoes.map((o) => ({ ...o, escolhido: o.id !== 0 }))
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/vendas-grupo': dados })
    const aoEscolher = vi.fn()
    desenhar(<VendasGrupoVista desde="2026-12-21" ate="2026-12-22" agrupamento="Zona" escolhidos="1,2" aoEscolher={aoEscolher} />)
    expect(await screen.findByRole('button', { name: 'Bar' })).toHaveAttribute('aria-pressed', 'true')
    expect(new URLSearchParams(pedidos[0].url.split('?')[1]).get('grupos')).toBe('1,2')
    expect(screen.getByRole('button', { name: 'Todas' })).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByRole('heading', { name: 'Vendas por zona (2 de 3)' })).toBeInTheDocument()
    expect(screen.getByText('Total das escolhidas').closest('tr')).toHaveTextContent('100%')
    expect(screen.getByText(/As zonas escolhidas são 25%/)).toBeInTheDocument()
    // Sem vendas: aparece na tabela, a zeros, mas sem quadro de detalhe.
    expect(screen.getByRole('cell', { name: 'Sala' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: /^Sala/ })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Sala' }))
    expect(aoEscolher).toHaveBeenLastCalledWith('1')
    fireEvent.click(screen.getByRole('button', { name: 'Sem mesa' })) // já são todas
    expect(aoEscolher).toHaveBeenLastCalledWith(null)
    fireEvent.click(screen.getByRole('button', { name: 'Todas' }))
    expect(aoEscolher).toHaveBeenLastCalledWith(null)
  })

  it('por zona, num só dia: sem o quadro por dia', async () => {
    servidorFalso({ 'GET /api/relatorios/vendas-grupo': relatorio('Zona', [grupo('Esplanada', 5, 2000, 'Bar')]) })
    desenhar(<VendasGrupoVista desde="2026-12-21" ate="2026-12-21" agrupamento="Zona" {...todos} />)
    expect(await screen.findByRole('heading', { name: 'Vendas por zona' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Por dia' })).not.toBeInTheDocument()
  })
})
