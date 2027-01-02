import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { TecladoEcra } from './TecladoEcra'
import { guardarModoTeclado } from '../utils/teclado'

function tocar(nome: string) {
  fireEvent.click(screen.getByRole('button', { name: nome }))
}

describe('teclado do ecrã', () => {
  beforeEach(() => guardarModoTeclado('sempre'))
  afterEach(() => {
    cleanup()
    localStorage.clear()
  })

  it('Caps Lock escreve tudo em maiúsculas até se desligar; a seta só a próxima letra', () => {
    render(<><input aria-label="Nome" /><input aria-label="Morada" /><TecladoEcra /></>)
    const nome = screen.getByLabelText<HTMLInputElement>('Nome')
    act(() => nome.focus())

    tocar('a')
    tocar('Caps Lock')
    expect(screen.getByRole('button', { name: 'Caps Lock' })).toHaveAttribute('aria-pressed', 'true')
    tocar('B')
    tocar('C')
    tocar('Caps Lock')
    tocar('d')
    tocar('Maiúsculas')
    tocar('E')
    tocar('f')
    expect(nome).toHaveValue('aBCdEf')
  })

  it('dois toques na seta ligam o Caps Lock, que continua ligado no campo seguinte', () => {
    render(<><input aria-label="Nome" /><input aria-label="Morada" /><TecladoEcra /></>)
    act(() => screen.getByLabelText<HTMLInputElement>('Nome').focus())
    tocar('Maiúsculas')
    tocar('Maiúsculas')
    expect(screen.getByRole('button', { name: 'Caps Lock' })).toHaveAttribute('aria-pressed', 'true')

    const morada = screen.getByLabelText<HTMLInputElement>('Morada')
    act(() => morada.focus())
    tocar('X')
    tocar('Y')
    expect(morada).toHaveValue('XY')
  })

  it('ao desmontar não deixa temporizadores a correr', () => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
    try {
      const { unmount } = render(<><input aria-label="Nome" /><TecladoEcra /></>)
      const nome = screen.getByLabelText<HTMLInputElement>('Nome')
      act(() => nome.focus())
      act(() => nome.blur())
      act(() => { vi.advanceTimersByTime(0) }) // os de 0 ms são do jsdom (selecção de texto)
      expect(vi.getTimerCount()).toBe(2)
      unmount()
      expect(vi.getTimerCount()).toBe(0)
    } finally {
      vi.useRealTimers()
    }
  })
})
