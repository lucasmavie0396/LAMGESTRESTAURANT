import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import { AvisosProvider } from '../contexts/AvisosContext'
import { desenhar, servidorFalso } from '../testes/servidorFalso'
import type { TipoDocumentoRelatorio } from '../types/api'
import { EVENTO_PDF } from '../utils/pdfDocumento'
import { DialogoImprimir } from './DialogoImprimir'

const documento = { titulo: 'Vendas', linhas: [{ texto: 'Linha' }] }
const pronto = { url: '/api/impressao/pdf/1', titulo: 'Vendas', impressora: '' }
const preparar = (destinos: unknown = null) => servidorFalso({
  'GET /api/relatorios/impressoras': [{ id: 7, nome: 'Escritório', funcao: 'Caixa', larguraPapelMm: 210, modo: 'Directo' }],
  'GET /api/configuracoes/publicas': { destinos },
  'GET /api/relatorios/documento': documento,
  'POST /api/impressao/pdf': pronto,
})
const abrir = (tipo: TipoDocumentoRelatorio, aoFechar = vi.fn()) => {
  desenhar(<AvisosProvider><DialogoImprimir tipos={[tipo]} desde="2026-12-01" ate="2026-12-02" sessaoId={1} aoFechar={aoFechar} /></AvisosProvider>)
  return aoFechar
}

describe('imprimir relatórios', () => {
  beforeEach(() => localStorage.clear())
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('por omissão sai em PDF A4 gerado no servidor, sem a impressão do Windows', async () => {
    const { pedidos } = preparar()
    const recebido = vi.fn()
    window.addEventListener(EVENTO_PDF, recebido, { once: true })
    const aoFechar = abrir('Vendas')
    expect(screen.getByRole('radio', { name: /Ficheiro PDF/ })).toBeChecked()
    fireEvent.click(screen.getByRole('button', { name: 'Imprimir' }))
    await waitFor(() => expect(aoFechar).toHaveBeenCalled())
    expect(pedidos.find((p) => p.url === '/api/impressao/pdf')?.corpo).toEqual({ documento, larguraPapelMm: 210 })
    expect((recebido.mock.calls[0][0] as CustomEvent).detail).toEqual(pronto)
    expect(document.querySelector('iframe')).toBeNull()
  })

  it('vendas por zona: leva só as zonas escolhidas e avisa', async () => {
    const { pedidos } = preparar()
    const aoFechar = vi.fn()
    desenhar(<AvisosProvider><DialogoImprimir tipos={['VendasPorZona', 'VendasPorPosto']} desde="2026-12-01" ate="2026-12-02" grupos={{ tipos: ['VendasPorZona'], ids: '3,0' }} aoFechar={aoFechar} /></AvisosProvider>)
    expect(screen.getByText('Só as zonas escolhidas no relatório.')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Imprimir' }))
    await waitFor(() => expect(aoFechar).toHaveBeenCalled())
    const url = pedidos.find((p) => p.url.startsWith('/api/relatorios/documento?'))!.url
    expect(new URLSearchParams(url.split('?')[1]).get('grupos')).toBe('3,0')
    // Outro documento: o filtro não se aplica.
    fireEvent.change(screen.getByLabelText('Documento'), { target: { value: 'VendasPorPosto' } })
    expect(screen.queryByText(/escolhidas no relatório/)).not.toBeInTheDocument()
  })

  it('respeita a impressora configurada para os relatórios', async () => {
    preparar({ relatorios: { impressoraId: 7, papel: null } })
    abrir('Vendas')
    await waitFor(() => expect(screen.getByRole('radio', { name: /Escritório/ })).toBeChecked())
  })

  it('o fecho de caixa continua na impressora do posto e a escolha de PDF fica guardada', async () => {
    preparar()
    const aoFechar = abrir('FechoCaixa')
    expect(screen.getByRole('radio', { name: /Impressora deste computador/ })).toBeChecked()
    fireEvent.click(screen.getByRole('radio', { name: /Ficheiro PDF/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Imprimir' }))
    await waitFor(() => expect(aoFechar).toHaveBeenCalled())
    cleanup()
    abrir('FechoCaixa')
    expect(screen.getByRole('radio', { name: /Ficheiro PDF/ })).toBeChecked()
  })
})
