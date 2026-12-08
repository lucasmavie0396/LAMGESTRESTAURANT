// Mesas em série: escolher a zona, o prefixo e a quantidade; a zona guarda o último número para a próxima vez.
import { expect, test } from '@playwright/test'
import { criar, entrar } from './ajudas'

/** Pasta para guardar a imagem da ficha (opcional, para rever o desenho). */
const CAPTURAS = process.env.MESAS_CAPTURAS

test('mesas em série: cria várias mesas numa zona e continua no número seguinte', async ({ page }) => {
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const sufixo = String(Date.now()).slice(-5)
  const zona = await criar<{ id: number; nome: string }>(page.request, '/api/zonas', { nome: `Varanda ${sufixo}`, ordem: 50 })
  const prefixo = `V${sufixo}-`

  await page.goto('/mesas')
  await page.getByRole('button', { name: 'Gerir mesas e zonas' }).click()
  await page.getByRole('button', { name: 'Nova mesa' }).click()
  const ficha = page.getByRole('dialog')
  await expect(ficha.getByRole('button', { name: 'Várias mesas' })).toHaveAttribute('aria-pressed', 'true')
  await ficha.getByLabel('Zona').selectOption(String(zona.id))
  await expect(ficha.getByText(/Sem prefixo, as mesas ficam só com números/)).toBeVisible()
  await ficha.getByLabel('Prefixo do nome').fill(prefixo)
  await expect(ficha.getByText(`${zona.nome} ainda não tem mesas com este prefixo. Começa no 1.`)).toBeVisible()
  await ficha.getByLabel('Quantidade').fill('4')
  await ficha.getByLabel('Lugares (cada)').fill('6')
  await expect(ficha.getByRole('list', { name: 'Mesas a criar' }).getByRole('listitem')).toHaveText([1, 2, 3, 4].map((n) => prefixo + n))
  if (CAPTURAS) await ficha.screenshot({ path: `${CAPTURAS}/ficha-mesas-serie.png` })
  await ficha.getByRole('button', { name: 'Criar 4 mesas' }).click()
  await expect(ficha).toBeHidden()

  const mesas = await (await page.request.get(`/api/mesas?zonaId=${zona.id}`)).json() as { nome: string; capacidade: number }[]
  expect(mesas.map((m) => [m.nome, m.capacidade])).toEqual([1, 2, 3, 4].map((n) => [prefixo + n, 6]))

  // Da próxima vez, a zona já sugere o prefixo e o número seguinte.
  await page.getByRole('button', { name: 'Nova mesa' }).click()
  await ficha.getByLabel('Zona').selectOption(String(zona.id))
  await expect(ficha.getByLabel('Prefixo do nome')).toHaveValue(prefixo)
  await expect(ficha.getByLabel('Começar no número')).toHaveValue('5')
  await expect(ficha.getByText(`${zona.nome}: última mesa ${prefixo}4. O sistema continua no 5.`)).toBeVisible()
  if (CAPTURAS) await ficha.screenshot({ path: `${CAPTURAS}/ficha-mesas-serie-seguinte.png` })

  // «Uma mesa» continua disponível.
  await ficha.getByRole('button', { name: 'Uma mesa' }).click()
  await expect(ficha.getByLabel('Nome / número')).toBeVisible()
})
