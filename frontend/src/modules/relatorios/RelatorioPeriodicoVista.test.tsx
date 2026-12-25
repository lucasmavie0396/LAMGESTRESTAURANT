import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { RelatorioPeriodico } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { numeracao } from './formato'
import { RelatorioPeriodicoVista } from './RelatorioPeriodicoVista'

const linha = { anulados: 0, soma: true }
const resumido: RelatorioPeriodico = {
  desde: '2026-12-21', ate: '2026-12-22', detalhado: false, cortado: false,
  total: { documentos: 4, semIva: 1500, iva: 240, total: 1740 },
  dias: [
    {
      dia: '2026-12-21', total: { documentos: 3, semIva: 500, iva: 80, total: 580 }, documentos: [],
      linhas: [
        { ...linha, serie: 'VD', quantidade: 2, primeiro: 'VD-2026-000001', ultimo: 'VD-2026-000002', semIva: 1000, iva: 160, total: 1160 },
        { ...linha, serie: 'NC', quantidade: 1, primeiro: 'NC-2026-000001', ultimo: 'NC-2026-000001', semIva: -500, iva: -80, total: -580 },
        { serie: 'RC', soma: false, quantidade: 1, anulados: 1, primeiro: 'RC-2026-000001', ultimo: 'RC-2026-000002', semIva: 0, iva: 0, total: 870 },
      ],
    },
    {
      dia: '2026-12-22', total: { documentos: 1, semIva: 1000, iva: 160, total: 1160 }, documentos: [],
      linhas: [{ ...linha, serie: 'FT', quantidade: 1, primeiro: 'FT-2026-000001', ultimo: 'FT-2026-000001', semIva: 1000, iva: 160, total: 1160 }],
    },
  ],
}

describe('Relatório Periódico', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('um quadro por dia, com o recibo fora da soma, e a soma de todos os dias', async () => {
    servidorFalso({ 'GET /api/relatorios/periodico': resumido })
    const mudar = vi.fn()
    desenhar(<RelatorioPeriodicoVista desde="2026-12-21" ate="2026-12-22" detalhado={false} aoMudarDetalhado={mudar} />)

    const segunda = (await screen.findByText('Segunda-feira')).closest('section')!
    expect(within(segunda).getByText('VD-2026-000001 a 000002')).toBeInTheDocument()
    expect(within(segunda).getByText('Notas de crédito').closest('tr')).toHaveClass('text-red-700')
    const recibo = within(segunda).getByText('Recibos').closest('tr')!
    expect(within(recibo).getAllByText('—')).toHaveLength(2)
    expect(within(recibo).getByText('anulados')).toBeInTheDocument()
    expect(within(segunda).getByText('Total facturado do dia').closest('tr')).toHaveTextContent(formatarMoeda(580).replace(/\s/g, ' '))
    expect(screen.getByText('Terça-feira')).toBeInTheDocument()

    const soma = screen.getByText('Total do período').closest('tr')!
    for (const v of [1500, 240, 1740]) expect(soma).toHaveTextContent(formatarMoeda(v).replace(/\s/g, ' '))
    fireEvent.click(screen.getByRole('radio', { name: 'Detalhado' }))
    expect(mudar).toHaveBeenCalledWith(true)
  })

  it('detalhado: documento a documento, com o que a nota corrige e os anulados sem valor', async () => {
    const doc = { dataUtc: '2026-12-21T10:00:00Z', cliente: 'Consumidor final', referencia: null, soma: true, anulado: false, semIva: 1000, iva: 160, total: 1160 }
    const { pedidos } = servidorFalso({
      'GET /api/relatorios/periodico': {
        ...resumido, detalhado: true, cortado: true,
        dias: [{
          ...resumido.dias[0], documentos: [
            { ...doc, serie: 'VD', numero: 'VD-2026-000001' },
            { ...doc, serie: 'NC', numero: 'NC-2026-000001', referencia: 'VD-2026-000001', semIva: -500, iva: -80, total: -580 },
            { ...doc, serie: 'RC', numero: 'RC-2026-000002', referencia: 'FT-2026-000009', soma: false, anulado: true, total: 870 },
          ],
        }],
      },
    })
    desenhar(<RelatorioPeriodicoVista desde="2026-12-21" ate="2026-12-22" detalhado aoMudarDetalhado={() => {}} />)
    expect((await screen.findByText('NC-2026-000001')).closest('tr')).toHaveTextContent('corrige VD-2026-000001')
    const anulado = screen.getByText('Anulado').closest('tr')!
    expect(anulado).toHaveTextContent('paga FT-2026-000009')
    expect(anulado).not.toHaveTextContent('870')
    expect(screen.getByText(/primeiros 5000 documentos/)).toBeInTheDocument()
    expect(pedidos[0].url).toContain('detalhado=true')
  })

  it('numeração: encurta o último número só dentro da mesma série e ano', () => {
    expect(numeracao('VD-2026-000001', 'VD-2026-000001')).toBe('VD-2026-000001')
    expect(numeracao('VD-2026-000001', 'VD-2026-000038')).toBe('VD-2026-000001 a 000038')
    expect(numeracao('VD-2026-000900', 'VD-2027-000003')).toBe('VD-2026-000900 a VD-2027-000003')
  })
})
