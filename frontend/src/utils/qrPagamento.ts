// QR codes de pagamento (M-Pesa, e-Mola): ler o conteúdo da foto do QR e desenhá-lo de novo, nítido, nos documentos.
import jsQR from 'jsqr'
import qrcode from 'qrcode-generator'

// Texto em UTF-8 (a biblioteca, por omissão, só guarda o byte baixo de cada carácter).
qrcode.stringToBytes = (s: string) => Array.from(new TextEncoder().encode(s))

/** Máximo aceite pelo servidor (os QR de pagamento têm umas dezenas a poucas centenas de caracteres). */
export const MAXIMO_QR = 300

/** Módulos do QR (true = preto), correcção de erros M, como no servidor. */
export function matrizQr(texto: string): boolean[][] {
  const q = qrcode(0, 'M')
  q.addData(texto, 'Byte')
  q.make()
  const n = q.getModuleCount()
  return Array.from({ length: n }, (_, l) => Array.from({ length: n }, (_, c) => q.isDark(l, c)))
}

/** SVG do QR com a margem branca de 4 módulos, no lado indicado (ex.: «32mm» ou «100%»). */
export function svgQr(texto: string, lado: string): string {
  const matriz = matrizQr(texto)
  const total = matriz.length + 8
  let caminho = ''
  matriz.forEach((linha, l) => linha.forEach((preto, c) => { if (preto) caminho += `M${c + 4} ${l + 4}h1v1h-1z` }))
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${total} ${total}" width="${lado}" height="${lado}" shape-rendering="crispEdges">`
    + `<rect width="${total}" height="${total}" fill="#fff"/><path d="${caminho}" fill="#000"/></svg>`
}

/** Lê o QR code de uma imagem (pixels RGBA). Tenta também a imagem invertida (QR claro sobre fundo escuro). */
export function lerQrDosPixels(dados: Uint8ClampedArray, largura: number, altura: number): string | null {
  const r = jsQR(dados, largura, altura, { inversionAttempts: 'attemptBoth' })
  return r && r.data.trim().length > 0 ? r.data.trim() : null
}

function carregarImagem(ficheiro: File): Promise<HTMLImageElement> {
  return new Promise((resolver, rejeitar) => {
    const url = URL.createObjectURL(ficheiro)
    const img = new Image()
    img.onload = () => { URL.revokeObjectURL(url); resolver(img) }
    img.onerror = () => { URL.revokeObjectURL(url); rejeitar(new Error('Imagem ilegível.')) }
    img.src = url
  })
}

/**
 * Lê o QR code da foto ou captura de ecrã carregada. Experimenta vários tamanhos (fotos grandes do telemóvel
 * lêem-se melhor reduzidas; capturas pequenas, ampliadas). Devolve o conteúdo, ou null se não encontrar nenhum QR.
 */
export async function lerQrDaImagem(ficheiro: File): Promise<string | null> {
  const img = await carregarImagem(ficheiro)
  const maior = Math.max(img.naturalWidth, img.naturalHeight)
  if (maior === 0) return null
  const tela = document.createElement('canvas')
  const contexto = tela.getContext('2d', { willReadFrequently: true })
  if (!contexto) return null
  for (const alvo of [1000, 1600, 700, 2200, 450]) {
    const escala = Math.min(alvo / maior, 3)
    tela.width = Math.max(1, Math.round(img.naturalWidth * escala))
    tela.height = Math.max(1, Math.round(img.naturalHeight * escala))
    contexto.fillStyle = '#fff'
    contexto.fillRect(0, 0, tela.width, tela.height)
    contexto.drawImage(img, 0, 0, tela.width, tela.height)
    const texto = lerQrDosPixels(contexto.getImageData(0, 0, tela.width, tela.height).data, tela.width, tela.height)
    if (texto) return texto
  }
  return null
}
