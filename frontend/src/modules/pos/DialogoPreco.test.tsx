import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { DialogoPreco } from './Dialogos'
import { foraDaLicenca, moduloLicencaDe } from '../../utils/permissoes'

describe('preço livre no POS', () => {
  afterEach(cleanup)

  it('começa com o preço da ficha; a primeira tecla substitui-o e envia o preço escrito', () => {
    const aoConfirmar = vi.fn()
    render(<DialogoPreco produto="Peixe do dia" sugerido={100} quantidade={2} unidade="un" aoConfirmar={aoConfirmar} aoFechar={() => {}} />)
    const campo = screen.getByLabelText('Preço por unidade')
    expect(campo).toHaveValue('100,00')
    for (const t of ['7', '5', ',', '5']) fireEvent.click(screen.getByRole('button', { name: t }))
    expect(campo).toHaveValue('75,5')
    expect(screen.getByText(/2 un = 151,00/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Lançar' }))
    expect(aoConfirmar).toHaveBeenCalledWith(75.5)
  })

  it('não aceita zero nem mais de duas casas decimais', () => {
    render(<DialogoPreco produto="Peixe" sugerido={0} quantidade={1} unidade="kg" aoConfirmar={() => {}} aoFechar={() => {}} />)
    const campo = screen.getByLabelText('Preço por kg')
    fireEvent.change(campo, { target: { value: '0' } })
    expect(screen.getByRole('button', { name: 'Lançar' })).toBeDisabled()
    fireEvent.change(campo, { target: { value: '10,555' } })
    expect(screen.getByRole('button', { name: 'Lançar' })).toBeDisabled()
    fireEvent.change(campo, { target: { value: '10.5' } })
    expect(screen.getByRole('button', { name: 'Lançar' })).toBeEnabled()
  })
})

describe('módulos da licença', () => {
  it('liga cada permissão ao seu módulo; as essenciais não pertencem a nenhum', () => {
    expect(moduloLicencaDe('compras.ver')?.codigo).toBe('stock')
    expect(moduloLicencaDe('assiduidade.registar')?.codigo).toBe('funcionarios')
    expect(moduloLicencaDe('acesso.remoto')?.codigo).toBe('acesso-remoto')
    expect(moduloLicencaDe('pos.usar')).toBeUndefined()
    expect(moduloLicencaDe('facturacao.emitir')).toBeUndefined()
    expect(foraDaLicenca('reservas.gerir', ['reservas'])).toBe(true)
    expect(foraDaLicenca('reservas.gerir', null)).toBe(false)
    expect(foraDaLicenca('pos.usar', ['reservas'])).toBe(false)
  })
})
