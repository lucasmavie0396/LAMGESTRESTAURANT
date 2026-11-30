import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import type { Unidade } from '../../types/api'
import { ConversaoUnidade } from './ConversaoUnidade'
import { unidadePadrao } from './comum'

const u = (id: number, codigo: string, nome: string, dimensao: Unidade['dimensao'], factorParaBase = 1, padrao = false): Unidade =>
  ({ id, codigo, nome, dimensao, factorParaBase, activo: true, padrao })
const un = u(1, 'UN', 'Unidade', 'Unidade', 1, true)
const kg = u(2, 'kg', 'Quilograma', 'Massa')
const g = u(3, 'g', 'Grama', 'Massa', 0.001)

afterEach(cleanup)

describe('unidade padrão', () => {
  it('é a marcada pelo servidor (mesmo com o código mudado); sem marca, a «un»', () => {
    expect(unidadePadrao([kg, g, un])).toBe(un)
    expect(unidadePadrao([kg, { ...un, codigo: 'un', padrao: undefined }])?.id).toBe(1)
    expect(unidadePadrao(null)).toBeUndefined()
  })
})

describe('conversão ao mudar a unidade', () => {
  it('não aparece sem mudança; entre kg e g é automática', () => {
    const { container } = render(<ConversaoUnidade id="f" antiga={kg} nova={kg} valor="" aoMudar={() => {}} />)
    expect(container).toBeEmptyDOMElement()
    render(<ConversaoUnidade id="f" antiga={kg} nova={g} valor="" aoMudar={() => {}} saldo={0.5} />)
    expect(screen.getByText(/1 kg = 1000 g\. O stock actual \(0,5 kg\) passa a 500 g\./)).toBeInTheDocument()
    expect(screen.queryByRole('spinbutton')).toBeNull()
  })

  it('entre tipos diferentes pede quanto vale 1 unidade antiga e mostra o stock convertido', () => {
    const aoMudar = vi.fn()
    render(<ConversaoUnidade id="f" antiga={un} nova={kg} valor="0.5" aoMudar={aoMudar} saldo={4} />)
    const campo = screen.getByLabelText('1 UN equivale a')
    fireEvent.change(campo, { target: { value: '0.25' } })
    expect(aoMudar).toHaveBeenCalledWith('0.25')
    expect(screen.getByText('O stock actual (4 UN) passa a 2 kg.')).toBeInTheDocument()
  })
})
