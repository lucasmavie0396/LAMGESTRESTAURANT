/**
 * «Dividir em partes iguais»: valor de uma parte quando faltam `partes` partes por pagar. As primeiras levam o valor
 * arredondado para baixo ao cêntimo; os cêntimos que sobram ficam para a última (com 1 parte, é o que está em dívida).
 * Calcula-se sempre a partir do que está em dívida, por isso os pagamentos anteriores (iguais ou não) já contam.
 */
export function valorParte(emDivida: number, partes: number): number {
  const cent = Math.round(emDivida * 100)
  const n = Math.max(1, Math.floor(partes))
  return n === 1 ? cent / 100 : Math.floor(cent / n) / 100
}

/** Valor da última parte (fica com os cêntimos que sobram). */
export function valorUltimaParte(emDivida: number, partes: number): number {
  const n = Math.max(1, Math.floor(partes))
  return Math.round((emDivida - valorParte(emDivida, n) * (n - 1)) * 100) / 100
}

const chave = (pedidoId: number) => `lamgest.divisao.${pedidoId}`

/** Partes que ainda faltam pagar nesta conta, guardadas neste posto depois de pagar uma parte. */
export function partesGuardadas(pedidoId: number): number | null {
  const v = Number(sessionStorage.getItem(chave(pedidoId)))
  return Number.isInteger(v) && v >= 1 ? v : null
}

export function guardarPartes(pedidoId: number, partes: number | null) {
  if (partes && partes >= 1) sessionStorage.setItem(chave(pedidoId), String(partes))
  else sessionStorage.removeItem(chave(pedidoId))
}
