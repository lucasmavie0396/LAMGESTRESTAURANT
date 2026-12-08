/**
 * Mesa aberta por outro utilizador que o utilizador actual não pode ver nem lançar (sem a permissão pos.mesas-outros).
 * O servidor recusa sempre; aqui serve para mostrar o aviso antes de tentar.
 */
export function mesaDeOutro(mesa: { responsavelId?: number | null }, utilizadorId: number | undefined, veMesasDeOutros: boolean) {
  return !!mesa.responsavelId && mesa.responsavelId !== utilizadorId && !veMesasDeOutros
}

export const avisoMesaDeOutro = (mesa: { nome: string; responsavel?: string | null }) =>
  `A mesa ${mesa.nome} foi aberta por ${mesa.responsavel ?? 'outro utilizador'}. Não tem permissão para ver nem lançar em mesas de outros utilizadores.`

/** A zona aparece neste posto? Sem postos escolhidos (ou sem posto conhecido), aparece em todos. */
export function zonaNoPosto(zona: { postos?: number[] | null }, terminalId: number | null) {
  return !terminalId || !zona.postos?.length || zona.postos.includes(terminalId)
}

/** Mesas das zonas que aparecem neste posto (o servidor volta a verificar ao abrir a conta). */
export function mesasDoPosto<M extends { zonaId: number }>(mesas: M[], zonas: { id: number; postos?: number[] | null }[] | null | undefined, terminalId: number | null) {
  if (!terminalId || !zonas) return mesas
  const fora = new Set(zonas.filter((z) => !zonaNoPosto(z, terminalId)).map((z) => z.id))
  return fora.size === 0 ? mesas : mesas.filter((m) => !fora.has(m.zonaId))
}

/** Nomes da série: prefixo + número (o prefixo guarda espaços no fim: «Mesa » → «Mesa 1»). */
export function nomesSerie(prefixo: string, inicio: number, quantidade: number) {
  const p = prefixo.trimStart()
  return Array.from({ length: Math.max(0, quantidade) }, (_, i) => `${p}${inicio + i}`)
}
