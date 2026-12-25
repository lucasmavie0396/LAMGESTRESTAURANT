import { api } from '../api/cliente'
import type { DocumentoImpressao } from '../types/api'
import type { LarguraPapel } from './impressaoDocumento'

/** PDF pronto a mostrar no visualizador da aplicação. */
export interface PdfPronto { url: string; titulo: string; impressora: string }
export const EVENTO_PDF = 'lamgest:pdf'

/**
 * Gera o PDF do documento no servidor e abre-o no visualizador da aplicação. Não usa a janela de impressão nem as impressoras do
 * Windows: com a «Microsoft XPS Document Writer» como predefinida, a janela de impressão gravava em OXPS.
 */
export async function abrirEmPdf(documento: DocumentoImpressao, larguraPapelMm: LarguraPapel) {
  const pdf = await api.post<PdfPronto>('/api/impressao/pdf', { documento, larguraPapelMm })
  window.dispatchEvent(new CustomEvent<PdfPronto>(EVENTO_PDF, { detail: pdf }))
}

export type DestinoLocal = 'pdf' | 'navegador'
const chave = (grupo: string) => `lamgest.imprimir.destino.${grupo}`

/** A última escolha deste posto (PDF ou impressora deste computador), por grupo de documentos. */
export function destinoLocal(grupo: string, padrao: DestinoLocal): DestinoLocal {
  try {
    const v = localStorage.getItem(chave(grupo))
    return v === 'pdf' || v === 'navegador' ? v : padrao
  } catch {
    return padrao
  }
}
export function guardarDestinoLocal(grupo: string, destino: DestinoLocal) {
  try { localStorage.setItem(chave(grupo), destino) } catch { /* sem armazenamento: só esta vez */ }
}
