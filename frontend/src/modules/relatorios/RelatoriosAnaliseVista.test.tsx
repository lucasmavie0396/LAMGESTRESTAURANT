import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen } from '@testing-library/react'
import { ComparacaoVista, CustoRealVista, EngenhariaMenuVista } from './RelatoriosAnaliseVista'
import { desenhar, servidorFalso } from '../../testes/servidorFalso'
import type { RelatorioComparacao, RelatorioCustoReal, RelatorioEngenhariaMenu } from '../../types/api'

const prato = (produtoId: number, produto: string, classe: RelatorioEngenhariaMenu['produtos'][number]['classe'], margem: number) => ({
  produtoId, codigo: `P${produtoId}`, produto, categoria: 'Pratos', quantidade: 10, receita: 1000, custo: 1000 - margem, margem,
  margemUnitaria: margem / 10, mixPercentagem: 25, mixMinimo: 17.5, margemMediaCategoria: 20, classe,
})

const engenharia: RelatorioEngenhariaMenu = {
  desde: '2026-12-01', ate: '2026-12-16', receita: 4000, margem: 700, metodologia: 'Método.',
  produtos: [prato(1, 'Frango grelhado', 'Estrela', 400), prato(2, 'Matapa', 'Cao', 50), prato(3, 'Prato do dia', 'SemCusto', 1000)],
  porClasse: [
    { classe: 'Estrela', produtos: 1, quantidade: 10, receita: 1000, margem: 400 },
    { classe: 'Cao', produtos: 1, quantidade: 10, receita: 1000, margem: 50 },
    { classe: 'SemCusto', produtos: 1, quantidade: 10, receita: 1000, margem: 1000 },
  ],
}

const linha = (rotulo: string, actual: number, anterior: number) => ({
  rotulo, actual, anterior, variacao: actual - anterior, variacaoPercentagem: anterior === 0 ? null : Math.round(((actual - anterior) / anterior) * 1000) / 10,
  quantidadeActual: 0, quantidadeAnterior: 0,
})

const comparacao: RelatorioComparacao = {
  desde: '2026-12-16', ate: '2026-12-16', desdeAnterior: '2025-12-16', ateAnterior: '2025-12-16', base: 'AnoAnterior', metodologia: 'Método.',
  indicadores: [
    linha('Vendas', 12000, 10000), linha('Contas pagas', 40, 50), linha('Valor médio por conta', 300, 200), linha('Margem estimada', 5000, 4000),
    { ...linha('Margem (%)', 41.7, 40), variacaoPercentagem: null }, linha('Descontos', 100, 50),
  ],
  porCategoria: [linha('Pratos', 9000, 7000)], porTipo: [linha('Mesa', 12000, 10000)], porMetodo: [linha('Dinheiro', 12000, 10000)],
  produtos: [linha('Frango grelhado', 4500, 0)],
}

const custo: RelatorioCustoReal = {
  desde: '2026-12-01', ate: '2026-12-16', armazem: null, receita: 10000, custoTeorico: 3000, custoReal: 3200, desvio: 200,
  custoTeoricoPercentagem: 30, custoRealPercentagem: 32, inventariosConfirmados: 0, artigosContados: 0, metodologia: 'Método.',
  artigos: [
    {
      artigoId: 1, codigo: 'A1', artigo: 'Farinha', unidade: 'kg', teorico: 6, perdas: 1, inventario: 2, ajustes: 0, real: 9, desvio: 3, desvioPercentagem: 50,
      valorTeorico: 300, valorPerdas: 50, valorInventario: 100, valorAjustes: 0, valorReal: 450, valorDesvio: 150, contado: false,
    },
    {
      artigoId: 2, codigo: 'A2', artigo: 'Óleo', unidade: 'l', teorico: 4, perdas: 0, inventario: 0, ajustes: 0, real: 4, desvio: 0, desvioPercentagem: 0,
      valorTeorico: 200, valorPerdas: 0, valorInventario: 0, valorAjustes: 0, valorReal: 200, valorDesvio: 0, contado: false,
    },
  ],
}

describe('relatórios de análise', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('engenharia do menu: classes com o que fazer, filtro pela classe e aviso dos pratos sem custo', async () => {
    servidorFalso({ 'GET /api/relatorios/engenharia-menu': engenharia })
    desenhar(<EngenhariaMenuVista desde="2026-12-01" ate="2026-12-16" />)
    expect(await screen.findByText('Frango grelhado')).toBeInTheDocument()
    expect(screen.getByText(/manter e destacar/)).toBeInTheDocument()
    expect(screen.getByText(/1 prato\(s\) sem custo/)).toBeInTheDocument()
    expect(screen.getByText('Pratos (3)')).toBeInTheDocument()
    // Clicar no cartão «Cão» mostra só os cães.
    fireEvent.click(screen.getByRole('button', { name: /Cão/ }))
    expect(screen.getByText('Pratos (1)')).toBeInTheDocument()
    expect(screen.queryByText('Frango grelhado')).not.toBeInTheDocument()
    expect(screen.getByText('Matapa')).toBeInTheDocument()
  })

  it('comparação: pede a base escolhida e mostra a variação (a margem em pontos, o produto novo)', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/comparacao': comparacao })
    desenhar(<ComparacaoVista desde="2026-12-16" ate="2026-12-16" base="AnoAnterior" />)
    expect(await screen.findByText('Indicadores')).toBeInTheDocument()
    expect(pedidos[0].url).toContain('base=AnoAnterior')
    expect(screen.getAllByText('+20,0%').length).toBeGreaterThan(0)
    expect(screen.getByText(/\+1,7 p\.p\./)).toBeInTheDocument()
    expect(screen.getByText('novo')).toBeInTheDocument()
    // Descontos a subir ficam a vermelho; vendas a subir a verde.
    expect(screen.getByText('+100,0%')).toHaveClass('text-red-700')
  })

  it('custo teórico e real: avisa sem inventário e filtra só os artigos com desvio', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/relatorios/custo-real': custo })
    desenhar(<CustoRealVista desde="2026-12-01" ate="2026-12-16" armazemId={3} />)
    expect(await screen.findByText('Farinha')).toBeInTheDocument()
    expect(pedidos[0].url).toContain('armazemId=3')
    expect(screen.getByText(/Não há inventários confirmados/)).toBeInTheDocument()
    expect(screen.getByText('Óleo')).toBeInTheDocument()
    fireEvent.click(screen.getByLabelText('Só com desvio'))
    expect(screen.queryByText('Óleo')).not.toBeInTheDocument()
    expect(screen.getByText('Por artigo (1)')).toBeInTheDocument()
  })
})
