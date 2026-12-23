// Reserva de uma zona com sinal: conflito, recibo, mesa no POS, desconto na conta, sobra devolvida e relatório.
import { expect, test } from '@playwright/test'
import { criar, entrar, escolherMesaNaZona, mostrarTodosProdutos, prepararRestaurante } from './ajudas'

/** Pasta para guardar imagens dos ecrãs (opcional, para rever o desenho). */
const CAPTURAS = process.env.RESERVAS_CAPTURAS

test('reserva uma zona com sinal, desconta-o na conta e devolve o que sobra', async ({ page }) => {
  test.setTimeout(150_000)
  page.setDefaultTimeout(20_000)
  const fotografar = async (nome: string) => { if (CAPTURAS) await page.screenshot({ path: `${CAPTURAS}/${nome}.png` }) }
  await page.addInitScript(() => { window.print = () => {} })
  await entrar(page)
  await expect(page.getByText('Ligado ao servidor')).toBeVisible()
  const sufixo = String(Date.now()).slice(-5)
  const { mesa, terminal, zona } = await prepararRestaurante(page.request, `R${sufixo}`, false)
  // Os testes anteriores podem ter deixado um caixa aberto a este utilizador: usa-se esse.
  const resposta = await page.request.post('/api/caixa/dias', { data: { data: null, observacoes: null } })
  expect([201, 409]).toContain(resposta.status())
  const sessao = await page.request.post('/api/caixa/sessoes', { data: { terminalId: terminal.id, fundoInicial: 1000, observacoes: null } })
  let terminalId = terminal.id
  if (!sessao.ok()) {
    const abertas = await (await page.request.get('/api/caixa/sessoes?estado=Aberta&tamanho=100')).json() as { itens: { id: number; abertaPor: string }[] }
    const minha = abertas.itens.find((s) => s.abertaPor === 'Administrador E2E')!
    terminalId = (await (await page.request.get(`/api/caixa/sessoes/${minha.id}`)).json() as { terminalId: number }).terminalId
  }
  await page.evaluate((id) => localStorage.setItem('lamgest.terminalId', String(id)), terminalId)

  // Começa daqui a 20 minutos: a mesa já aparece coberta no POS.
  const partes = (d: Date) => Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Maputo', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
    .formatToParts(d).map((p) => [p.type, p.value]))
  const p = partes(new Date(Date.now() + 20 * 60_000))
  const dia = `${p.year}-${p.month}-${p.day}`
  await page.goto('/reservas')
  await page.getByLabel('Dia', { exact: true }).fill(dia)
  await page.getByRole('button', { name: 'Nova reserva' }).click()
  const ficha = page.getByRole('dialog')
  await ficha.getByRole('button', { name: 'Zona', exact: true }).click()
  const opcao = await ficha.getByRole('option', { name: new RegExp(`^${zona} ·`) }).getAttribute('value')
  await ficha.getByLabel('Zona a reservar').selectOption(opcao!)
  await ficha.getByLabel('Nome do cliente').fill(`Ana ${sufixo}`)
  await ficha.getByLabel('Evento (opcional)').fill('Aniversário')
  await ficha.getByLabel('Pessoas').fill('9')
  await ficha.getByLabel('Hora do início').fill(`${p.hour}:${p.minute}`)
  await ficha.getByLabel('Valor combinado (MT, opcional)').fill('2000')
  await ficha.getByLabel('Sinal recebido agora (MT, opcional)').fill('500')
  await ficha.getByLabel('Método do sinal').selectOption({ label: 'Dinheiro' })
  await ficha.getByLabel('Reservar mesmo assim').check() // 9 pessoas para 4 lugares
  await fotografar('1-formulario')
  await ficha.getByRole('button', { name: 'Guardar', exact: true }).click()
  await expect(ficha).toBeHidden()
  const linha = page.getByRole('listitem').filter({ hasText: `Ana ${sufixo}` })
  await expect(linha).toContainText(`Zona ${zona}`)
  await expect(linha).toContainText(/por usar 500,00/)
  await fotografar('2-lista')

  // A mesa da zona já não se reserva nesse horário: diz com quem é o conflito.
  await page.getByRole('button', { name: 'Nova reserva' }).click()
  await ficha.getByLabel('Mesa (opcional)').selectOption(String(mesa.id))
  await ficha.getByLabel('Nome do cliente').fill('Outro cliente')
  await ficha.getByLabel('Hora do início').fill(`${p.hour}:${p.minute}`)
  await ficha.getByRole('button', { name: 'Guardar', exact: true }).click()
  await expect(ficha.getByRole('alert')).toContainText(`Ana ${sufixo}`)
  await fotografar('3-conflito')
  await ficha.getByRole('button', { name: 'Cancelar', exact: true }).click()

  // Recibo: um só documento para 58 mm, 80 mm e A4.
  const reservas = await (await page.request.get(`/api/reservas?desde=${dia}&ate=${dia}`)).json() as { id: number; nomeCliente: string }[]
  const id = reservas.find((r) => r.nomeCliente === `Ana ${sufixo}`)!.id
  const recibo = await criar<{ documento: { titulo: string; linhas: { texto: string }[] } }>(page.request, `/api/reservas/${id}/recibo`, { terminalId: null, semImpressora: true })
  expect(recibo.documento.titulo).toMatch(/^Recibo de reserva RR-/)
  if (CAPTURAS) {
    for (const papel of [58, 80, 210]) {
      const html = await page.evaluate(async ([d, largura]) => {
        const modulo = await import(/* @vite-ignore */ `${location.origin}/src/utils/impressaoDocumento.ts`)
        return modulo.htmlDocumento(d, largura, null, 1, false) as string
      }, [recibo.documento, papel] as const)
      const folha = await page.context().newPage()
      await folha.setViewportSize({ width: papel === 210 ? 794 : papel === 80 ? 303 : 220, height: 700 })
      await folha.setContent(html)
      await folha.screenshot({ path: `${CAPTURAS}/recibo-${papel}.png`, fullPage: true })
      await folha.close()
    }
  }

  // POS: a mesa mostra a reserva e abrir pede confirmação.
  await page.goto('/pos')
  await page.getByRole('button', { name: 'Mesa', exact: true }).click()
  await escolherMesaNaZona(page.getByRole('dialog'), zona, new RegExp(`^${mesa.nome}`))
  await expect(page.getByRole('dialog')).toContainText(`Zona reservada por Ana ${sufixo}`)
  await fotografar('4-pos-reservada')
  await page.getByRole('button', { name: 'Ocupar mesmo assim' }).click()
  await mostrarTodosProdutos(page)
  await page.getByRole('button', { name: new RegExp(`Frango R${sufixo}`) }).click()
  const painel = page.getByLabel('Pedido actual')
  await painel.getByRole('button', { name: /^Enviar/ }).click()
  await painel.getByRole('button', { name: /^Pagar 450,50/ }).click()
  const pagamento = page.getByRole('dialog')
  await pagamento.getByRole('button', { name: 'Sinal de reserva' }).click()
  await pagamento.getByLabel('Reserva', { exact: true }).selectOption(String(id))
  await fotografar('5-pagamento')
  await pagamento.getByRole('button', { name: /^Confirmar 450,50/ }).click()
  await expect(painel.getByRole('button', { name: /^Pagar 450,50/ })).toHaveCount(0)

  // O cliente chegou (ficou marcado pelo pagamento); ao concluir, o que sobrou devolve-se com motivo.
  await page.goto('/reservas')
  await page.getByLabel('Dia', { exact: true }).fill(dia)
  await expect(linha).toContainText('Chegou')
  await expect(linha).toContainText(/por usar 49,50/)
  await linha.getByRole('button', { name: 'Concluir' }).click()
  await ficha.getByRole('button', { name: 'Devolver ao cliente' }).click()
  await ficha.getByLabel('Devolver por').selectOption({ label: 'Dinheiro' })
  await ficha.getByLabel('Motivo (obrigatório)').fill('Sobrou do sinal')
  await fotografar('6-acerto')
  await ficha.getByRole('button', { name: 'Concluir reserva' }).click()
  await expect(ficha).toBeHidden()
  await expect(linha).toContainText('Concluída')
  await expect(linha).not.toContainText('por usar')

  // Fecho do dia: os sinais têm secção própria (não são vendas).
  const estado = await (await page.request.get('/api/caixa/dias/estado')).json() as { aberto: { id: number } }
  const fecho = await page.request.get(`/api/relatorios/documento?tipo=FechoDia&diaId=${estado.aberto.id}`)
  expect(fecho.ok()).toBeTruthy()
  expect(await fecho.text()).toContain('Sinais de reservas')
  await page.goto('/caixa')
  await page.getByRole('button', { name: 'Fechar Dia' }).click()
  const seccao = ficha.getByRole('heading', { name: 'Sinais de reservas (não são vendas)' })
  await seccao.scrollIntoViewIfNeeded()
  await fotografar('9-caixa')

  await page.goto('/relatorios?tipo=sinais')
  await expect(page.getByRole('cell', { name: `Ana ${sufixo}` })).toHaveCount(3) // recebido, descontado e devolvido
  await fotografar('7-relatorio')
  await page.goto('/configuracoes?aba=documentos-pos')
  await page.getByLabel('Condições no recibo de reserva').scrollIntoViewIfNeeded()
  await fotografar('8-configuracoes')
})
