// Escolha das categorias de um menu: uma subcategoria só aparece com a categoria de cima (como no servidor).

export interface NoCategoria { id: number; categoriaPaiId: number | null }

function filhasDe(categorias: NoCategoria[]) {
  const filhas = new Map<number, number[]>()
  for (const c of categorias)
    if (c.categoriaPaiId !== null) filhas.set(c.categoriaPaiId, [...(filhas.get(c.categoriaPaiId) ?? []), c.id])
  return filhas
}

/** A categoria e todas as que estão por baixo dela. */
export function descendentes(categorias: NoCategoria[], id: number): number[] {
  const filhas = filhasDe(categorias)
  const r: number[] = []
  const pilha = [id]
  while (pilha.length) {
    const c = pilha.pop()!
    if (r.includes(c)) continue
    r.push(c)
    pilha.push(...(filhas.get(c) ?? []))
  }
  return r
}

/** As categorias acima desta (pai, avô…). */
export function ascendentes(categorias: NoCategoria[], id: number): number[] {
  const porId = new Map(categorias.map((c) => [c.id, c]))
  const r: number[] = []
  let pai = porId.get(id)?.categoriaPaiId ?? null
  while (pai !== null && !r.includes(pai)) {
    r.push(pai)
    pai = porId.get(pai)?.categoriaPaiId ?? null
  }
  return r
}

/**
 * Marcar uma categoria marca também as de baixo (aparece tudo o que tem) e as de cima (senão não apareceria); desmarcar
 * tira-a com as de baixo.
 */
export function alternarCategoria(categorias: NoCategoria[], escolhidas: number[], id: number, marcar: boolean): number[] {
  const conjunto = new Set(escolhidas)
  if (marcar) for (const c of [...descendentes(categorias, id), ...ascendentes(categorias, id)]) conjunto.add(c)
  else for (const c of descendentes(categorias, id)) conjunto.delete(c)
  return [...conjunto].sort((a, b) => a - b)
}

/** Categorias que aparecem de facto: escolhidas e com todas as de cima escolhidas. */
export function categoriasVisiveis(categorias: NoCategoria[], escolhidas: number[]): Set<number> {
  const marcadas = new Set(escolhidas)
  return new Set(categorias.filter((c) => marcadas.has(c.id) && ascendentes(categorias, c.id).every((a) => marcadas.has(a))).map((c) => c.id))
}
