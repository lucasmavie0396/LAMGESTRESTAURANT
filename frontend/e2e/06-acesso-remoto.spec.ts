// Acesso remoto pelo link do restaurante: configurar no ecrã e entrar «de fora» (pedidos com o cabeçalho que o túnel da Cloudflare põe).
import { expect, test } from '@playwright/test'
import { entrar } from './ajudas'

/** Pasta para guardar as imagens (opcional, para rever o desenho). */
const CAPTURAS = process.env.REMOTO_CAPTURAS

/** Token com o formato dos da Cloudflare; não liga a nada (o servidor de teste nem tem o cloudflared). */
const TOKEN = Buffer.from(JSON.stringify({ a: '0123456789abcdef0123456789abcdef', t: '11111111-2222-3333-4444-555555555555', s: 'c2VncmVkbw==' })).toString('base64')

test('acesso remoto: liga-se em Configurações e de fora entra-se sem vender nem caixa', async ({ page, browser }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  try {
    await page.goto('/configuracoes?aba=acesso-remoto')
    await page.getByLabel('Endereço do restaurante').fill('e2e.lamgest.co.mz')
    await page.getByLabel(/^Token do túnel/).fill(TOKEN)
    await page.getByRole('button', { name: 'Ligar acesso remoto', exact: true }).click()
    await expect(page.getByRole('link', { name: 'https://e2e.lamgest.co.mz' })).toBeVisible()
    await expect(page.getByText('Falta o programa do túnel')).toBeVisible() // sem o cloudflared instalado neste computador
    await expect(page.getByLabel(/^Token do túnel/)).toHaveValue('')
    if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/acesso-remoto.png`, fullPage: true })

    // De fora: mesmo utilizador, outra sessão; sem POS nem caixa no menu.
    const fora = await browser.newContext({ extraHTTPHeaders: { 'Cf-Connecting-IP': '41.220.10.20' } })
    const remota = await fora.newPage()
    await entrar(remota)
    await expect(remota.getByText('Ligado ao servidor')).toBeVisible()
    const sessao = await (await remota.request.get('/api/auth/me')).json() as { remoto: boolean; permissoes: string[] }
    expect(sessao.remoto).toBe(true)
    expect(sessao.permissoes).not.toContain('pos.usar')
    expect(sessao.permissoes).toContain('relatorios.vendas')
    await expect(remota.getByRole('link', { name: 'POS', exact: true })).toHaveCount(0)
    if (CAPTURAS) await remota.screenshot({ path: `${CAPTURAS}/acesso-remoto-de-fora.png`, fullPage: true })

    // Desligar no restaurante corta logo quem está de fora.
    page.once('dialog', (d) => void d.accept())
    await page.getByRole('button', { name: 'Desligar acesso remoto' }).click()
    await expect(page.getByRole('button', { name: 'Ligar acesso remoto', exact: true })).toBeVisible()
    expect((await remota.request.get('/api/saude')).status()).toBe(403)
    await remota.goto('/')
    await expect(remota.getByText('Acesso remoto desligado pelo restaurante').first()).toBeVisible()
    await fora.close()
  } finally {
    await page.request.post('/api/configuracoes/acesso-remoto/desligar')
  }
})
