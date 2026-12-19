// Salão ou spa: da zona à marcação, à conta no POS e ao relatório, só pelos ecrãs.
import { expect, test } from '@playwright/test'
import { criar, entrar, prepararRestaurante } from './ajudas'

/** Pasta para guardar imagens dos ecrãs (opcional, para rever o desenho). */
const CAPTURAS = process.env.MARCACOES_CAPTURAS

/** A segunda-feira da próxima semana (AAAA-MM-DD). */
function proximaSegunda() {
  const d = new Date(`${new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Maputo' }).format(new Date())}T00:00:00Z`)
  d.setUTCDate(d.getUTCDate() + ((8 - d.getUTCDay()) % 7 || 7))
  return d.toISOString().slice(0, 10)
}

test('salão: prepara a agenda, marca, recebe o cliente com a conta no POS e vê o relatório', async ({ page }) => {
  test.setTimeout(180_000)
  page.setDefaultTimeout(20_000)
  const fotografar = async (nome: string) => { if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/${nome}.png` }) }
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const sufixo = String(Date.now()).slice(-5)
  await prepararRestaurante(page.request, `S${sufixo}`, false)
  const categorias = await (await page.request.get('/api/categorias')).json() as { id: number }[]
  for (const [nome, preco] of [['Corte', 600], ['Massagem', 1500]] as const) {
    await criar(page.request, '/api/produtos', {
      codigo: `${nome.slice(0, 3)}${sufixo}`, codigoBarras: null, nome: `${nome} ${sufixo}`, descricao: null, categoriaId: categorias[0].id, tipo: 'Outro', precoVenda: preco, custo: 0,
      taxaImpostoId: null, imagemUrl: null, enviaCozinha: false, disponivel: true, rowVersion: null,
    })
  }
  const cliente = await criar<{ id: number }>(page.request, '/api/clientes', { tipo: 'Particular', nome: `Marta ${sufixo}`, telefone: '84 111 2222' })

  // Sem zona de salão, o menu não mostra as marcações; criada a zona, aparece.
  const menu = page.getByRole('navigation', { name: 'Menu principal' })
  await expect(menu.getByRole('link', { name: 'Reservas' })).toBeVisible()
  await expect(menu.getByRole('link', { name: 'Marcações' })).toHaveCount(0)
  await page.goto('/mesas')
  await page.getByRole('button', { name: 'Gerir mesas e zonas' }).click()
  await page.getByLabel('Nova zona').fill(`Spa ${sufixo}`)
  await page.getByLabel('Tipo de zona').selectOption('Servicos')
  await page.getByRole('button', { name: 'Criar zona' }).click()
  await expect(page.getByRole('button', { name: `Editar zona Spa ${sufixo}` })).toBeVisible()
  await fotografar('1-zona')
  const zonas = await (await page.request.get('/api/zonas')).json() as { id: number; nome: string }[]
  for (const n of [1, 2]) await criar(page.request, '/api/mesas', { nome: `Cadeira ${n} ${sufixo}`, zonaId: zonas.find((z) => z.nome === `Spa ${sufixo}`)!.id, capacidade: 1, rowVersion: null })

  await menu.getByRole('link', { name: 'Início' }).click()
  await menu.getByRole('link', { name: 'Marcações' }).click()
  await expect(page.getByText('A agenda ainda não está preparada')).toBeVisible()
  await page.getByRole('button', { name: 'Serviços e profissionais' }).click()
  const ficha = page.getByRole('dialog')
  for (const [nome, minutos] of [['Corte', '30'], ['Massagem', '60']]) {
    await page.getByRole('button', { name: 'Acrescentar serviço' }).click()
    await ficha.getByLabel('Pesquisar produto').fill(`${nome} ${sufixo}`)
    await ficha.getByRole('button', { name: new RegExp(`${nome} ${sufixo}`) }).click()
    await ficha.getByLabel('Duração (minutos)').fill(minutos)
    await ficha.getByRole('button', { name: 'Guardar' }).click()
    await expect(ficha).toBeHidden()
  }
  for (const nome of ['Ana', 'Rosa']) {
    await page.getByRole('button', { name: 'Novo profissional' }).click()
    await ficha.getByLabel('Nome', { exact: true }).fill(`${nome} ${sufixo}`)
    if (nome === 'Rosa') await fotografar('2-profissional')
    await ficha.getByRole('button', { name: 'Guardar' }).click()
    await expect(ficha).toBeHidden()
  }
  await fotografar('3-preparar')

  // Marcação com dois serviços, cliente com ficha, pela grelha do dia.
  const dia = proximaSegunda()
  await page.getByRole('button', { name: 'Dia', exact: true }).click()
  await page.getByLabel('Dia', { exact: true }).fill(dia)
  await page.getByRole('button', { name: `Marcar com Ana ${sufixo} às 09:00` }).click()
  await ficha.getByLabel('Nome do cliente').fill(`Marta ${sufixo}`)
  await ficha.getByRole('button', { name: `Marta ${sufixo} · 841112222` }).click()
  await expect(ficha.getByText('Cliente com ficha')).toBeVisible()
  await ficha.getByLabel('Serviço 1', { exact: true }).selectOption({ label: `Corte ${sufixo} · 30 min` })
  await ficha.getByRole('button', { name: 'Outro serviço' }).click()
  await ficha.getByLabel('Serviço 2', { exact: true }).selectOption({ label: `Massagem ${sufixo} · 1 h` })
  await ficha.getByLabel('Profissional do serviço 2').selectOption({ label: `Rosa ${sufixo}` })
  await expect(ficha.getByText('Acaba às 10:30')).toBeVisible()
  await expect(ficha.getByRole('button', { name: '09:00' })).toHaveAttribute('aria-pressed', 'true')
  await fotografar('4-marcar')
  await ficha.getByRole('button', { name: 'Guardar' }).click()
  await expect(ficha).toBeHidden()
  const bloco = page.getByRole('button', { name: `Marta ${sufixo}, Corte ${sufixo}, 09:00, Pendente` })
  await expect(bloco).toBeVisible()
  await expect(page.getByRole('button', { name: `Marta ${sufixo}, Massagem ${sufixo}, 09:30, Pendente` })).toBeVisible()
  await fotografar('5-dia')
  await page.getByRole('button', { name: 'Semana', exact: true }).click()
  await expect(page.getByRole('button', { name: `Marta ${sufixo}, 09:00, Pendente` })).toBeVisible()
  await fotografar('6-semana')
  await page.getByRole('button', { name: 'Dia', exact: true }).click()

  // Outra pessoa na mesma hora com a Ana: recusado com o motivo.
  await page.getByRole('button', { name: 'Nova marcação' }).click()
  await ficha.getByLabel('Nome do cliente').fill('Sem ficha')
  await ficha.getByLabel('Serviço 1', { exact: true }).selectOption({ label: `Corte ${sufixo} · 30 min` })
  await ficha.getByLabel('Profissional do serviço 1').selectOption({ label: `Ana ${sufixo}` })
  await ficha.getByLabel('Hora', { exact: true }).fill('09:15')
  await ficha.getByRole('button', { name: 'Guardar' }).click()
  await expect(ficha.getByText(/já tem uma marcação nesse horário/)).toBeVisible()
  await ficha.getByRole('button', { name: 'Cancelar' }).click()

  // O cliente chega: a conta abre no POS com os serviços.
  await bloco.click()
  await fotografar('7-detalhe')
  await ficha.getByRole('button', { name: 'Chegou: abrir conta' }).click()
  await expect(page).toHaveURL(/\/pos/)
  await expect(page.getByText(`Massagem ${sufixo}`).first()).toBeVisible()
  await expect(page.getByText(`Marta ${sufixo}`).first()).toBeVisible()
  await fotografar('8-conta')

  // Histórico na ficha do cliente e notas de saúde.
  await page.goto('/clientes')
  await page.getByLabel('Pesquisar clientes').fill(`Marta ${sufixo}`)
  await page.getByRole('cell', { name: new RegExp(`^Marta ${sufixo}`) }).click()
  await expect(ficha.getByRole('heading', { name: 'Marcações' })).toBeVisible()
  await ficha.getByLabel('Notas de saúde').fill('Alergia a amoníaco')
  await ficha.getByRole('button', { name: 'Guardar notas' }).click()
  await expect(page.getByText('Notas de saúde guardadas.')).toBeVisible()
  await fotografar('9-cliente')
  const notas = await (await page.request.get(`/api/clientes/${cliente.id}/notas-saude`)).json() as { texto: string }
  expect(notas.texto).toBe('Alergia a amoníaco')

  await page.goto('/relatorios?tipo=operacao&vista=marcacoes')
  await page.getByRole('button', { name: 'Personalizado' }).click()
  await page.getByLabel('Até').fill(dia)
  await page.getByLabel('De', { exact: true }).fill(dia)
  await expect(page.getByRole('cell', { name: `Rosa ${sufixo}`, exact: true })).toBeVisible()
  await fotografar('10-relatorio')

  // As outras zonas e as reservas ficam como estavam: o lugar do salão não aparece nas reservas.
  await page.goto('/reservas')
  await page.getByRole('button', { name: 'Nova reserva' }).click()
  await ficha.getByLabel('Pessoas').fill('1')
  await expect(ficha.getByRole('option', { name: new RegExp(`Mesa MS${sufixo}`) })).toHaveCount(1)
  await expect(ficha.getByRole('option', { name: new RegExp(`Cadeira 1 ${sufixo}`) })).toHaveCount(0)
})
