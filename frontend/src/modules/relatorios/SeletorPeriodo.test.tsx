import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { intervalo, type Periodo } from './formato'
import { SeletorPeriodo } from './SeletorPeriodo'

const aoMudar = vi.fn()
function Pagina() {
  const [periodo, setPeriodo] = useState<Periodo>('7dias')
  const [datas, setDatas] = useState({ desde: '', ate: '' })
  const actual = intervalo(periodo, datas, '2027-01-02')
  return <SeletorPeriodo periodo={periodo} {...actual} aoEscolher={setPeriodo} aoMudarDatas={(d) => { aoMudar(d); setDatas(d); setPeriodo('personalizado') }} />
}
const de = () => screen.getByLabelText('De')
const ate = () => screen.getByLabelText('Até')
const escrever = (campo: HTMLElement, valor: string) => fireEvent.change(campo, { target: { value: valor } })

describe('datas dos relatórios', () => {
  afterEach(() => {
    cleanup()
    aoMudar.mockClear()
  })

  it('as datas estão sempre à vista, seguem o atalho e mudam-se à mão', () => {
    render(<Pagina />)
    expect(de()).toHaveValue('2026-12-27')
    fireEvent.click(screen.getByRole('button', { name: 'Mês anterior' }))
    expect([de(), ate()].map((c) => (c as HTMLInputElement).value)).toEqual(['2026-12-01', '2026-12-31'])
    escrever(de(), '2026-12-10')
    expect(aoMudar).toHaveBeenLastCalledWith({ desde: '2026-12-10', ate: '2026-12-31' })
    expect(screen.getByRole('button', { name: 'Mês anterior' })).toHaveAttribute('aria-pressed', 'false')
  })

  it('só muda o relatório com um período válido; um atalho desfaz o que ficou a meio', () => {
    render(<Pagina />)
    escrever(de(), '2027-01-10') // depois do «Até»: falta acertar a outra data
    expect(screen.getByRole('alert')).toHaveTextContent('posterior')
    expect(aoMudar).not.toHaveBeenCalled()
    escrever(ate(), '2027-01-15')
    expect(aoMudar).toHaveBeenLastCalledWith({ desde: '2027-01-10', ate: '2027-01-15' })
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()

    aoMudar.mockClear()
    for (const incompleta of ['0002-01-05', '0202-01-05', '']) escrever(de(), incompleta)
    expect(aoMudar).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Hoje' }))
    expect(de()).toHaveValue('2027-01-02')
  })
})
