// Tablet com o servidor em baixo: consultar as mesas, anotar pedidos e enviá-los uma só vez quando ele volta.
import { expect, test } from '@playwright/test'
import { criar, entrar, garantirDiaAberto, prepararRestaurante } from './ajudas'

interface PedidoApi { id: number; total: number; itens: { nomeProduto: string; quantidade: number; estadoCozinha: string }[] }

test('tablet sem servidor: consulta as mesas, anota e envia uma só vez quando o servidor volta', async ({ page }) => {
  test.setTimeout(180_000)
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  await garantirDiaAberto(page.request)
  const { mesa, zona } = await prepararRestaurante(page.request, 'SS', false)
  const zonaId = ((await (await page.request.get('/api/zonas')).json()) as { id: number; nome: string }[]).find((z) => z.nome === zona)!.id
  const livre = await criar<{ id: number; nome: string }>(page.request, '/api/mesas', { nome: 'MLIVRE', zonaId, capacidade: 2, rowVersion: null })
  const frango = ((await (await page.request.get('/api/produtos?pesquisa=Frango%20SS')).json()) as { itens: { id: number }[] }).itens[0].id
  const aberta = await page.request.post('/api/pedidos', { headers: { 'Idempotency-Key': crypto.randomUUID() },
    data: { tipo: 'Mesa', mesaId: mesa.id, numeroPessoas: 0, confirmarMesaReservada: false, itens: [{ produtoId: frango, quantidade: 1, observacoes: 'bem passado' }] } })
  expect(aberta.ok(), await aberta.text()).toBeTruthy()
  const conta = await aberta.json() as PedidoApi

  // A ponte da app Android, com o armazenamento próprio.
  await page.addInitScript(() => Object.assign(window, { LamgestPDA: {
    terminalId: () => 0, posto: () => 'Sala', destino: () => 'posto', definirDestino: () => undefined, temImpressora: () => false, colunas: () => 32,
    imprimir: () => '', configurar: () => undefined,
    guardar: (k: string, t: string) => { localStorage.setItem(`app:${k}`, t); return true }, ler: (k: string) => localStorage.getItem(`app:${k}`) ?? '',
  } }))
  await page.setViewportSize({ width: 1024, height: 700 })
  const menuCopiado = page.waitForResponse((r) => r.url().includes('/api/produtos') && r.url().includes('tamanho=200'))
  const mesasCopiadas = page.waitForResponse((r) => r.url().endsWith('/api/pos/copia'))
  await page.goto('/pos')
  await Promise.all([menuCopiado, mesasCopiadas])
  await page.waitForTimeout(500)

  // Corte: nenhum pedido chega ao servidor.
  await page.route('**/api/**', (r) => r.abort())
  await page.getByRole('button', { name: 'Ver mesas e anotar pedidos' }).click({ timeout: 30_000 })
  const painel = page.getByRole('region', { name: 'Mesas sem servidor' })
  await expect(painel.getByText(/^Dados das \d\d:\d\d$/)).toBeVisible()
  await page.screenshot({ path: 'test-results/sem-servidor-mesas.png' })
  await painel.getByRole('button', { name: new RegExp(`^${mesa.nome}`) }).click()
  await expect(painel.getByRole('article')).toContainText('Frango SS')
  await expect(painel.getByRole('article')).toContainText('bem passado')
  await page.screenshot({ path: 'test-results/sem-servidor-conta.png' })
  await painel.getByRole('button', { name: 'Anotar pedido' }).click()
  await painel.getByRole('searchbox', { name: 'Pesquisar produto' }).fill('frango ss')
  await painel.getByRole('button', { name: /^Frango SS/ }).click()
  await painel.getByRole('button', { name: 'Mais Frango SS' }).click()
  await page.screenshot({ path: 'test-results/sem-servidor-anotar.png' })
  // Num PDA tudo continua ao alcance.
  await page.setViewportSize({ width: 360, height: 720 })
  await expect(painel.getByRole('button', { name: 'Concluir' })).toBeInViewport()
  await expect(painel.getByRole('button', { name: /^Frango SS/ })).toBeInViewport()
  await painel.getByRole('button', { name: 'Mais Frango SS' }).click()
  await painel.getByRole('button', { name: 'Menos Frango SS' }).click()
  await expect(painel.getByLabel('Quantidade de Frango SS')).toHaveValue('2')
  await expect(painel.getByLabel('Quantidade de Frango SS')).toBeInViewport({ ratio: 1 })
  await page.screenshot({ path: 'test-results/sem-servidor-pda.png' })
  await page.setViewportSize({ width: 1024, height: 700 })
  await painel.getByRole('button', { name: 'Concluir' }).click()
  await painel.getByRole('button', { name: 'Voltar' }).click()
  await painel.getByRole('button', { name: /^MLIVRE/ }).click()
  await painel.getByRole('button', { name: 'Anotar pedido' }).click()
  await painel.getByRole('searchbox', { name: 'Pesquisar produto' }).fill('frango ss')
  await painel.getByRole('button', { name: /^Frango SS/ }).click()
  await painel.getByRole('button', { name: 'Concluir' }).click()

  // O servidor volta e a app é aberta de novo: os pedidos continuam no aparelho.
  await page.unroute('**/api/**')
  await page.reload()
  await expect(page.getByText('Há 2 pedidos em espera por enviar.')).toBeVisible({ timeout: 30_000 })
  await page.getByRole('button', { name: 'Rever e enviar' }).click()
  const cartao = (nome: string) => page.getByRole('listitem', { name: `Pedido em espera da mesa ${nome}` })
  await expect(cartao(mesa.nome).getByRole('button', { name: 'Enviar', exact: true })).toBeEnabled()
  await page.screenshot({ path: 'test-results/sem-servidor-rever.png' })

  // A resposta perde-se depois de o servidor gravar: repetir não lança outra vez.
  await page.route('**/api/pedidos/espera', async (r) => { await r.fetch(); await r.abort() }, { times: 1 })
  await cartao(mesa.nome).getByRole('button', { name: 'Enviar', exact: true }).click()
  await cartao(mesa.nome).getByRole('button', { name: 'Enviar de novo' }).click()
  await expect(cartao(mesa.nome)).toHaveCount(0)
  const final = await (await page.request.get(`/api/pedidos/${conta.id}`)).json() as PedidoApi
  expect(final.total).toBe(1351.5)
  expect(final.itens.every((i) => i.estadoCozinha === 'Pendente')).toBeTruthy()

  await cartao(livre.nome).getByRole('button', { name: 'Enviar', exact: true }).click()
  await expect(page.getByText('Não há pedidos em espera.')).toBeVisible()
  const contas = (await (await page.request.get('/api/pos/copia')).json()) as { contas: { mesaId: number; total: number }[] }
  expect(contas.contas.filter((c) => c.mesaId === livre.id).map((c) => c.total)).toEqual([450.5])
})
