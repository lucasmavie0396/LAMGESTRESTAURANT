// Paginação dos menus impressos: divide o menu em blocos (títulos, subtítulos, produtos), mede-os no navegador e reparte-os por
// colunas e páginas com o tamanho exacto da folha. Assim o cabeçalho aparece em todas as páginas, as colunas enchem por igual e
// uma categoria comprida continua na coluna seguinte com «(cont.)».
import type { ItemMenu, MenuGerado } from '../../types/api'

/** Pedaço do menu que se mede e se coloca numa coluna. `grupo`: categoria principal a que pertence. */
export type Bloco =
  | { tipo: 'titulo'; texto: string; grupo: number; cont?: boolean }
  | { tipo: 'subtitulo'; texto: string; grupo: number; cont?: boolean }
  | { tipo: 'descricao'; texto: string; grupo: number }
  | { tipo: 'item'; item: ItemMenu; grupo: number; par: boolean }
  | { tipo: 'cartoes'; itens: ItemMenu[]; grupo: number; inicio: number }

/**
 * Blocos do menu. A categoria principal aparece uma vez como título e as subcategorias como subtítulos por baixo dela (em vez
 * de repetir «Pratos · Grelhados», «Pratos · Caril», …). Com `cartoes`, os produtos vão em linhas de `cartoes` cartões.
 */
export function blocosDoMenu(menu: MenuGerado, cartoes = 0): Bloco[] {
  const blocos: Bloco[] = []
  let principalAnterior: string | null = null
  let grupo = -1
  for (const s of menu.seccoes) {
    const principal = s.caminho.length > 0 ? s.caminho[0] : s.nome
    const sub = s.caminho.length > 0 ? [...s.caminho.slice(1), s.nome].join(' · ') : null
    if (principal !== principalAnterior) {
      grupo++
      blocos.push({ tipo: 'titulo', texto: principal, grupo })
      principalAnterior = principal
    }
    if (sub) blocos.push({ tipo: 'subtitulo', texto: sub, grupo })
    if (menu.mostrarDescricoes && s.descricao) blocos.push({ tipo: 'descricao', texto: s.descricao, grupo })
    if (cartoes > 0)
      for (let i = 0; i < s.itens.length; i += cartoes) blocos.push({ tipo: 'cartoes', itens: s.itens.slice(i, i + cartoes), grupo, inicio: i })
    else s.itens.forEach((item, i) => blocos.push({ tipo: 'item', item, grupo, par: i % 2 === 1 }))
  }
  return blocos
}

/** Medidas em px: altura de cada bloco (na largura da coluna) e espaços entre eles. */
export interface Medidas {
  alturas: number[]
  /** Espaço antes de um título que não está no topo da coluna. */
  espacoGrupo: number
  /** Espaço antes de um subtítulo que não vem logo a seguir ao título. */
  espacoSub: number
  /** Altura que se acrescenta ao fechar a caixa de uma categoria (modelo em caixas); 0 nos outros. */
  fecho: number
}

/** Coluna de uma página: os blocos (com os «(cont.)» que foram precisos) e a altura usada. */
export interface Coluna { blocos: Bloco[]; altura: number }
export interface Pagina { colunas: Coluna[] }

interface Contexto { titulo: number | null; sub: number | null }

const ehProduto = (b: Bloco) => b.tipo === 'item' || b.tipo === 'cartoes'

/** Espaço antes do bloco `b` numa coluna que já tem `anteriores` (topo da coluna: nenhum). */
export function espacoAntes(b: Bloco, anterior: Bloco | undefined, m: Pick<Medidas, 'espacoGrupo' | 'espacoSub'>) {
  if (!anterior) return 0
  if (b.tipo === 'titulo') return m.espacoGrupo
  if (b.tipo === 'subtitulo') return anterior.tipo === 'titulo' || anterior.tipo === 'descricao' ? 0 : m.espacoSub
  return 0
}

/**
 * Altura que tem de caber junta a partir do bloco `i`: um título ou subtítulo nunca fica sozinho no fim da coluna, vai com a
 * descrição e pelo menos 2 produtos (ou todos, se forem menos).
 */
function precisa(blocos: Bloco[], m: Medidas, i: number) {
  const b = blocos[i]
  if (ehProduto(b)) return m.alturas[i] + m.fecho
  let total = m.alturas[i]
  let produtos = 0
  for (let j = i + 1; j < blocos.length && produtos < 2; j++) {
    const s = blocos[j]
    if (s.tipo === 'titulo' || (s.tipo === 'subtitulo' && b.tipo !== 'titulo')) break
    total += m.alturas[j] + (s.tipo === 'subtitulo' ? m.espacoSub : 0)
    // Uma linha de cartões já tem vários produtos.
    if (ehProduto(s)) produtos += s.tipo === 'cartoes' ? 2 : 1
  }
  return total + m.fecho
}

/**
 * Enche uma página a partir do bloco `inicio`: coluna a coluna, até `altura` px. Ao continuar uma categoria numa coluna nova,
 * repete o título (e o subtítulo) com «(cont.)».
 */
export function encherPagina(blocos: Bloco[], m: Medidas, inicio: number, contexto: Contexto, altura: number, ncolunas: number) {
  const colunas: Coluna[] = []
  const ctx = { ...contexto }
  let i = inicio
  let col: Coluna = { blocos: [], altura: 0 }
  let originais = 0
  const por = (b: Bloco, h: number) => {
    col.altura += espacoAntes(b, col.blocos[col.blocos.length - 1], m) + h
    col.blocos.push(b)
  }
  const continuar = () => {
    if (i >= blocos.length || blocos[i].tipo === 'titulo') return
    if (ctx.titulo !== null) por({ ...blocos[ctx.titulo], cont: true } as Bloco, m.alturas[ctx.titulo])
    if (ctx.sub !== null && blocos[i].tipo !== 'subtitulo') por({ ...blocos[ctx.sub], cont: true } as Bloco, m.alturas[ctx.sub])
  }
  continuar()
  while (i < blocos.length) {
    const b = blocos[i]
    const anterior = col.blocos[col.blocos.length - 1]
    if (originais > 0 && col.altura + espacoAntes(b, anterior, m) + precisa(blocos, m, i) > altura) {
      // A caixa da categoria fecha no fim da coluna (só no modelo em caixas).
      if (b.tipo !== 'titulo') col.altura += m.fecho
      colunas.push(col)
      if (colunas.length >= ncolunas) return { colunas, fim: i, contexto: ctx }
      col = { blocos: [], altura: 0 }
      originais = 0
      continuar()
      continue
    }
    por(b, m.alturas[i])
    originais++
    if (b.tipo === 'titulo') { ctx.titulo = i; ctx.sub = null }
    if (b.tipo === 'subtitulo') ctx.sub = i
    i++
    if (i >= blocos.length || blocos[i].tipo === 'titulo') col.altura += b.tipo === 'titulo' ? 0 : m.fecho
  }
  colunas.push(col)
  return { colunas, fim: i, contexto: ctx }
}

export interface Folha {
  /** Altura disponível para as colunas na página `p` (já sem cabeçalho, pratos do dia e número). */
  disponivel: (p: number) => number
  /** Colunas da página `p`. */
  colunas: (p: number) => number
  /** Altura do rodapé (com o espaço antes), na última página. */
  rodape: number
}

/**
 * Reparte os blocos por páginas. O rodapé fica na última página (se não couber, a última página tem menos produtos). Na última
 * página as colunas ficam equilibradas (a menor altura em que tudo cabe). `ocupacao`: quanto da última página está cheio (0–1).
 */
export function paginar(blocos: Bloco[], m: Medidas, f: Folha): { paginas: Pagina[]; ocupacao: number } {
  const correr = (reservaDesde: number) => {
    const paginas: { colunas: Coluna[]; inicio: number; contexto: Contexto; altura: number }[] = []
    let i = 0
    let ctx: Contexto = { titulo: null, sub: null }
    do {
      const p = paginas.length
      const altura = Math.max(0, f.disponivel(p) - (p >= reservaDesde ? f.rodape : 0))
      const r = encherPagina(blocos, m, i, ctx, altura, f.colunas(p))
      paginas.push({ colunas: r.colunas, inicio: i, contexto: ctx, altura })
      // Uma página que não conseguiu pôr nada (bloco maior que a página) não pode repetir-se para sempre.
      i = r.fim > i ? r.fim : i + 1
      ctx = r.contexto
    } while (i < blocos.length && paginas.length < 200)
    return paginas
  }
  let paginas = correr(Number.POSITIVE_INFINITY)
  const usado = (cs: Coluna[]) => Math.max(0, ...cs.map((c) => c.altura))
  const ultima = paginas[paginas.length - 1]
  if (f.rodape > 0 && usado(ultima.colunas) + f.rodape > f.disponivel(paginas.length - 1)) paginas = correr(paginas.length - 1)

  // Equilibrar as colunas da última página: a menor altura em que os mesmos blocos cabem nas mesmas colunas. Um resto pequeno
  // (menos de 30 % da página, numa coluna) fica numa só: não se parte uma categoria pequena em duas só para equilibrar.
  const u = paginas[paginas.length - 1]
  const ncol = f.colunas(paginas.length - 1)
  const restoPequeno = u.colunas.filter((c) => c.blocos.length > 0).length <= 1 && usado(u.colunas) < 0.3 * u.altura
  if (ncol > 1 && blocos.length > 0 && !restoPequeno) {
    let baixo = 0
    let alto = u.altura
    for (let k = 0; k < 14; k++) {
      const meio = (baixo + alto) / 2
      if (encherPagina(blocos, m, u.inicio, u.contexto, meio, ncol).fim >= blocos.length) alto = meio
      else baixo = meio
    }
    u.colunas = encherPagina(blocos, m, u.inicio, u.contexto, Math.ceil(alto) + 1, ncol).colunas
  }
  const disponivel = Math.max(1, u.altura)
  return { paginas: paginas.map((p) => ({ colunas: p.colunas })), ocupacao: Math.min(1, usado(u.colunas) / disponivel) }
}
