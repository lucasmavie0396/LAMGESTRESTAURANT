import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { Licenca } from './Licenca'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, RespostaHttp, servidorFalso } from '../../testes/servidorFalso'

const estado = { estado: 'Valida', bloqueada: false, mensagem: 'Licença válida.', nomeComercial: 'O Meu Restaurante', nuit: '400123456', validaAte: '2027-06-23', diasRestantes: 180 }
const historico = [
  { licencaId: 'b', nomeComercial: 'O Meu Restaurante', nuit: '400123456', emitidaEm: '2026-12-23', validaAte: '2027-06-23', activadaEmUtc: '2026-12-23T10:00:00Z', activadaPor: 'Ana' },
  { licencaId: 'a', nomeComercial: 'O Meu Restaurante', nuit: '400123456', emitidaEm: '2026-12-20', validaAte: '2027-03-20', activadaEmUtc: '2026-12-20T10:00:00Z', activadaPor: 'Ana',
    retiradaEmUtc: '2026-12-23T10:00:00Z', retiradaPor: 'Ana', motivoRetirada: 'Plano errado' },
]
const rotas = (servidor: boolean) => ({
  'GET /api/licenca/estado': estado,
  'GET /api/licenca/historico': historico,
  'GET /api/auth/recuperar': { disponivel: servidor },
  'POST /api/licenca/ler': { nomeComercial: 'O Meu Restaurante', nuit: '400123456', emitidaEm: '2026-12-23', validaAte: '2027-01-23', modulosExcluidos: null },
  'POST /api/licenca/trocar': (p: { corpo: unknown }) => ((p.corpo as { codigo: string }).codigo === 'certo' ? estado : new RespostaHttp(403, { detail: 'Código de instalação errado.' })),
  'POST /api/licenca/retirar': estado,
})
const abrir = () => desenhar(<AvisosProvider><Licenca /></AvisosProvider>)
const escrever = (janela: HTMLElement, rotulo: string, valor: string) => fireEvent.change(within(janela).getByLabelText(rotulo), { target: { value: valor } })

describe('Configurações → Licença: retirar e trocar', () => {
  afterEach(() => { cleanup(); vi.unstubAllGlobals() })

  it('noutro computador só diz onde se faz', async () => {
    servidorFalso(rotas(false))
    abrir()
    expect(await screen.findByText(/abra esta página no computador do servidor/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Retirar licença…' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Voltar a pôr…' })).not.toBeInTheDocument()
  })

  it('compara a nova com a actual e troca com motivo e código', async () => {
    const { pedidos } = servidorFalso(rotas(true))
    abrir()
    fireEvent.click(await screen.findByRole('button', { name: 'Retirar licença…' }))
    const janela = await screen.findByRole('dialog')
    const botao = within(janela).getByRole('button', { name: 'Trocar licença' })
    escrever(janela, 'Licença nova', 'LAMGEST1.x.y')
    expect(await within(janela).findByText('A licença nova termina antes da actual.')).toBeInTheDocument()
    escrever(janela, 'Motivo', 'Data errada')
    expect(botao).toBeDisabled()
    escrever(janela, 'Código de instalação', 'mau')
    fireEvent.click(botao)
    expect(await within(janela).findByText('Código de instalação errado.')).toBeInTheDocument()
    expect(within(janela).getByLabelText('Código de instalação')).toHaveValue('')
    escrever(janela, 'Código de instalação', 'certo')
    fireEvent.click(botao)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(pedidos.filter((p) => p.url === '/api/licenca/trocar').at(-1)!.corpo).toEqual({ codigo: 'certo', motivo: 'Data errada', texto: 'LAMGEST1.x.y', licencaId: null })
  })

  it('relógio atrasado: no servidor desbloqueia com o código de instalação, depois de confirmar a data', async () => {
    const atrasado = { ...estado, estado: 'Invalida', bloqueada: true, mensagem: 'O relógio está atrasado.', pedidoDesbloqueio: '400123456-204012302146' }
    let desbloqueado = false
    const { pedidos } = servidorFalso({
      ...rotas(true),
      'GET /api/licenca/estado': () => (desbloqueado ? estado : atrasado),
      'POST /api/licenca/desbloquear-relogio/instalacao': (p: { corpo: unknown }) => {
        if ((p.corpo as { codigo: string }).codigo !== 'certo') return new RespostaHttp(403, { detail: 'Código de instalação errado.' })
        desbloqueado = true
        return estado
      },
    })
    abrir()
    fireEvent.click(await screen.findByRole('button', { name: 'Usar o código de instalação…' }))
    const janela = await screen.findByRole('dialog')
    expect(within(janela).getByTestId('data-servidor')).toHaveTextContent(String(new Date().getFullYear()))
    const botao = within(janela).getByRole('button', { name: 'Desbloquear' })
    escrever(janela, 'Motivo', 'Esteve em 2040')
    escrever(janela, 'Código de instalação', 'mau')
    expect(botao).toBeDisabled()
    fireEvent.click(within(janela).getByLabelText('Confirmo que a data, o ano e a hora estão certos'))
    fireEvent.click(botao)
    expect(await within(janela).findByText('Código de instalação errado.')).toBeInTheDocument()
    escrever(janela, 'Código de instalação', 'certo')
    fireEvent.click(botao)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(pedidos.filter((p) => p.url.endsWith('/instalacao')).at(-1)!.corpo).toEqual({ codigo: 'certo', motivo: 'Esteve em 2040' })
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Desbloquear relógio' })).not.toBeInTheDocument())
  })

  it('relógio atrasado noutro computador: só o código da LAM Company', async () => {
    servidorFalso({ ...rotas(false), 'GET /api/licenca/estado': { ...estado, estado: 'Invalida', bloqueada: true, pedidoDesbloqueio: '400123456-204012302146' } })
    abrir()
    expect(await screen.findByText('Com o código de instalação, só no computador do servidor.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Usar o código de instalação…' })).not.toBeInTheDocument()
  })

  it('só retirar avisa do bloqueio; uma retirada volta a pôr-se pelo histórico', async () => {
    const { pedidos } = servidorFalso(rotas(true))
    abrir()
    fireEvent.click(await screen.findByRole('button', { name: 'Retirar licença…' }))
    let janela = await screen.findByRole('dialog')
    fireEvent.click(within(janela).getByLabelText('Só retirar'))
    expect(within(janela).getByText(/ficam bloqueadas até activar outra/)).toBeInTheDocument()
    escrever(janela, 'Motivo', 'Cliente errado')
    escrever(janela, 'Código de instalação', 'certo')
    fireEvent.click(within(janela).getByRole('button', { name: 'Retirar licença' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(pedidos.find((p) => p.url === '/api/licenca/retirar')!.corpo).toEqual({ codigo: 'certo', motivo: 'Cliente errado' })

    expect(screen.getByText('Plano errado')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Voltar a pôr…' }))
    janela = await screen.findByRole('dialog')
    escrever(janela, 'Motivo', 'Retirada por engano')
    escrever(janela, 'Código de instalação', 'certo')
    const por = within(janela).getByRole('button', { name: 'Pôr esta licença' })
    await waitFor(() => expect(por).toBeEnabled())
    fireEvent.click(por)
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(pedidos.find((p) => p.url === '/api/licenca/trocar')!.corpo).toEqual({ codigo: 'certo', motivo: 'Retirada por engano', texto: null, licencaId: 'a' })
  })
})
