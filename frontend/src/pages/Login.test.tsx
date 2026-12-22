import { afterEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { Login } from './Login'
import { LigacaoProvider } from '../contexts/LigacaoContext'
import { SessaoProvider } from '../contexts/SessaoContext'
import { RespostaHttp, servidorFalso, type Rotas } from '../testes/servidorFalso'

const sessao = {
  id: 1, nomeUtilizador: 'caixa1', nomeCompleto: 'Caixa Um', perfis: ['Caixa'], permissoes: ['pos.usar'], deveAlterarPalavraPasse: false,
}

function desenharLogin(rotas: Rotas) {
  const { pedidos } = servidorFalso({ 'GET /api/auth/me': new RespostaHttp(401), 'GET /api/lojas*': { actual: null, outras: [] }, ...rotas })
  render(
    <MemoryRouter initialEntries={['/login']}>
      <LigacaoProvider>
        <SessaoProvider>
          <Routes>
            <Route path="/login" element={<Login />} />
            <Route path="/" element={<p>Página inicial</p>} />
          </Routes>
        </SessaoProvider>
      </LigacaoProvider>
    </MemoryRouter>,
  )
  return pedidos
}

async function preencher(utilizador: string, palavraPasse: string) {
  fireEvent.change(await screen.findByLabelText('Utilizador'), { target: { value: utilizador } })
  fireEvent.change(screen.getByLabelText('Palavra-passe'), { target: { value: palavraPasse } })
  const entrar = screen.getByRole('button', { name: 'Entrar' })
  await waitFor(() => expect(entrar).toBeEnabled()) // depois de confirmar a ligação ao servidor
  fireEvent.click(entrar)
}

describe('ecrã de entrada', () => {
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    localStorage.clear()
  })

  it('de fora pede o código do telemóvel depois da palavra-passe e envia-o', async () => {
    const pedidos = desenharLogin({
      'POST /api/auth/login': (p: { corpo: unknown }) => ((p.corpo as { codigo?: string }).codigo === '123456' ? sessao
        : new RespostaHttp(403, { type: 'codigo-telemovel', title: 'Código do telemóvel', detail: 'Escreva o código da app do telemóvel.' })),
    })
    await preencher('dono', 'segredo1')
    const campo = await screen.findByLabelText('Código do telemóvel')
    expect(screen.queryByText('Escreva o código da app do telemóvel.')).not.toBeInTheDocument() // ainda não é um erro
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeDisabled()
    fireEvent.change(campo, { target: { value: '000000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Entrar' }))
    expect(await screen.findByText('Escreva o código da app do telemóvel.')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: /código de reserva/ }))
    expect(screen.getByLabelText('Código de reserva')).toHaveValue('')
    fireEvent.click(screen.getByRole('button', { name: 'Usar o código do telemóvel' }))
    fireEvent.change(screen.getByLabelText('Código do telemóvel'), { target: { value: '123456' } })
    fireEvent.click(screen.getByRole('button', { name: 'Entrar' }))
    expect(await screen.findByText('Página inicial')).toBeInTheDocument()
    expect(pedidos.filter((p) => p.url === '/api/auth/login')).toHaveLength(3)
  })

  it('a foto de fundo escolhida em Configurações aparece atrás do quadro de entrada; sem foto fica o fundo azul', async () => {
    const id = 'a'.repeat(32)
    desenharLogin({ 'GET /api/entrada/aparencia': { fundo: `/api/entrada/fundo/${id}` } })
    await waitFor(() => expect(screen.getByTestId('fundo-entrada').style.backgroundImage).toContain(`/api/entrada/fundo/${id}`))
    cleanup()
    desenharLogin({ 'GET /api/entrada/aparencia': { fundo: null } })
    await screen.findByLabelText('Utilizador')
    expect(screen.getByTestId('fundo-entrada').style.backgroundImage).toBe('')
  })

  it('no servidor recupera o administrador com o código de instalação e deixa o nome escrito', async () => {
    const pedidos = desenharLogin({
      'GET /api/auth/recuperar': { disponivel: true },
      'POST /api/auth/recuperar/codigo': (p: { corpo: unknown }) => ((p.corpo as { codigo: string }).codigo === 'certo'
        ? [{ id: 1, nomeUtilizador: 'dono', nomeCompleto: 'O Dono', activo: true }, { id: 7, nomeUtilizador: 'socia', nomeCompleto: 'A Sócia', activo: false }]
        : new RespostaHttp(403, { title: 'Acesso negado', detail: 'Código de instalação errado.' })),
      'POST /api/auth/recuperar': new RespostaHttp(204),
    })
    fireEvent.click(await screen.findByRole('button', { name: 'Recuperar administrador' }))
    const continuar = screen.getByRole('button', { name: 'Continuar' })
    expect(continuar).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Código de instalação'), { target: { value: 'errado' } })
    fireEvent.click(continuar)
    expect(await screen.findByText('Código de instalação errado.')).toBeInTheDocument()
    expect(screen.getByLabelText('Código de instalação')).toHaveValue('')
    fireEvent.change(screen.getByLabelText('Código de instalação'), { target: { value: 'certo' } })
    fireEvent.click(continuar)

    // Com mais de um administrador nenhum vem escolhido.
    const guardar = await screen.findByRole('button', { name: 'Guardar palavra-passe' })
    expect(guardar).toBeDisabled()
    fireEvent.click(screen.getByRole('radio', { name: /A Sócia/ }))
    fireEvent.change(screen.getByLabelText('Nova palavra-passe'), { target: { value: 'nova12345' } })
    fireEvent.change(screen.getByLabelText('Confirmar a nova palavra-passe'), { target: { value: 'nova1234' } })
    fireEvent.click(guardar)
    expect(await screen.findByText('As palavras-passe não coincidem.')).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Confirmar a nova palavra-passe'), { target: { value: 'nova12345' } })
    fireEvent.click(guardar)
    expect(await screen.findByText('Palavra-passe recuperada. Entre com a nova.')).toBeInTheDocument()
    expect(screen.getByLabelText('Utilizador')).toHaveValue('socia')
    expect(pedidos.filter((p) => p.metodo === 'POST' && p.url === '/api/auth/recuperar').map((p) => p.corpo))
      .toEqual([{ codigo: 'certo', utilizadorId: 7, novaPalavraPasse: 'nova12345' }])
  })

  it('nos outros computadores não aparece «Recuperar administrador»', async () => {
    const pedidos = desenharLogin({ 'GET /api/auth/recuperar': { disponivel: false } })
    await screen.findByLabelText('Utilizador')
    await waitFor(() => expect(pedidos.some((p) => p.url === '/api/auth/recuperar')).toBe(true))
    expect(screen.queryByRole('button', { name: 'Recuperar administrador' })).not.toBeInTheDocument()
  })

  it('campos vazios mostram o que falta sem contactar o servidor', async () => {
    const pedidos = desenharLogin({})
    await preencher('', '')
    expect(await screen.findByText('Indique o nome de utilizador.')).toBeInTheDocument()
    expect(screen.getByText('Indique a palavra-passe.')).toBeInTheDocument()
    expect(pedidos.filter((p) => p.url.endsWith('/api/auth/login'))).toHaveLength(0)
  })

  it('palavra-passe errada mostra a mensagem do servidor e continua no ecrã de entrada', async () => {
    desenharLogin({ 'POST /api/auth/login': new RespostaHttp(401, { title: 'Não autorizado', detail: 'Utilizador ou palavra-passe inválidos.' }) })
    await preencher('caixa1', 'errada')
    expect(await screen.findByText('Utilizador ou palavra-passe inválidos.')).toBeInTheDocument()
    expect(screen.queryByText('Página inicial')).not.toBeInTheDocument()
  })

  it('muitas tentativas a partir do mesmo computador: mostra que tem de aguardar', async () => {
    desenharLogin({ 'POST /api/auth/login': new RespostaHttp(429, { title: 'Demasiadas tentativas', detail: 'Demasiadas tentativas a partir deste computador. Aguarde um minuto e tente de novo.' }) })
    await preencher('caixa1', 'qualquer')
    expect(await screen.findByText(/Aguarde um minuto/)).toBeInTheDocument()
  })

  it('credenciais certas entram e abrem a página inicial', async () => {
    const pedidos = desenharLogin({ 'POST /api/auth/login': sessao })
    await preencher('  caixa1 ', 'segredo123')
    expect(await screen.findByText('Página inicial')).toBeInTheDocument()
    expect(pedidos.find((p) => p.url.endsWith('/api/auth/login'))?.corpo).toEqual({ nomeUtilizador: 'caixa1', palavraPasse: 'segredo123' })
  })

  describe('código no ecrã táctil', () => {
    const abrir = async (algarismos: number | null, resposta: unknown) => {
      localStorage.setItem('lamgest.loginTactil', '1')
      localStorage.setItem('lamgest.terminalId', '7')
      const pedidos = desenharLogin({ 'GET /api/auth/tactil*': [{ id: 3, nome: 'Ana Sala', algarismos }], 'POST /api/auth/login-pin': resposta })
      const ana = await screen.findByRole('button', { name: /Ana Sala/ })
      await waitFor(() => expect(ana).toBeEnabled())
      fireEvent.click(ana)
      return { pedidos, entradas: () => pedidos.filter((p) => p.url.endsWith('/api/auth/login-pin')) }
    }
    const teclar = (codigo: string) => { for (const d of codigo) fireEvent.click(screen.getByRole('button', { name: d })) }

    it('código certo entra ao último algarismo, sem carregar em «Entrar», e leva o posto', async () => {
      const { pedidos, entradas } = await abrir(5, sessao)
      expect(pedidos.some((p) => p.url.endsWith('/api/auth/tactil?terminalId=7'))).toBe(true)
      teclar('2580')
      await new Promise((r) => setTimeout(r, 30))
      expect(entradas()).toHaveLength(0) // falta um algarismo: não gasta uma tentativa
      teclar('6')
      expect(await screen.findByText('Página inicial')).toBeInTheDocument()
      expect(entradas().map((p) => p.corpo)).toEqual([{ utilizadorId: 3, pin: '25806', terminalId: 7 }])
    })

    it('código errado mostra o erro, limpa e deixa tentar de novo', async () => {
      const { entradas } = await abrir(4, (p: { corpo: unknown }) => ((p.corpo as { pin: string }).pin === '2580' ? sessao : new RespostaHttp(401, { title: 'Autenticação falhou', detail: 'Código errado.' })))
      teclar('1357')
      expect(await screen.findByText('Código errado.')).toBeInTheDocument()
      expect(screen.getByLabelText('0 algarismos introduzidos')).toBeInTheDocument()
      expect(entradas()).toHaveLength(1)
      await waitFor(() => expect(screen.getByRole('button', { name: '2' })).toBeEnabled())
      teclar('2580')
      expect(await screen.findByText('Página inicial')).toBeInTheDocument()
      expect(entradas()).toHaveLength(2)
    })

    it('código antigo, de tamanho desconhecido: espera um instante antes de verificar', async () => {
      const { entradas } = await abrir(null, sessao)
      teclar('2580')
      await new Promise((r) => setTimeout(r, 200))
      expect(entradas()).toHaveLength(0)
      expect(await screen.findByText('Página inicial', {}, { timeout: 3000 })).toBeInTheDocument()
      expect(entradas()).toHaveLength(1)
    })
  })

  it('sem base de dados no servidor não deixa entrar e explica porquê', async () => {
    desenharLogin({ 'GET /api/saude': { api: true, baseDados: false, migracoesPendentes: false, horaServidorUtc: '' } })
    expect(await screen.findByText(/Não é possível iniciar sessão/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeDisabled()
  })
})
