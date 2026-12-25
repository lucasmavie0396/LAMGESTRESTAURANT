import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, screen, within } from '@testing-library/react'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { GrupoVendas, RelatorioVendasGrupo } from '../../types/api'
import { VendasGrupoVista } from './VendasGrupoVista'

const grupo = (nome: string, vendas: number, total: number, cruzado: string): GrupoVendas => ({
  nome, totais: { vendas, total, semIva: total - 100, iva: 100, descontos: 0, media: total / vendas },
  metodos: [{ rotulo: 'Dinheiro', valor: total, quantidade: vendas }], cruzado: [{ rotulo: cruzado, valor: total, quantidade: vendas }],
  dias: [{ dia: '2026-12-21', total, pedidos: vendas }],
  produtos: Array.from({ length: 12 }, (_, i) => ({ codigo: `P${i}`, produto: `Prato ${nome} ${i}`, unidade: 'un', quantidade: 1, total: 50 })),
})
const relatorio = (agrupamento: 'Posto' | 'Zona', grupos: GrupoVendas[]): RelatorioVendasGrupo => ({
  desde: '2026-12-21', ate: '2026-12-22', agrupamento, grupos, totais: { vendas: 5, total: 2000, semIva: 1800, iva: 200, descontos: 0, media: 400 },
})

describe('vendas por posto e por zona', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('por posto: compara os postos, com a parte de cada um, as zonas e os 10 primeiros produtos', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/vendas-grupo': relatorio('Posto', [grupo('Bar', 3, 1500, 'Esplanada'), grupo('Sala', 2, 500, 'Sem mesa')]) })
    desenhar(<VendasGrupoVista desde="2026-12-21" ate="2026-12-22" agrupamento="Posto" />)
    const quadro = (await screen.findByRole('heading', { name: 'Vendas por posto' })).closest('section')!
    expect(within(quadro).getByText('Bar').closest('tr')).toHaveTextContent('75%')
    expect(within(quadro).getByText('Total', { selector: 'td' }).closest('tr')).toHaveTextContent('100%')
    expect(screen.getByText('Esplanada')).toBeInTheDocument()
    expect(screen.getByText('Prato Bar 9')).toBeInTheDocument()
    expect(screen.queryByText('Prato Bar 10')).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Por dia' })).toBeInTheDocument()
    expect(pedidos[0].url).toContain('agrupamento=Posto')
  })

  it('por zona, num só dia: sem o quadro por dia', async () => {
    servidorFalso({ 'GET /api/relatorios/vendas-grupo': relatorio('Zona', [grupo('Esplanada', 5, 2000, 'Bar')]) })
    desenhar(<VendasGrupoVista desde="2026-12-21" ate="2026-12-21" agrupamento="Zona" />)
    expect(await screen.findByRole('heading', { name: 'Vendas por zona' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Por dia' })).not.toBeInTheDocument()
  })
})
