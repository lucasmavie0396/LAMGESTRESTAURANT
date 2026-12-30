// App dos tablets actualizada a partir do servidor: a gestão pede em Configurações → Postos e o tablet recebe o pedido.
import { rmSync, writeFileSync } from 'node:fs'
import { crc32 } from 'node:zlib'
import { expect, test } from '@playwright/test'
import { criar, entrar } from './ajudas'
import { FICHEIRO_APP_VENDA } from './comum.mjs'

/** Zip com um só ficheiro, sem compressão: chega para o servidor ler a versão, como numa APK verdadeira. */
function zip(nome: string, texto: string): Buffer {
  const [n, d] = [Buffer.from(nome), Buffer.from(texto)]
  const comum = Buffer.alloc(26)
  comum.writeUInt16LE(20, 0)
  comum.writeUInt32LE(crc32(d), 10)
  comum.writeUInt32LE(d.length, 14)
  comum.writeUInt32LE(d.length, 18)
  comum.writeUInt16LE(n.length, 22)
  const local = Buffer.concat([Buffer.from('504b0304', 'hex'), comum, n, d])
  const central = Buffer.concat([Buffer.from('504b01021400', 'hex'), comum, Buffer.alloc(14), n])
  const fim = Buffer.alloc(22)
  fim.write('504b0506', 0, 'hex')
  fim.writeUInt16LE(1, 8)
  fim.writeUInt16LE(1, 10)
  fim.writeUInt32LE(central.length, 12)
  fim.writeUInt32LE(local.length, 16)
  return Buffer.concat([local, central, fim])
}

test('tablets: a app actualiza-se a partir do servidor e a gestão vê a versão de cada um', async ({ page, browser, baseURL }) => {
  test.setTimeout(180_000)
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const posto = await criar<{ id: number }>(page.request, '/api/terminais', { nome: `Posto App ${Date.now() % 100000}`, descricao: null, numero: null })
  const { codigo } = await criar<{ codigo: string }>(page.request, `/api/configuracoes/postos/${posto.id}/tablets`, { activo: true })
  const contexto = await browser.newContext({ viewport: { width: 1024, height: 700 } })
  try {
    writeFileSync(FICHEIRO_APP_VENDA, zip('assets/lamgest-app.json', '{"versao":"1.0.18","codigo":18,"chaveFixa":true}'))
    const emparelhar = (nome: string) => criar<{ token: string }>(page.request, '/api/tablets/emparelhar', { codigo, nome, modelo: 'Playwright', versao: '1.0.17' })
    const { token } = await emparelhar('Tablet Novo')
    await emparelhar('Tablet Antigo') // app com a chave provisória: nunca diz que se pode actualizar

    // O tablet, no ecrã de entrada, com a ponte da app Android.
    await contexto.addCookies([{ name: 'lamgest_aparelho', value: token, url: baseURL! }])
    await contexto.addInitScript((terminal) => {
      const w = window as unknown as { pedidos: string[] }
      w.pedidos = []
      Object.assign(window, { LamgestPDA: {
        terminalId: () => terminal, posto: () => 'Sala', destino: () => 'posto', definirDestino: () => undefined, temImpressora: () => false, colunas: () => 32,
        imprimir: () => '', configurar: () => undefined,
        versaoApp: () => JSON.stringify({ versao: localStorage.getItem('versao') ?? '1.0.17', codigo: 17, chaveFixa: true }),
        actualizarApp: (p: string) => { w.pedidos.push(p) },
      } })
    }, posto.id)
    const tablet = await contexto.newPage()
    const disse = tablet.waitForResponse((r) => r.url().endsWith('/api/tablets/aparelho/app'))
    await tablet.goto('/')
    expect(await (await disse).json()).toEqual({ actualizacao: null })
    const aviso = tablet.getByRole('status', { name: 'Actualização da app' })
    await expect(aviso).toHaveCount(0)

    await page.goto('/configuracoes?aba=postos')
    const lista = page.getByLabel('Tablets emparelhados')
    await expect(lista).toContainText('App neste servidor: 1.0.18')
    const linha = lista.getByRole('row', { name: /Tablet Novo/ })
    await expect(linha).toContainText('App desactualizada')
    await expect(lista.getByRole('row', { name: /Tablet Antigo/ })).toContainText('Troque-a à mão, pelo QR code.')
    await expect(lista).toContainText('a app instalada tem uma chave antiga')
    await lista.scrollIntoViewIfNeeded()
    await lista.screenshot({ path: 'test-results/tablets-desactualizados.png' })
    await linha.getByRole('button', { name: 'Actualizar a app de Tablet Novo' }).click()
    await expect(linha).toContainText('À espera do tablet')

    // O tablet recebe o pedido e entrega à app a versão e a impressão digital do ficheiro.
    await tablet.reload()
    await expect(aviso).toContainText('Há uma versão nova da app deste tablet.')
    await tablet.screenshot({ path: 'test-results/tablet-actualizar.png' })
    await aviso.getByRole('button', { name: 'Actualizar agora' }).click()
    const pedido = JSON.parse((await tablet.evaluate(() => (window as unknown as { pedidos: string[] }).pedidos))[0]) as { versao: string; sha256: string }
    expect(pedido.versao).toBe('1.0.18')
    expect(pedido.sha256).toMatch(/^[0-9a-f]{64}$/)
    expect((await contexto.request.get('/api/app-venda/LAMGest-Venda.apk')).status()).toBe(200)

    // Volta a abrir já com a versão nova: o aviso acaba e a gestão vê-a.
    await tablet.evaluate(() => localStorage.setItem('versao', '1.0.18'))
    const actualizada = tablet.waitForResponse((r) => r.url().endsWith('/api/tablets/aparelho/app'))
    await tablet.reload()
    expect(await (await actualizada).json()).toEqual({ actualizacao: null })
    await expect(aviso).toHaveCount(0)
    await page.reload()
    await expect(linha).toContainText('app 1.0.18')
    await expect(linha).not.toContainText('desactualizada')
  } finally {
    rmSync(FICHEIRO_APP_VENDA, { force: true })
    await contexto.close()
    await page.request.post(`/api/configuracoes/postos/${posto.id}/tablets`, { data: { activo: false } })
  }
})
