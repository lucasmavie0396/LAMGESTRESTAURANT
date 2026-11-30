import { describe, expect, it } from 'vitest'
import type { DocumentoImpressao } from '../types/api'
import { htmlDocumento, papelConfigurado, posicaoRodape } from './impressaoDocumento'
import { lerQrDosPixels, matrizQr, svgQr } from './qrPagamento'

const MPESA = '00020101021126360014mz.co.vm.mpesa0110841234567520400005303943'

/** «Fotografia» do QR: cada módulo com 6 píxeis e a margem branca de 4 módulos. */
function pixeis(texto: string) {
  const matriz = matrizQr(texto)
  const escala = 6
  const lado = (matriz.length + 8) * escala
  const dados = new Uint8ClampedArray(lado * lado * 4).fill(255)
  matriz.forEach((linha, l) => linha.forEach((preto, c) => {
    if (!preto) return
    for (let y = 0; y < escala; y++)
      for (let x = 0; x < escala; x++) {
        const i = (((l + 4) * escala + y) * lado + (c + 4) * escala + x) * 4
        dados[i] = dados[i + 1] = dados[i + 2] = 0
      }
  }))
  return { dados, lado }
}

describe('QR codes de pagamento', () => {
  it('o QR gerado lê-se de novo com o mesmo conteúdo (também com acentos)', () => {
    for (const texto of [MPESA, 'e-Mola: 86 123 4567 · Restaurante João']) {
      const { dados, lado } = pixeis(texto)
      expect(lerQrDosPixels(dados, lado, lado)).toBe(texto)
    }
  })

  it('uma imagem sem QR não devolve nada', () => {
    const dados = new Uint8ClampedArray(200 * 200 * 4).fill(255)
    expect(lerQrDosPixels(dados, 200, 200)).toBeNull()
  })

  it('o SVG tem a margem branca e o lado pedido', () => {
    const svg = svgQr(MPESA, '32mm')
    const total = matrizQr(MPESA).length + 8
    expect(svg).toContain(`viewBox="0 0 ${total} ${total}"`)
    expect(svg).toContain('width="32mm"')
  })
})

describe('QR no documento impresso pelo navegador', () => {
  const documento: DocumentoImpressao = {
    titulo: 'Conta',
    linhas: [
      { texto: 'TOTAL', direita: '1 400,00 MT', alinhamento: 'Esquerda', negrito: true, grande: false, separador: false },
      { texto: '', direita: null, alinhamento: 'Esquerda', negrito: false, grande: false, separador: true, soTalao: true },
      { texto: 'Provedor do sistema: LAM Company', direita: null, alinhamento: 'Centro', negrito: false, grande: false, separador: false, soTalao: true },
    ],
    qr: [{ nome: 'M-Pesa', conteudo: MPESA, legenda: '84 123 4567' }, { nome: 'e-Mola', conteudo: 'EMOLA:861234567' }],
  }

  it('sai depois do total e antes do provedor, lado a lado em 80 mm', () => {
    expect(posicaoRodape(documento.linhas)).toBe(1)
    const html = htmlDocumento(documento, 80, null, 1, false)
    const [total, qr, provedor] = ['TOTAL', 'Pague por M-Pesa ou e-Mola', 'Provedor do sistema'].map((t) => html.indexOf(t))
    expect(total).toBeGreaterThan(0)
    expect(qr).toBeGreaterThan(total)
    expect(provedor).toBeGreaterThan(qr)
    expect(html.match(/<svg /g)).toHaveLength(2)
    expect(html).toContain('style="width:33mm"')
    expect(html).toContain('84 123 4567')
  })

  it('em 58 mm um por baixo do outro; sem QR não muda nada', () => {
    expect(htmlDocumento(documento, 58, null, 1, false)).toContain('style="width:100%"')
    expect(htmlDocumento({ ...documento, qr: null }, 80, null, 1, false)).not.toContain('<svg')
  })

  it('o papel escolhido para o documento vale na impressão pelo navegador', () => {
    const publicas = { destinos: { conta: { impressoraId: null, papel: 210 as const } } } as unknown as Parameters<typeof papelConfigurado>[0]
    expect(papelConfigurado(publicas, 'conta', 80)).toBe(210)
    expect(papelConfigurado(publicas, 'venda-dinheiro', 80)).toBe(80)
  })
})
