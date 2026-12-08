import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { MesasEmSerie } from './MesasEmSerie'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso, type PedidoRecebido } from '../../testes/servidorFalso'
import { nomesSerie } from '../../utils/mesas'
import type { Mesa, Zona } from '../../types/api'

const zonas = [
  { id: 1, nome: 'Salão', ordem: 1, activo: true, numeroMesas: 8 },
  { id: 2, nome: 'Varanda', ordem: 2, activo: true, numeroMesas: 0 },
] as Zona[]
const mesas = ['V1', 'V2', 'V3', 'V4', 'V5', 'V6', 'V7', 'V8'].map((nome, i) => ({ id: i + 1, nome, zonaId: 1 })) as Mesa[]

describe('mesas em série', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
  })

  it('gera os nomes com o prefixo, mantendo os espaços do fim', () => {
    expect(nomesSerie('V', 9, 3)).toEqual(['V9', 'V10', 'V11'])
    expect(nomesSerie('  Mesa ', 1, 2)).toEqual(['Mesa 1', 'Mesa 2'])
    expect(nomesSerie('', 21, 0)).toEqual([])
  })

  it('a zona sugere o prefixo e o número seguinte; nomes repetidos bloqueiam; cria todas de uma vez', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/mesas/serie/sugestao': (p: PedidoRecebido) => {
        const u = new URL(p.url, 'http://x')
        if (u.searchParams.get('zonaId') === '2' && !u.searchParams.has('indicado'))
          return { prefixo: '', proximoNumero: 1, ultimaMesa: null, zonaDoPrefixo: null }
        if (u.searchParams.get('indicado')) {
          const prefixo = u.searchParams.get('prefixo') ?? ''
          return prefixo === 'V' ? { prefixo, proximoNumero: 9, ultimaMesa: null, zonaDoPrefixo: 'Salão' }
            : { prefixo, proximoNumero: 1, ultimaMesa: null, zonaDoPrefixo: null }
        }
        return { prefixo: 'V', proximoNumero: 9, ultimaMesa: 'V8', zonaDoPrefixo: null }
      },
      'POST /api/mesas/serie': [],
    })
    const aoGuardar = vi.fn(async () => undefined)
    desenhar(
      <AvisosProvider>
        <MesasEmSerie zonas={zonas} mesas={mesas} aoFechar={() => undefined} aoGuardar={aoGuardar} aoMudarModo={() => undefined} />
      </AvisosProvider>,
    )
    const ficha = screen.getByRole('dialog')
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Começar no número')).toHaveValue(9))
    expect(within(ficha).getByLabelText('Prefixo do nome')).toHaveValue('V')
    expect(within(ficha).getByText('Salão: última mesa V8. O sistema continua no 9.')).toBeInTheDocument()

    fireEvent.change(within(ficha).getByLabelText('Quantidade'), { target: { value: '3' } })
    expect(within(within(ficha).getByRole('list', { name: 'Mesas a criar' })).getAllByRole('listitem').map((l) => l.textContent)).toEqual(['V9', 'V10', 'V11'])

    // Começar num número que já existe: os repetidos ficam riscados e o botão bloqueia.
    fireEvent.change(within(ficha).getByLabelText('Começar no número'), { target: { value: '7' } })
    expect(within(ficha).getByRole('button', { name: 'Criar 3 mesas' })).toBeDisabled()
    fireEvent.click(within(ficha).getByRole('button', { name: 'Começar no 9' }))
    expect(within(ficha).getByLabelText('Começar no número')).toHaveValue(9)

    fireEvent.change(within(ficha).getByLabelText('Lugares (cada)'), { target: { value: '6' } })
    fireEvent.click(within(ficha).getByRole('button', { name: 'Criar 3 mesas' }))
    await vi.waitFor(() => expect(aoGuardar).toHaveBeenCalledTimes(1))
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toEqual({ zonaId: 1, prefixo: 'V', inicio: 9, quantidade: 3, capacidade: 6 })
  })

  it('noutra zona, avisa quando o prefixo já é de outra zona', async () => {
    servidorFalso({
      'GET /api/mesas/serie/sugestao': (p: PedidoRecebido) => {
        const u = new URL(p.url, 'http://x')
        if (!u.searchParams.has('indicado'))
          return u.searchParams.get('zonaId') === '2' ? { prefixo: '', proximoNumero: 1, ultimaMesa: null, zonaDoPrefixo: null }
            : { prefixo: 'V', proximoNumero: 9, ultimaMesa: 'V8', zonaDoPrefixo: null }
        return u.searchParams.get('prefixo') === 'V' ? { prefixo: 'V', proximoNumero: 9, ultimaMesa: null, zonaDoPrefixo: 'Salão' }
          : { prefixo: u.searchParams.get('prefixo') ?? '', proximoNumero: 1, ultimaMesa: null, zonaDoPrefixo: null }
      },
    })
    desenhar(
      <AvisosProvider>
        <MesasEmSerie zonas={zonas} mesas={mesas} aoFechar={() => undefined} aoGuardar={async () => undefined} aoMudarModo={() => undefined} />
      </AvisosProvider>,
    )
    const ficha = screen.getByRole('dialog')
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Prefixo do nome')).toHaveValue('V'))
    fireEvent.change(within(ficha).getByLabelText('Zona'), { target: { value: '2' } })
    await vi.waitFor(() => expect(within(ficha).getByLabelText('Prefixo do nome')).toHaveValue(''))
    expect(within(ficha).getByText(/Sem prefixo, as mesas ficam só com números/)).toBeInTheDocument()

    fireEvent.change(within(ficha).getByLabelText('Prefixo do nome'), { target: { value: 'V' } })
    await vi.waitFor(() => expect(within(ficha).getByText('O prefixo «V» já é usado na zona Salão. Use outro para não misturar as zonas.')).toBeInTheDocument())

    fireEvent.change(within(ficha).getByLabelText('Prefixo do nome'), { target: { value: 'VA' } })
    await vi.waitFor(() => expect(within(ficha).getByText('Varanda ainda não tem mesas com este prefixo. Começa no 1.')).toBeInTheDocument())
    expect(within(ficha).queryByText(/já é usado na zona/)).not.toBeInTheDocument()
    expect(within(ficha).getByLabelText('Começar no número')).toHaveValue(1)
  })
})
