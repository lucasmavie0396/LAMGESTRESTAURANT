import { describe, expect, it } from 'vitest'
import { colunas, rotaMenu } from './modelos'

describe('menus', () => {
  it('lê o endereço do menu', () => {
    const chave = 'a'.repeat(32)
    expect(rotaMenu(`/menu/${chave}`, '')).toEqual({ tipo: 'publico', chave, tv: false })
    expect(rotaMenu(`/menu/${chave}`, '?tv=1')).toEqual({ tipo: 'publico', chave, tv: true })
    expect(rotaMenu('/menu/imprimir/12', '')).toEqual({ tipo: 'imprimir', id: 12 })
    expect(rotaMenu('/menu/xyz', '')).toBeNull()
  })

  it('escolhe as colunas pelo modelo e pelo papel', () => {
    expect(colunas('Classico', 'A4')).toBe(1)
    expect(colunas('Escuro', 'A4')).toBe(2)
    expect(colunas('Fotografias', 'A4')).toBe(3)
    expect(colunas('Ecra', 'Ecra')).toBe(3)
  })
})
