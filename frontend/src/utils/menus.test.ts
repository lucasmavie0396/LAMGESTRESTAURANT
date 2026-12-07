import { describe, expect, it } from 'vitest'
import { alternarCategoria, ascendentes, categoriasVisiveis, descendentes } from './menus'

// Pratos(1) → Mariscos(2), Carnes(3) → Grelhados(4); Bebidas(5)
const arvore = [
  { id: 1, categoriaPaiId: null },
  { id: 2, categoriaPaiId: 1 },
  { id: 3, categoriaPaiId: 1 },
  { id: 4, categoriaPaiId: 3 },
  { id: 5, categoriaPaiId: null },
]

describe('categorias do menu', () => {
  it('encontra as de baixo e as de cima', () => {
    expect(descendentes(arvore, 1).sort()).toEqual([1, 2, 3, 4])
    expect(ascendentes(arvore, 4)).toEqual([3, 1])
    expect(ascendentes(arvore, 5)).toEqual([])
  })

  it('marcar uma categoria marca as de baixo e as de cima', () => {
    expect(alternarCategoria(arvore, [], 1, true)).toEqual([1, 2, 3, 4])
    expect(alternarCategoria(arvore, [5], 4, true)).toEqual([1, 3, 4, 5])
  })

  it('desmarcar tira a categoria com as de baixo, e mantém as de cima', () => {
    expect(alternarCategoria(arvore, [1, 2, 3, 4, 5], 3, false)).toEqual([1, 2, 5])
  })

  it('uma subcategoria sem a categoria de cima não aparece', () => {
    expect([...categoriasVisiveis(arvore, [2, 3, 4, 5])].sort()).toEqual([5])
    expect([...categoriasVisiveis(arvore, [1, 3, 4])].sort()).toEqual([1, 3, 4])
  })
})
