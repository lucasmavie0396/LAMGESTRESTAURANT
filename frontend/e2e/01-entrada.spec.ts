// Entrada, licença, posto, ligação, tema e idioma.
import { expect, test } from '@playwright/test'
import { credenciais, entrar, criar } from './ajudas'
import { sqlE2E } from './sql.mjs'

test('login recusa credenciais erradas e entra com as correctas', async ({ page }) => {
  await entrar(page, 'errada-123')
  await expect(page.getByText('Utilizador ou palavra-passe inválidos.')).toBeVisible()

  await entrar(page)
  await expect(page).toHaveURL(/\/$/)
  await expect(page.getByText('Administrador E2E').first()).toBeVisible()
})

test('recuperar administrador: no servidor, com o código de instalação, e aviso no sino', async ({ page, browser }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const nome = `socio.${Date.now()}`
  await criar(page.request, '/api/utilizadores', { nomeUtilizador: nome, nomeCompleto: `Sócio ${nome}`, palavraPasseTemporaria: 'esquecida1', perfis: ['Administrador'] })

  const p = await (await browser.newContext()).newPage()
  await p.goto('/login')
  await p.getByRole('button', { name: 'Recuperar administrador' }).click()
  const janela = p.getByRole('dialog')
  await janela.getByLabel('Código de instalação').fill('errado')
  await janela.getByRole('button', { name: 'Continuar' }).click()
  await expect(janela.getByText('Código de instalação errado.')).toBeVisible()
  if (process.env.POS_CAPTURAS) await p.screenshot({ path: `${process.env.POS_CAPTURAS}/rec-1-codigo.png` })
  await janela.getByLabel('Código de instalação').fill(credenciais().codigoInstalacao)
  await janela.getByRole('button', { name: 'Continuar' }).click()
  await janela.getByRole('radio', { name: new RegExp(nome) }).check()
  await janela.getByLabel('Nova palavra-passe', { exact: true }).fill('recuperada1')
  await janela.getByLabel('Confirmar a nova palavra-passe').fill('recuperada1')
  if (process.env.POS_CAPTURAS) await p.screenshot({ path: `${process.env.POS_CAPTURAS}/rec-2-nova.png` })
  await janela.getByRole('button', { name: 'Guardar palavra-passe' }).click()
  await expect(p.getByText('Palavra-passe recuperada. Entre com a nova.')).toBeVisible()
  await expect(p.getByLabel('Utilizador')).toHaveValue(nome)
  if (process.env.POS_CAPTURAS) await p.screenshot({ path: `${process.env.POS_CAPTURAS}/rec-3-entrada.png` })
  await p.getByLabel('Palavra-passe').fill('recuperada1')
  await p.getByRole('button', { name: 'Entrar', exact: true }).click()
  await expect(p.getByText('Ligado ao servidor')).toBeVisible()

  // O outro administrador fica a saber.
  await page.reload()
  await page.getByRole('button', { name: /^Notificações/ }).click()
  await expect(page.getByText(new RegExp(`Sócio ${nome} foi recuperada no servidor`))).toBeVisible()
  if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/rec-4-aviso.png` })
})

test('ecrã de entrada táctil: tocar no nome e escrever o código no teclado do ecrã', async ({ page, browser }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const garcom = await criar<{ id: number }>(page.request, '/api/utilizadores',
    { nomeUtilizador: `garcom.e2e.${Date.now()}`, nomeCompleto: 'Ana Garçom E2E', palavraPasseTemporaria: 'temporaria1', perfis: ['Garçom'] })
  const pin = await page.request.post(`/api/utilizadores/${garcom.id}/pin`, { data: { pin: '2580', ecraTactil: true, retirar: false } })
  expect(pin.status()).toBe(204)

  // Outro posto (sem sessão), aberto pelo atalho com o ecrã táctil.
  const posto = await (await browser.newContext()).newPage()
  await posto.goto('/login?tactil=1')
  await expect(posto.getByRole('heading', { name: 'Quem vai entrar?' })).toBeVisible()
  await expect(posto).toHaveURL(/\/login$/)
  await posto.getByRole('button', { name: /Ana Garçom E2E/ }).click()

  const teclado = posto.getByLabel('Teclado numérico')
  const escrever = async (codigo: string) => { for (const d of codigo) await teclado.getByRole('button', { name: d, exact: true }).click() }
  // Sem carregar em «Entrar»: o código é verificado ao último algarismo.
  await escrever('1357')
  await expect(posto.getByText('Código errado.')).toBeVisible()

  await expect(teclado.getByRole('button', { name: '2', exact: true })).toBeEnabled()
  await escrever('2580')
  // Palavra-passe temporária: entra e é levado a defini-la.
  await expect(posto).toHaveURL(/\/alterar-palavra-passe$/)
})

test('utilizadores por posto: cada posto mostra e deixa entrar só os seus', async ({ page, browser }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const n = Date.now()
  const sala = await criar<{ id: number }>(page.request, '/api/terminais', { nome: `Sala ${n}`, descricao: null })
  const bar = await criar<{ id: number }>(page.request, '/api/terminais', { nome: `Bar ${n}`, descricao: null })
  for (const [chave, nome] of [['ana', 'Ana'], ['rui', 'Rui']]) {
    const u = await criar<{ id: number }>(page.request, '/api/utilizadores',
      { nomeUtilizador: `${chave}.${n}`, nomeCompleto: `${nome} ${n}`, palavraPasseTemporaria: 'temporaria1', perfis: ['Garçom'] })
    expect((await page.request.post(`/api/utilizadores/${u.id}/pin`, { data: { pin: '2580', ecraTactil: true, retirar: false } })).status()).toBe(204)
  }

  // Na ficha da Ana: só a Sala.
  await page.goto('/utilizadores')
  await page.getByLabel('Pesquisar utilizadores').fill(`ana.${n}`)
  await page.getByRole('button', { name: `Editar Ana ${n}` }).click()
  const ficha = page.getByRole('dialog')
  await ficha.getByRole('checkbox', { name: `Sala ${n}` }).check()
  if (process.env.POS_CAPTURAS) await ficha.screenshot({ path: `${process.env.POS_CAPTURAS}/up-1-ficha.png` })
  await ficha.getByRole('button', { name: 'Guardar' }).click()
  await expect(page.getByText(`Só em Sala ${n}`)).toBeVisible()

  // No posto da Sala: tirar o Rui, que aparecia em todos.
  await page.goto('/configuracoes?aba=postos')
  await page.getByRole('listitem', { name: `Posto Sala ${n}` }).getByRole('button', { name: 'Utilizadores' }).click()
  const lista = page.getByRole('dialog')
  await expect(lista.getByRole('checkbox', { name: new RegExp(`Ana ${n}`) })).toBeChecked()
  await lista.getByRole('checkbox', { name: new RegExp(`Rui ${n}`) }).uncheck()
  if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/up-2-posto.png` })
  await lista.getByRole('button', { name: 'Guardar' }).click()
  await expect(lista).toBeHidden()

  const abrir = async (terminal: number) => {
    const ctx = await browser.newContext()
    await ctx.addInitScript((id) => localStorage.setItem('lamgest.terminalId', String(id)), terminal)
    const p = await ctx.newPage()
    await p.goto('/login?tactil=1')
    await expect(p.getByRole('heading', { name: 'Quem vai entrar?' })).toBeVisible()
    return p
  }
  const naSala = await abrir(sala.id)
  await expect(naSala.getByRole('button', { name: new RegExp(`Ana ${n}`) })).toBeVisible()
  await expect(naSala.getByRole('button', { name: new RegExp(`Rui ${n}`) })).toHaveCount(0)
  if (process.env.POS_CAPTURAS) await naSala.screenshot({ path: `${process.env.POS_CAPTURAS}/up-3-sala.png` })
  const noBar = await abrir(bar.id)
  await expect(noBar.getByRole('button', { name: new RegExp(`Rui ${n}`) })).toBeVisible()
  await expect(noBar.getByRole('button', { name: new RegExp(`Ana ${n}`) })).toHaveCount(0)

  // Com a palavra-passe certa, a Ana também não entra no Bar.
  await noBar.getByRole('button', { name: 'Entrar com palavra-passe' }).click()
  await noBar.getByLabel('Utilizador').fill(`ana.${n}`)
  await noBar.getByLabel('Palavra-passe').fill('temporaria1')
  await noBar.getByRole('button', { name: 'Entrar', exact: true }).click()
  await expect(noBar.getByText(/não pode entrar neste posto/)).toBeVisible()
})

test('licença: estado nas Configurações e activação da renovação colando o texto', async ({ page }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  await page.goto('/configuracoes?aba=licenca')
  await expect(page.getByText(/^NUIT 400000002 · válida até/)).toBeVisible()
  await expect(page.getByText('Válida', { exact: true })).toBeVisible()
  await expect(page.getByRole('row').filter({ hasText: 'Em vigor' })).toContainText('Restaurante E2E')

  await page.getByLabel('Texto da licença').fill(credenciais().licencaRenovada)
  await page.getByRole('button', { name: 'Activar licença' }).click()
  await expect(page.getByText('Licença activada.')).toBeVisible()
  await expect(page.getByText('Restaurante E2E Renovado').first()).toBeVisible()
  await expect(page.getByRole('row').filter({ hasText: 'Em vigor' })).toContainText('Restaurante E2E Renovado')

  // No servidor, com o código de instalação: troca-se por uma mais curta e a retirada fica no histórico.
  await page.getByRole('button', { name: 'Retirar licença…' }).click()
  const janela = page.getByRole('dialog')
  await janela.getByLabel('Licença nova').fill(credenciais().licencaCurta)
  await expect(janela.getByText('A licença nova termina antes da actual.')).toBeVisible()
  await janela.getByLabel('Motivo').fill('Data de validade errada')
  await janela.getByLabel('Código de instalação').fill('errado')
  if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/lic-1-trocar.png` })
  await janela.getByRole('button', { name: 'Trocar licença' }).click()
  await expect(janela.getByText('Código de instalação errado.')).toBeVisible()
  await janela.getByLabel('Código de instalação').fill(credenciais().codigoInstalacao)
  await janela.getByRole('button', { name: 'Trocar licença' }).click()
  await expect(page.getByText(/^Licença trocada/)).toBeVisible()
  await expect(janela).toBeHidden()
  await expect(page.getByRole('row').filter({ hasText: 'Data de validade errada' })).toContainText('Retirada')
  if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/lic-2-historico.png`, fullPage: true })

  // O relógio esteve em 2040 e foi acertado: no servidor desbloqueia-se com o código de instalação.
  const ultimaUtilizacao = (quando: string) => sqlE2E(`UPDATE Licencas SET UltimaVerificacaoUtc = ${quando} WHERE RetiradaEmUtc IS NULL`)
  ultimaUtilizacao("'2040-12-30T21:46:00'")
  try {
    await page.getByLabel('Texto da licença').fill(credenciais().licencaCurta) // reaplicar a mesma volta a calcular o estado
    await page.getByRole('button', { name: 'Activar licença' }).click()
    const relogio = page.getByRole('region', { name: 'Desbloquear relógio' })
    await expect(relogio).toContainText('400000002-204012302146')
    if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/rel-1-bloqueado.png`, fullPage: true })
    await relogio.getByRole('button', { name: 'Usar o código de instalação…' }).click()
    await janela.getByLabel('Confirmo que a data, o ano e a hora estão certos').check()
    await janela.getByLabel('Motivo').fill('O relógio esteve em 2040 por engano')
    await janela.getByLabel('Código de instalação').fill(credenciais().codigoInstalacao)
    if (process.env.POS_CAPTURAS) await page.screenshot({ path: `${process.env.POS_CAPTURAS}/rel-2-codigo.png` })
    await janela.getByRole('button', { name: 'Desbloquear' }).click()
    await expect(page.getByText('Relógio desbloqueado: o sistema voltou ao normal.')).toBeVisible()
    await expect(relogio).toHaveCount(0)
    await expect(page.getByText('Válida', { exact: true })).toBeVisible()
  } finally {
    ultimaUtilizacao('SYSUTCDATETIME()')
  }

  // O NUIT do estabelecimento passa a vir da licença (só de leitura).
  await page.goto('/configuracoes')
  await expect(page.getByLabel('NUIT')).toHaveJSProperty('readOnly', true)
})

test('o atalho do posto (?posto=N) associa o computador ao terminal com esse número', async ({ page }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const terminal = await criar<{ id: number }>(page.request, '/api/terminais', { nome: 'Caixa Bar', descricao: null, numero: 5 })

  await page.goto('/pos?posto=5')
  await expect(page.getByText('Posto 5 · Caixa Bar')).toBeVisible()
  await expect(page).toHaveURL(/\/pos$/)
  expect(await page.evaluate(() => localStorage.getItem('lamgest.terminalId'))).toBe(String(terminal.id))

  await page.goto('/?posto=9')
  await expect(page.getByText('Posto 9 não registado')).toBeVisible()
})

/** Agente de impressão compilado (dotnet build backend\LAMGestRestaurant.Agente): só corre em Windows. */

test('sem ligação ao servidor as gravações ficam bloqueadas', async ({ page }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  await page.goto('/pos')
  await expect(page.getByRole('button', { name: 'Mesa', exact: true })).toBeEnabled()

  // Simula a queda do servidor: o indicador de ligação deixa de obter resposta.
  await page.route('**/api/saude', (rota) => rota.abort())
  await expect(page.getByRole('alert').filter({ hasText: 'As operações que gravam dados estão bloqueadas' })).toBeVisible({ timeout: 30_000 })
  await expect(page.getByRole('button', { name: 'Mesa', exact: true })).toBeDisabled()

  await page.unroute('**/api/saude')
  await expect(page.getByRole('button', { name: 'Mesa', exact: true })).toBeEnabled({ timeout: 30_000 })
})

test('modo escuro: o botão da barra alterna o tema e a escolha fica neste computador', async ({ page }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const html = page.locator('html')
  const fundo = () => page.evaluate(() => getComputedStyle(document.body).backgroundColor)
  await expect(html).not.toHaveClass(/escuro/)
  const claro = await fundo()

  await page.getByRole('button', { name: 'Mudar para o modo escuro' }).click()
  await expect(html).toHaveClass(/escuro/)
  expect(await fundo()).not.toBe(claro)
  // Fica guardado: depois de recarregar continua escuro.
  await page.reload()
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  await expect(html).toHaveClass(/escuro/)
  await page.getByRole('button', { name: 'Mudar para o modo claro' }).click()
  await expect(html).not.toHaveClass(/escuro/)
  expect(await fundo()).toBe(claro)
})

test('fechar o sistema termina a sessão: recarregar e abrir outra janela mantêm-na, voltar a abrir pede a entrada', async ({ page, context }) => {
  await entrar(page)
  await expect(page).not.toHaveURL(/\/login$/)
  await page.reload()
  await expect(page.getByRole('navigation').first()).toBeVisible()
  await expect(page).not.toHaveURL(/\/login$/)
  // Outra janela com o sistema ainda aberto: a mesma sessão.
  const outra = await context.newPage()
  await outra.goto('/pos')
  await expect(outra.getByRole('navigation').first()).toBeVisible()
  await expect(outra).toHaveURL(/\/pos/)
  // Fecham-se todas as janelas do sistema, mas o navegador continua (visor do cliente aberto) e guarda o cookie.
  const visor = await context.newPage()
  await visor.goto('/visor')
  await outra.close()
  await page.close()
  const nova = await context.newPage()
  await nova.goto('/pos')
  await expect(nova).toHaveURL(/\/login$/)
  // A sessão terminou mesmo no navegador, não só no ecrã.
  expect((await context.request.get('/api/auth/me')).status()).toBe(401)
})

test('idioma: o seletor PT/EN no login e na barra troca o ecrã e as mensagens da API para inglês', async ({ page }) => {
  await page.goto('/login')
  await page.getByRole('button', { name: 'en', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'en')
  await page.locator('#nomeUtilizador').fill(credenciais().utilizador)
  await page.locator('#palavraPasse').fill('errada-123')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  // Mensagem que vem da API, traduzida no ecrã.
  await expect(page.getByText('Invalid username or password.')).toBeVisible()
  await page.locator('#palavraPasse').fill(credenciais().palavraPasse)
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByRole('link', { name: 'Register' })).toBeVisible()
  await expect(page.getByText('Administrador E2E').first()).toBeVisible() // o nome do utilizador não se traduz
  await page.goto('/caixa')
  await expect(page.getByRole('heading', { name: 'Register' })).toBeVisible()
  // Volta a Português na barra; a escolha fica neste computador.
  await page.getByRole('button', { name: 'pt', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Caixa' })).toBeVisible()
  await page.reload()
  await expect(page.getByRole('link', { name: 'Caixa' })).toBeVisible()
  await expect(page.locator('html')).not.toHaveAttribute('lang', 'en')
})
