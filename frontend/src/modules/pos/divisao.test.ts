import { describe, expect, it } from 'vitest'
import { guardarPartes, partesGuardadas, valorParte, valorUltimaParte } from './divisao'

describe('dividir em partes iguais', () => {
  it('as primeiras partes arredondam para baixo e a última fica com os cêntimos', () => {
    expect(valorParte(1000, 3)).toBe(333.33)
    expect(valorUltimaParte(1000, 3)).toBe(333.34)
    expect(valorParte(901, 2)).toBe(450.5)
    expect(valorUltimaParte(901, 2)).toBe(450.5)
    expect(valorParte(10.01, 4)).toBe(2.5)
    expect(valorUltimaParte(10.01, 4)).toBe(2.51)
  })

  it('com uma parte paga-se o que está em dívida', () => {
    expect(valorParte(666.67, 1)).toBe(666.67)
    expect(valorUltimaParte(666.67, 1)).toBe(666.67)
    // Depois de pagar 333,33 de 1000 em 3 partes: faltam 666,67 em 2 partes.
    expect(valorParte(666.67, 2)).toBe(333.33)
    expect(valorUltimaParte(666.67, 2)).toBe(333.34)
  })

  it('guarda as partes que faltam por conta', () => {
    guardarPartes(7, 2)
    expect(partesGuardadas(7)).toBe(2)
    guardarPartes(7, null)
    expect(partesGuardadas(7)).toBeNull()
  })
})
