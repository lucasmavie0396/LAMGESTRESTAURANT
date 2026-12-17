import { describe, expect, it } from 'vitest'
import type { MenuGerado, SeccaoMenu } from '../../types/api'
import { blocosDoMenu, paginar, type Bloco, type Medidas } from './paginacao'

const item = (id: number, nome = `Produto ${id}`) => ({ id, nome, descricao: null, preco: 100, imagem: null })
const seccao = (id: number, nome: string, caminho: string[], n: number, primeiro = id * 100): SeccaoMenu =>
  ({ categoriaId: id, nome, descricao: null, caminho, itens: Array.from({ length: n }, (_, k) => item(primeiro + k)) })
const menu = (seccoes: SeccaoMenu[]): MenuGerado => ({
  id: 1, nome: 'Menu', titulo: null, rodape: null, modelo: 'Classico', papel: 'A4', mostrarDescricoes: true, mostrarFotografias: false,
  mostrarQr: false, estabelecimento: 'Restaurante', logotipo: null, simboloMoeda: 'MT', chavePublica: null, seccoes,
})
/** Títulos 30 px, subtítulos 20 px, produtos 20 px; sem espaços entre blocos (contas certas). */
const medidas = (blocos: Bloco[]): Medidas => ({
  alturas: blocos.map((b) => (b.tipo === 'titulo' ? 30 : 20)), espacoGrupo: 0, espacoSub: 0, fecho: 0,
})
const textos = (bs: Bloco[]) => bs.map((b) => (b.tipo === 'item' ? b.item.nome : b.tipo === 'titulo' || b.tipo === 'subtitulo' ? `${b.texto}${b.cont ? ' (cont.)' : ''}` : b.tipo))

describe('paginação dos menus', () => {
  it('a categoria principal aparece uma vez e as subcategorias por baixo', () => {
    const blocos = blocosDoMenu(menu([seccao(1, 'Entradas', [], 1), seccao(2, 'Grelhados', ['Pratos'], 1), seccao(3, 'Caril', ['Pratos'], 1)]))
    expect(textos(blocos)).toEqual(['Entradas', 'Produto 100', 'Pratos', 'Grelhados', 'Produto 200', 'Caril', 'Produto 300'])
    expect(blocos.map((b) => b.grupo)).toEqual([0, 0, 1, 1, 1, 1, 1])
  })

  it('enche as colunas e as páginas, repete o título com «(cont.)» e numa página nova também', () => {
    // 12 produtos de 20 px: 1 título (30) + 6 produtos (120) = 150 por coluna.
    const blocos = blocosDoMenu(menu([seccao(1, 'Pratos', [], 12)]))
    const r = paginar(blocos, medidas(blocos), { disponivel: () => 150, colunas: () => 1, rodape: 0 })
    expect(r.paginas).toHaveLength(2)
    expect(textos(r.paginas[0].colunas[0].blocos)).toEqual(['Pratos', ...Array.from({ length: 6 }, (_, k) => `Produto ${100 + k}`)])
    expect(textos(r.paginas[1].colunas[0].blocos)[0]).toBe('Pratos (cont.)')
    expect(textos(r.paginas[1].colunas[0].blocos)).toHaveLength(7)
  })

  it('um título nunca fica sozinho no fim da coluna: vai com 2 produtos', () => {
    // Coluna de 130 px: Entradas (30) + 4 produtos (80) = 110; sobram 20 px, que não chegam para «Pratos» com 2 produtos.
    const blocos = blocosDoMenu(menu([seccao(1, 'Entradas', [], 4), seccao(2, 'Pratos', [], 3)]))
    const r = paginar(blocos, medidas(blocos), { disponivel: () => 130, colunas: () => 2, rodape: 0 })
    const [a, b] = r.paginas[0].colunas
    expect(textos(a.blocos).at(-1)).toBe('Produto 103')
    expect(textos(b.blocos)[0]).toBe('Pratos')
  })

  it('o rodapé fica na última página; sem espaço, os últimos produtos passam para outra', () => {
    const blocos = blocosDoMenu(menu([seccao(1, 'Pratos', [], 6)]))
    // 30 + 6 × 20 = 150 cabe em 150, mas com o rodapé de 40 já não.
    const r = paginar(blocos, medidas(blocos), { disponivel: () => 150, colunas: () => 1, rodape: 40 })
    expect(r.paginas).toHaveLength(2)
    expect(r.paginas[1].colunas[0].altura + 40).toBeLessThanOrEqual(150)
  })

  it('equilibra as colunas da última página, mas um resto pequeno fica numa coluna só', () => {
    const muitos = blocosDoMenu(menu([seccao(1, 'Pratos', [], 20)]))
    const r = paginar(muitos, medidas(muitos), { disponivel: () => 1000, colunas: () => 2, rodape: 0 })
    const [a, b] = r.paginas[0].colunas
    expect(Math.abs(a.altura - b.altura)).toBeLessThanOrEqual(60)

    const poucos = blocosDoMenu(menu([seccao(1, 'Bebidas', [], 3)]))
    const s = paginar(poucos, medidas(poucos), { disponivel: () => 1000, colunas: () => 2, rodape: 0 })
    expect(s.paginas[0].colunas.filter((c) => c.blocos.length > 0)).toHaveLength(1)
  })

  it('no tríptico a primeira página tem 2 colunas (a terceira é a capa)', () => {
    const blocos = blocosDoMenu(menu([seccao(1, 'Pratos', [], 30)]))
    const r = paginar(blocos, medidas(blocos), { disponivel: () => 200, colunas: (p) => (p === 0 ? 2 : 3), rodape: 0 })
    expect(r.paginas[0].colunas).toHaveLength(2)
    expect(r.paginas[1].colunas.length).toBeLessThanOrEqual(3)
    const todos = r.paginas.flatMap((p) => p.colunas.flatMap((c) => c.blocos)).filter((b) => b.tipo === 'item')
    expect(todos).toHaveLength(30)
  })
})
