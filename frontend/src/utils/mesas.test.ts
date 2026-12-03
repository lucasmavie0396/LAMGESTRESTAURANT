import { describe, expect, it } from 'vitest'
import { mesasDoPosto, zonaNoPosto } from './mesas'

describe('zonas por posto', () => {
  const zonas = [{ id: 1, postos: [] }, { id: 2, postos: [5] }, { id: 3, postos: [6, 7] }]
  const mesas = [{ id: 10, zonaId: 1 }, { id: 20, zonaId: 2 }, { id: 30, zonaId: 3 }]

  it('zona sem postos aparece em todos; com postos, só nesses', () => {
    expect(zonaNoPosto(zonas[0], 9)).toBe(true)
    expect(zonaNoPosto(zonas[1], 5)).toBe(true)
    expect(zonaNoPosto(zonas[1], 6)).toBe(false)
    expect(zonaNoPosto(zonas[1], null)).toBe(true)
  })

  it('mostra só as mesas das zonas do posto', () => {
    expect(mesasDoPosto(mesas, zonas, 5).map((m) => m.id)).toEqual([10, 20])
    expect(mesasDoPosto(mesas, zonas, 7).map((m) => m.id)).toEqual([10, 30])
    expect(mesasDoPosto(mesas, zonas, null)).toHaveLength(3)
    expect(mesasDoPosto(mesas, undefined, 5)).toHaveLength(3)
  })
})
