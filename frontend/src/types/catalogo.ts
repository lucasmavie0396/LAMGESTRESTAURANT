// Catálogo: produtos, categorias, impostos. (reexportados por api.ts)

// ---------- Catálogo ----------

export type TipoProduto = 'Restaurante' | 'Bar' | 'Outro'

export interface Categoria {
  id: number
  nome: string
  descricao: string | null
  categoriaPaiId: number | null
  categoriaPaiNome: string | null
  estacaoPreparacaoId: number | null
  estacaoPreparacaoNome: string | null
  cor: string | null
  ordem: number
  activo: boolean
  numeroProdutosActivos: number
  /** Impressora dos talões; vazio = herda da categoria principal (ou regras automáticas). */
  impressoraId: number | null
  impressoraNome: string | null
  /** Só para o stock (matérias-primas): não aparece no POS; as subcategorias de uma categoria oculta também não. */
  ocultaNoPos?: boolean
  /** Postos onde a categoria aparece no POS (vazio = todos); as subcategorias respeitam os da principal. */
  postos?: number[]
  /** Todos os produtos (activos e inactivos): ao apagar a categoria passam para outra. */
  numeroProdutos?: number
}

export interface Produto {
  unidadeMedidaId: number | null
  unidade: string
  armazemId: number | null
  armazem: string | null
  /** No POS: pede a quantidade ao lançar. */
  pedeQuantidade: boolean
  /** Preço livre: o POS pede o preço ao lançar (só com a permissão pos.preco-livre). */
  pedePreco?: boolean
  /** Código do produto na balança (PLU), lido das etiquetas com peso ou preço. */
  codigoBalanca?: number | null
  /** No POS: pede a escolha dos acompanhamentos ao lançar. */
  temAcompanhamentos?: boolean
  /** Preços nas tabelas de preço activas (as que faltam usam o preço normal). */
  precos?: { tabelaPrecoId: number; preco: number }[] | null
  id: number
  codigo: string
  codigoBarras: string | null
  nome: string
  descricao: string | null
  categoriaId: number
  categoriaNome: string
  tipo: TipoProduto
  precoVenda: number
  custo: number
  taxaImpostoId: number | null
  taxaImpostoNome: string | null
  taxaImpostoPercentagem: number | null
  imagemUrl: string | null
  enviaCozinha: boolean
  disponivel: boolean
  activo: boolean
  /** Versão (base64) para concorrência optimista. */
  rowVersion: string
  /** Impressora dos talões; vazio = a da categoria. */
  impressoraId: number | null
  impressoraNome: string | null
  /** A venda baixa o stock (artigo e ficha técnica 1:1 criados automaticamente). */
  controlaStock: boolean
  /** Artigo de stock do produto (ficha técnica 1:1), se existir. */
  artigoId: number | null
}

export interface TaxaImposto {
  id: number
  nome: string
  percentagem: number
  activo: boolean
}

export interface EstacaoPreparacao {
  id: number
  nome: string
  activo: boolean
  armazemId: number | null
  armazem: string | null
}

/** Tabela de preço (por zona ou «Retalho» no balcão). */
export interface TabelaPreco { id: number; nome: string; descricao: string | null; activo: boolean; produtos: number; zonas: string[]; retalho: boolean }

/** Preço do produto na tabela do pedido; sem preço nessa tabela, o preço normal. */
export function precoNaTabela(p: { precoVenda: number; precos?: { tabelaPrecoId: number; preco: number }[] | null }, tabelaPrecoId: number | null | undefined) {
  const proprio = tabelaPrecoId == null ? undefined : p.precos?.find((x) => x.tabelaPrecoId === tabelaPrecoId)?.preco
  return proprio ?? p.precoVenda
}

export type TipoPromocao = 'PrecoEspecial' | 'DescontoPercentagem' | 'DescontoValor' | 'LeveXPagueY'
/** Promoção por datas e horário. Dias (bit 0 = segunda) e modos (bit 0 = mesa, 1 = balcão, 2 = take away, 3 = delivery): 0 = todos. */
export interface Promocao {
  id: number; nome: string; tipo: TipoPromocao; valor: number; leve: number | null; pague: number | null
  dataInicio: string; dataFim: string; horaInicio: string; horaFim: string; diasSemana: number; modos: number; activo: boolean
  produtos: { id: number; nome: string }[]; categorias: { id: number; nome: string }[]; zonas: { id: number; nome: string }[]
  emVigor: boolean; vendidos: number
}
/** Promoção em vigor de um produto (o servidor volta a decidir ao lançar). */
export interface PromocaoProdutoAgora { produtoId: number; promocaoId: number; nome: string; tipo: TipoPromocao; valor: number; leve: number | null; pague: number | null }

/** Preço de uma unidade com a promoção (no «leve X pague Y» é o preço normal: a oferta vê-se no pedido). */
export function precoComPromocao(preco: number, p: Pick<PromocaoProdutoAgora, 'tipo' | 'valor'> | null | undefined) {
  if (!p) return preco
  switch (p.tipo) {
    case 'PrecoEspecial': return Math.min(preco, p.valor)
    case 'DescontoPercentagem': return Math.round(preco * (1 - Math.min(100, Math.max(0, p.valor)) / 100) * 100) / 100
    case 'DescontoValor': return Math.max(0, preco - p.valor)
    default: return preco
  }
}

// ---------- Menus do restaurante ----------

export type ModeloMenu = 'Classico' | 'Escuro' | 'Fotografias' | 'Cafe' | 'Ecra' | 'Minimalista' | 'Giz' | 'Costa' | 'Rustico' | 'Jornal' | 'Triptico'
  | 'BarraLateral' | 'ListaPrecos' | 'FotosLista' | 'Gourmet' | 'Capulana' | 'Bistro'
export type PapelMenu = 'A4' | 'A5' | 'A3' | 'Ecra'

/** Menu guardado: categorias que aparecem e produtos que ficam de fora. */
export interface Menu {
  id: number
  nome: string
  titulo: string | null
  rodape: string | null
  modelo: ModeloMenu
  papel: PapelMenu
  mostrarDescricoes: boolean
  mostrarFotografias: boolean
  mostrarQr: boolean
  esconderIndisponiveis: boolean
  tabelaPrecoId: number | null
  tabelaPreco: string | null
  publico: boolean
  chavePublica: string
  activo: boolean
  categorias: number[]
  produtosOcultos: number[]
  /** «#RRGGBB» no lugar da cor do modelo; null = a do modelo. */
  corDestaque?: string | null
  letraGrande?: boolean
  /** O primeiro dos pratos do dia (antigo: um só); null = nenhum. */
  pratoDoDiaId?: number | null
  /** Produtos da caixa «Prato(s) do dia», pela ordem; vazio = sem destaque. */
  pratosDoDia?: number[]
  /** Ajusta a letra à folha: menos páginas, ou encher a folha quando sobra espaço. */
  ajustarPagina?: boolean
}

export interface ItemMenu { id: number; nome: string; descricao: string | null; preco: number; imagem: string | null }
/** Categoria escolhida com os seus produtos; «caminho» são as categorias acima dela. */
export interface SeccaoMenu { categoriaId: number; nome: string; descricao: string | null; caminho: string[]; itens: ItemMenu[] }

/** Menu pronto a desenhar, com os preços de agora. «chavePublica» só vem quando o menu é público (para o QR). */
export interface MenuGerado {
  id: number
  nome: string
  titulo: string | null
  rodape: string | null
  modelo: ModeloMenu
  papel: PapelMenu
  mostrarDescricoes: boolean
  mostrarFotografias: boolean
  mostrarQr: boolean
  estabelecimento: string
  logotipo: string | null
  simboloMoeda: string
  chavePublica: string | null
  seccoes: SeccaoMenu[]
  corDestaque?: string | null
  letraGrande?: boolean
  pratoDoDia?: ItemMenu | null
  /** Pratos do dia pela ordem do menu (os indisponíveis já ficaram de fora). */
  pratosDoDia?: ItemMenu[]
  ajustarPagina?: boolean
}
