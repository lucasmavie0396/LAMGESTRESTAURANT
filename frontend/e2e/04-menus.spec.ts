// Menus do restaurante: criar no ecrã (modelo, categorias, produtos de fora, página pública), imprimir e abrir pelo QR sem sessão.
import { join } from 'node:path'
import { expect, test, type APIRequestContext } from '@playwright/test'
import { criar, entrar } from './ajudas'

/** Pasta para guardar uma imagem de cada modelo (opcional, para rever o desenho). */
const CAPTURAS = process.env.MENU_CAPTURAS

async function catalogo(request: APIRequestContext, sufixo: string) {
  const categoria = (nome: string, categoriaPaiId: number | null, ordem: number) =>
    criar<{ id: number; nome: string }>(request, '/api/categorias', { nome: `${nome} ${sufixo}`, descricao: null, categoriaPaiId, estacaoPreparacaoId: null, cor: null, ordem })
  const produto = (nome: string, descricao: string | null, categoriaId: number, precoVenda: number) =>
    criar<{ id: number; nome: string }>(request, '/api/produtos', {
      codigo: `MN${sufixo}${Math.floor(Math.random() * 1e6)}`, codigoBarras: null, nome, descricao, categoriaId, tipo: 'Restaurante',
      precoVenda, custo: 0, taxaImpostoId: null, imagemUrl: null, enviaCozinha: true, disponivel: true, rowVersion: null,
    })
  const pratos = await categoria('Pratos', null, 1)
  const mariscos = await categoria('Mariscos', pratos.id, 1)
  const carnes = await categoria('Carnes', pratos.id, 2)
  const bebidas = await categoria('Bebidas', null, 2)
  await produto('Camarão grelhado', 'Com arroz e salada', mariscos.id, 1250)
  const lagosta = await produto('Lagosta', 'Ao peso', mariscos.id, 3000)
  await produto('Matapa com caranguejo', null, mariscos.id, 650)
  const frango = await produto('Frango à zambeziana', 'Com xima', carnes.id, 550)
  await produto('Cerveja 2M', null, bebidas.id, 90)
  return { pratos, mariscos, carnes, bebidas, lagosta, frango }
}

test('menu: criar no ecrã com categorias e produtos de fora, imprimir e abrir pelo QR sem sessão', async ({ page, browser }) => {
  test.setTimeout(240_000)
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const sufixo = String(Date.now()).slice(-5)
  const c = await catalogo(page.request, sufixo)

  await page.goto('/produtos')
  await page.getByRole('tab', { name: 'Menus' }).click()
  await page.getByRole('button', { name: 'Novo menu' }).click()
  const janela = page.getByRole('dialog')
  await janela.getByLabel('Nome do menu').fill(`Jantar ${sufixo}`)
  await janela.getByLabel('Título no menu (opcional)').fill('Ementa de jantar')
  await janela.getByRole('radio', { name: 'Escuro elegante' }).click()
  // Marcar «Pratos» marca as subcategorias; a lagosta fica de fora.
  await janela.getByLabel(c.pratos.nome, { exact: true }).check()
  await expect(janela.getByLabel(c.mariscos.nome, { exact: true })).toBeChecked()
  await janela.getByRole('button', { name: `Ver os produtos de ${c.mariscos.nome}` }).click()
  await janela.getByLabel('Lagosta').uncheck()
  await janela.getByLabel('Página pública (QR e televisor)', { exact: false }).check()
  await janela.getByLabel('Imprimir o QR no fim do menu').check()

  const previa = janela.getByTestId('previa-menu')
  await expect(previa.getByText('Camarão grelhado')).toBeVisible()
  if (CAPTURAS) await page.screenshot({ path: join(CAPTURAS, 'editor.png') })
  await expect(previa.getByText('Frango à zambeziana')).toBeVisible()
  await expect(previa.getByText('Lagosta')).toHaveCount(0)
  await expect(previa.getByText('Cerveja 2M')).toHaveCount(0)
  await janela.getByRole('button', { name: 'Guardar' }).click()
  await expect(janela).toHaveCount(0)
  await expect(page.getByRole('listitem').filter({ hasText: `Jantar ${sufixo}` })).toContainText('Escuro elegante')

  const menus = await (await page.request.get('/api/menus')).json() as { id: number; nome: string; chavePublica: string; produtosOcultos: number[] }[]
  const menu = menus.find((m) => m.nome === `Jantar ${sufixo}`)!
  expect(menu.produtosOcultos).toEqual([c.lagosta.id])

  // Folha para imprimir (com sessão): mostra o menu e o QR.
  await page.goto(`/menu/imprimir/${menu.id}`)
  await expect(page.getByRole('button', { name: 'Descarregar PDF' })).toBeVisible()
  await expect(page.locator('#root').getByText('Camarão grelhado')).toBeVisible()
  await expect(page.getByRole('img', { name: 'QR do menu' })).toBeVisible()

  // QR / televisor: sem sessão, só o que está no menu.
  const anonimo = await browser.newContext()
  const publica = await anonimo.newPage()
  await publica.goto(`/menu/${menu.chavePublica}`)
  await expect(publica.locator('#root').getByText('Ementa de jantar')).toBeVisible()
  await expect(publica.locator('#root').getByText('Matapa com caranguejo')).toBeVisible()
  await expect(publica.getByText('Lagosta')).toHaveCount(0)
  await publica.goto(`/menu/${'0'.repeat(32)}`)
  await expect(publica.getByText('Este menu já não está disponível', { exact: false })).toBeVisible()
  await anonimo.close()

  // Todos os modelos abrem com o mesmo conteúdo; os novos com o prato do dia (a lagosta, mesmo estando de fora da lista).
  const corpo = { nome: menu.nome, titulo: 'Ementa de jantar', rodape: 'Preços em MT, IVA incluído.', papel: 'A4', mostrarDescricoes: true, mostrarFotografias: false,
    mostrarQr: true, esconderIndisponiveis: true, tabelaPrecoId: null, publico: true, categorias: [c.pratos.id, c.mariscos.id, c.carnes.id, c.bebidas.id], produtosOcultos: [c.lagosta.id] }
  const novos = ['Minimalista', 'Giz', 'Costa', 'Rustico', 'Jornal', 'Triptico']
  for (const modelo of CAPTURAS ? ['Classico', 'Escuro', 'Fotografias', 'Cafe', 'Ecra', ...novos] : novos) {
    const novo = novos.includes(modelo)
    const r = await page.request.put(`/api/menus/${menu.id}`, { data: { ...corpo, modelo, papel: modelo === 'Ecra' ? 'Ecra' : 'A4', pratoDoDiaId: novo ? c.lagosta.id : null } })
    expect(r.ok()).toBeTruthy()
    await page.setViewportSize(modelo === 'Ecra' || modelo === 'Triptico' ? { width: modelo === 'Ecra' ? 1280 : 1123, height: modelo === 'Ecra' ? 720 : 794 } : { width: 794, height: 1123 })
    await page.goto(`/menu/${menu.chavePublica}${modelo === 'Ecra' ? '?tv=1' : ''}`)
    await expect(page.locator('#root').getByText('Camarão grelhado')).toBeVisible()
    if (novo) await expect(page.locator('#root').getByText('Prato do dia')).toBeVisible()
    if (CAPTURAS) await page.screenshot({ path: join(CAPTURAS, `menu-${modelo}.png`), fullPage: true })
  }

  // Vários pratos do dia: a caixa passa a «Pratos do dia», com um por linha e pela ordem escolhida.
  for (const modelo of ['Classico', 'Triptico']) {
    const r = await page.request.put(`/api/menus/${menu.id}`, { data: { ...corpo, modelo, papel: 'A4', pratosDoDia: [c.frango.id, c.lagosta.id] } })
    expect(r.ok()).toBeTruthy()
    await page.setViewportSize(modelo === 'Triptico' ? { width: 1123, height: 794 } : { width: 794, height: 1123 })
    await page.goto(`/menu/${menu.chavePublica}`)
    await expect(page.locator('#root').getByText('Pratos do dia')).toBeVisible()
    await expect(page.locator('#root').getByText('Lagosta')).toBeVisible()
    if (CAPTURAS) await page.screenshot({ path: join(CAPTURAS, `menu-${modelo}-varios-pratos.png`), fullPage: true })
  }

  // Na ficha do menu: a lista dos escolhidos, mudar a ordem e tirar.
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('/produtos')
  await page.getByRole('tab', { name: 'Menus' }).click()
  await page.getByRole('listitem').filter({ hasText: menu.nome }).getByRole('button', { name: 'Editar' }).click()
  const lista = page.getByRole('list', { name: 'Pratos do dia escolhidos' })
  await expect(lista.getByRole('listitem')).toHaveText([/Frango à zambeziana/, /Lagosta/])
  await page.getByRole('button', { name: 'Subir Lagosta' }).click()
  await expect(lista.getByRole('listitem')).toHaveText([/Lagosta/, /Frango à zambeziana/])
  if (CAPTURAS) await page.getByRole('dialog').screenshot({ path: join(CAPTURAS, 'menu-ficha-pratos-do-dia.png') })
  await page.getByRole('button', { name: 'Tirar Frango à zambeziana' }).click()
  await expect(lista.getByRole('listitem')).toHaveText([/Lagosta/])
  await page.getByLabel('Pratos do dia (opcional)').selectOption({ label: 'Frango à zambeziana' })
  await expect(lista.getByRole('listitem')).toHaveText([/Lagosta/, /Frango à zambeziana/])

  if (CAPTURAS) {
    await page.setViewportSize({ width: 390, height: 844 })
    await page.goto(`/menu/${menu.chavePublica}`)
    await expect(page.locator('#root').getByText('Camarão grelhado')).toBeVisible()
    await page.screenshot({ path: join(CAPTURAS, 'menu-telemovel.png'), fullPage: true })
  }
})
