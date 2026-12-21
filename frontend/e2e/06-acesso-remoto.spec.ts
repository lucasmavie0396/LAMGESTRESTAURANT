// Acesso remoto pelo link do restaurante: configurar no ecrã e entrar «de fora» (pedidos com o cabeçalho que o túnel da Cloudflare põe).
import { createHmac } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { credenciais, entrar } from './ajudas'

/** Código da app de autenticação para o segredo mostrado no ecrã (TOTP); mais = intervalos à frente. */
function codigoDaApp(segredo: string, mais = 0) {
  const bits = [...segredo].map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0')).join('')
  const contador = Buffer.alloc(8)
  contador.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30_000) + mais))
  const hash = createHmac('sha1', Buffer.from(bits.match(/.{8}/g)!.map((b) => parseInt(b, 2)))).update(contador).digest()
  return String((hash.readUInt32BE(hash[19] & 15) & 0x7fffffff) % 1_000_000).padStart(6, '0')
}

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

    await expect(page.getByLabel(/^Exigir o código do telemóvel/)).toBeChecked() // primeira configuração: já vem ligado

    // Activar o código do telemóvel, dentro do restaurante.
    await page.goto('/alterar-palavra-passe')
    const telemovel = page.getByRole('region', { name: 'Código do telemóvel' })
    await telemovel.getByLabel('Confirme com a sua palavra-passe').fill(credenciais().palavraPasse)
    await telemovel.getByRole('button', { name: 'Mostrar QR code' }).click()
    await expect(telemovel.getByAltText('QR code para a app de autenticação')).toBeVisible()
    const segredo = (await telemovel.locator('.select-all').innerText()).replace(/\s/g, '')
    if (CAPTURAS) await telemovel.screenshot({ path: `${CAPTURAS}/codigo-qr.png` })
    await telemovel.getByLabel('Código que a app mostra').fill(codigoDaApp(segredo))
    await telemovel.getByRole('button', { name: 'Activar código' }).click()
    await expect(telemovel.getByRole('list', { name: 'Códigos de reserva' }).getByRole('listitem')).toHaveCount(8)
    if (CAPTURAS) await telemovel.screenshot({ path: `${CAPTURAS}/codigo-reserva.png` })
    await telemovel.getByRole('button', { name: 'Já guardei' }).click()
    await expect(telemovel.getByText('Activo', { exact: true })).toBeVisible()

    // De fora: mesmo utilizador, outra sessão; sem POS nem caixa no menu.
    const fora = await browser.newContext({ extraHTTPHeaders: { 'Cf-Connecting-IP': '41.220.10.20' } })
    const remota = await fora.newPage()
    await entrar(remota)
    await remota.getByLabel('Código do telemóvel').fill(codigoDaApp(segredo, 1)) // o deste intervalo já serviu na activação
    if (CAPTURAS) await remota.screenshot({ path: `${CAPTURAS}/entrada-codigo.png` })
    await remota.getByRole('button', { name: 'Entrar', exact: true }).click()
    await expect(remota.getByText('Ligado ao servidor')).toBeVisible()
    const sessao = await (await remota.request.get('/api/auth/me')).json() as { remoto: boolean; permissoes: string[] }
    expect(sessao.remoto).toBe(true)
    expect(sessao.permissoes).not.toContain('pos.usar')
    expect(sessao.permissoes).toContain('relatorios.vendas')
    await expect(remota.getByRole('link', { name: 'POS', exact: true })).toHaveCount(0)
    if (CAPTURAS) await remota.screenshot({ path: `${CAPTURAS}/acesso-remoto-de-fora.png`, fullPage: true })

    // No restaurante, o sino avisa do aparelho novo até alguém dizer que o conhece.
    await page.reload()
    await page.getByRole('button', { name: /^Notificações/ }).click()
    await expect(page.getByText(/entrou de fora do restaurante num aparelho novo/)).toBeVisible()
    if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/sino.png` })
    await page.getByRole('link', { name: 'Ver aparelho' }).click()
    const aparelhos = page.getByRole('region', { name: 'Aparelhos que entraram de fora' })
    await expect(aparelhos.getByText('Novo', { exact: true })).toBeVisible()
    if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/acesso-remoto.png`, fullPage: true })
    await aparelhos.getByRole('button', { name: 'Conheço', exact: true }).click()
    await expect(aparelhos.getByText('Novo', { exact: true })).toHaveCount(0)

    // «Só consulta»: a mesma pessoa, de fora, deixa de poder gravar (na entrada seguinte).
    const eu = await (await page.request.get('/api/auth/me')).json() as { id: number; nomeCompleto: string }
    await page.goto('/utilizadores')
    await page.getByRole('button', { name: `Editar ${eu.nomeCompleto}`, exact: true }).click()
    await page.getByLabel('Só consulta').check()
    if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/so-consulta.png` })
    await page.getByRole('button', { name: 'Guardar', exact: true }).click()
    await expect(page.getByText('De fora só consulta').first()).toBeVisible()
    expect((await (await page.request.get(`/api/utilizadores/${eu.id}`)).json() as { soConsultaRemoto: boolean }).soConsultaRemoto).toBe(true)

    // Desligar no restaurante corta logo quem está de fora.
    await page.goto('/configuracoes?aba=acesso-remoto')
    page.once('dialog', (d) => void d.accept())
    await page.getByRole('button', { name: 'Desligar acesso remoto' }).click()
    await expect(page.getByRole('button', { name: 'Ligar acesso remoto', exact: true })).toBeVisible()
    expect((await remota.request.get('/api/saude')).status()).toBe(403)
    await remota.goto('/')
    await expect(remota.getByText('Acesso remoto desligado pelo restaurante').first()).toBeVisible()
    await fora.close()
  } finally {
    // Repõe o administrador dos testes: sem código e com tudo de fora.
    const { id, nomeCompleto, perfis } = await (await page.request.get('/api/auth/me')).json() as { id: number; nomeCompleto: string; perfis: string[] }
    await page.request.post(`/api/utilizadores/${id}/retirar-codigo-telemovel`)
    await page.request.put(`/api/utilizadores/${id}`, { data: { nomeCompleto, perfis, soConsultaRemoto: false } })
    await page.request.post('/api/configuracoes/acesso-remoto/desligar')
  }
})
