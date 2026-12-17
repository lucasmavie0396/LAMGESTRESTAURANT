// Modelos de menu: cores, nomes, tamanhos e endereços (usados pelo desenho, pelo editor e pela página do menu).
import type { ModeloMenu, PapelMenu } from '../../types/api'

export interface Estilo {
  fundo: string
  texto: string
  destaque: string
  suave: string
  linha: string
  letra: string
  /** Fundo do painel por dentro da página (modelo café); vazio = sem painel. */
  painel?: string
  /**
   * Cabeçalho: ao centro, à esquerda, numa faixa de cor de ponta a ponta, como o título de um jornal, numa barra de cor à
   * esquerda de cada página (lateral) ou ao centro entre faixas com padrão de capulana.
   */
  cabecalho?: 'centro' | 'esquerda' | 'faixa' | 'jornal' | 'lateral' | 'capulana'
  /**
   * Título das categorias: maiúsculas (padrão), maiúsculas espaçadas, giz, sublinhado, itálico, barra de cor, entre filetes
   * (ornamento) ou no topo de uma caixa que envolve a categoria.
   */
  seccao?: 'maiusculas' | 'espacado' | 'giz' | 'sublinhado' | 'italico' | 'barra' | 'ornamento' | 'caixa'
  /** Linha de cada produto: normal, às riscas (lista de preços), com foto redonda, ao centro, ou dentro da caixa da categoria. */
  produto?: 'normal' | 'riscas' | 'foto' | 'centro' | 'caixa'
  /** Cor das riscas alternadas (lista de preços). */
  risca?: string
  /** Pontilhado entre o nome e o preço. */
  pontilhado?: boolean
  /** Régua entre as colunas (jornal). */
  regua?: boolean
  /** Faixa de cor no fim da folha (costa: areia). */
  faixaFim?: string
}

export const ESTILOS: Record<ModeloMenu, Estilo> = {
  Classico: { fundo: '#FBF7EE', texto: '#2C2C2A', destaque: '#854F0B', suave: '#5F5E5A', linha: '#888780', letra: 'Georgia, "Times New Roman", serif' },
  Escuro: { fundo: '#1E1E1C', texto: '#F1EFE8', destaque: '#EF9F27', suave: '#B4B2A9', linha: '#5F5E5A', letra: '"Segoe UI", system-ui, sans-serif' },
  Fotografias: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#0F6E56', suave: '#5F5E5A', linha: '#D3D1C7', letra: '"Segoe UI", system-ui, sans-serif' },
  Cafe: { fundo: '#FBEAF0', texto: '#4B1528', destaque: '#993556', suave: '#72243E', linha: '#ED93B1', letra: '"Segoe UI", system-ui, sans-serif', painel: '#FFFFFF' },
  Ecra: { fundo: '#1E1E1C', texto: '#F1EFE8', destaque: '#F0997B', suave: '#B4B2A9', linha: '#444441', letra: '"Segoe UI", system-ui, sans-serif' },
  Minimalista: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#2C2C2A', suave: '#5F5E5A', linha: '#B4B2A9', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'centro', seccao: 'espacado' },
  Giz: { fundo: '#2B3A2E', texto: '#F1EFE8', destaque: '#FAC775', suave: '#C0DD97', linha: '#97C459', letra: '"Segoe Print", "Bradley Hand", "Comic Sans MS", cursive', cabecalho: 'centro', seccao: 'giz' },
  Costa: { fundo: '#E6F1FB', texto: '#042C53', destaque: '#185FA5', suave: '#0C447C', linha: '#85B7EB', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'faixa', seccao: 'sublinhado', faixaFim: '#FAC775' },
  Rustico: { fundo: '#D9C3A0', texto: '#412402', destaque: '#633806', suave: '#633806', linha: '#854F0B', letra: 'Georgia, "Times New Roman", serif', cabecalho: 'centro', seccao: 'italico', pontilhado: true },
  Jornal: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#2C2C2A', suave: '#5F5E5A', linha: '#888780', letra: 'Georgia, "Times New Roman", serif', cabecalho: 'jornal', seccao: 'sublinhado', regua: true },
  Triptico: { fundo: '#F1EFE8', texto: '#2C2C2A', destaque: '#993C1D', suave: '#5F5E5A', linha: '#888780', letra: '"Segoe UI", system-ui, sans-serif' },
  BarraLateral: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#0F6E56', suave: '#5F5E5A', linha: '#D3D1C7', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'lateral', seccao: 'sublinhado' },
  ListaPrecos: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#2C2C2A', suave: '#5F5E5A', linha: '#D3D1C7', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'esquerda', seccao: 'barra', produto: 'riscas', risca: '#F1EFE8' },
  FotosLista: { fundo: '#FFFDF8', texto: '#2C2C2A', destaque: '#D85A30', suave: '#5F5E5A', linha: '#E8E2D6', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'centro', produto: 'foto' },
  Gourmet: { fundo: '#1F1B2D', texto: '#F3EEE3', destaque: '#C9A45C', suave: '#B9B2A6', linha: '#4A4458', letra: 'Georgia, "Times New Roman", serif', cabecalho: 'centro', seccao: 'ornamento', produto: 'centro' },
  Capulana: { fundo: '#FAEEDA', texto: '#412402', destaque: '#993C1D', suave: '#633806', linha: '#BA7517', letra: '"Segoe UI", system-ui, sans-serif', cabecalho: 'capulana', pontilhado: true },
  Bistro: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#993C1D', suave: '#5F5E5A', linha: '#D3D1C7', letra: 'Georgia, "Times New Roman", serif', cabecalho: 'centro', seccao: 'caixa', produto: 'caixa' },
}

/** Cores do padrão de capulana (faixas no topo e no fim de cada página). */
export const CORES_CAPULANA = ['#D85A30', '#0F6E56', '#EF9F27', '#412402']

/** Nome dos modelos, pela ordem em que se escolhem. */
export const MODELOS: { valor: ModeloMenu; nome: string; descricao: string }[] = [
  { valor: 'Classico', nome: 'Clássico', descricao: 'Papel creme, letra com serifa, pontilhado até ao preço' },
  { valor: 'Escuro', nome: 'Escuro elegante', descricao: 'Fundo escuro com dourado, em colunas' },
  { valor: 'Fotografias', nome: 'Com fotografias', descricao: 'Cartões com a imagem de cada produto' },
  { valor: 'Cafe', nome: 'Café', descricao: 'Cores suaves e lista simples' },
  { valor: 'Ecra', nome: 'Ecrã / TV', descricao: 'Horizontal e letra grande, para um televisor' },
  { valor: 'Minimalista', nome: 'Minimalista', descricao: 'Branco, letras espaçadas e linhas finas; gasta pouca tinta' },
  { valor: 'Giz', nome: 'Quadro de giz', descricao: 'Parece escrito à mão num quadro' },
  { valor: 'Costa', nome: 'Costa / tropical', descricao: 'Azul do mar e areia, com faixa no topo' },
  { valor: 'Rustico', nome: 'Rústico', descricao: 'Papel kraft, letra com serifa e pontilhado' },
  { valor: 'Jornal', nome: 'Jornal', descricao: 'Título de jornal e colunas com réguas; muitos produtos numa folha' },
  { valor: 'Triptico', nome: 'Tríptico (dobrar em 3)', descricao: 'Folha deitada em três partes, com capa; dobra-se como um folheto' },
  { valor: 'BarraLateral', nome: 'Barra lateral', descricao: 'Faixa de cor à esquerda com o logotipo e o nome em cada página' },
  { valor: 'ListaPrecos', nome: 'Lista de preços', descricao: 'Compacta, às riscas; ideal para bebidas e listas longas' },
  { valor: 'FotosLista', nome: 'Fotos em lista', descricao: 'Foto redonda, nome, descrição e preço de cada produto' },
  { valor: 'Gourmet', nome: 'Gourmet', descricao: 'Fundo escuro, tudo ao centro, filetes dourados e letra com serifa' },
  { valor: 'Capulana', nome: 'Capulana', descricao: 'Faixas com padrão de capulana no topo e no fim de cada página' },
  { valor: 'Bistro', nome: 'Bistrô em caixas', descricao: 'Cada categoria dentro de uma caixa com contorno' },
]

export const PAPEIS: { valor: PapelMenu; nome: string }[] = [
  { valor: 'A4', nome: 'A4' },
  { valor: 'A5', nome: 'A5' },
  { valor: 'A3', nome: 'A3' },
  { valor: 'Ecra', nome: 'Ecrã 16:9' },
]

/** Cor de fundo do modelo (para pintar a página inteira atrás do menu). */
export const fundoModelo = (modelo: ModeloMenu) => ESTILOS[modelo].fundo

/** Largura e altura da folha em mm (o tríptico e o ecrã são deitados; o ecrã imprime-se em A4). */
export function dimensoesFolha(papel: PapelMenu, modelo?: ModeloMenu): [number, number] {
  const [l, a] = papel === 'A5' ? [148, 210] : papel === 'A3' ? [297, 420] : [210, 297]
  return papel === 'Ecra' || modelo === 'Triptico' ? [a, l] : [l, a]
}

/** Tamanho da folha para o @page da impressão (o tríptico é deitado). */
export const tamanhoPagina = (papel: PapelMenu, modelo?: ModeloMenu) =>
  papel === 'Ecra' ? 'A4 landscape' : modelo === 'Triptico' ? `${papel} landscape` : papel


/** Endereço público do menu (o do QR). */
export const enderecoPublico = (chave: string) => `${window.location.origin}/menu/${chave}`

export function colunas(modelo: ModeloMenu, papel: PapelMenu): number {
  const ecra = papel === 'Ecra' || modelo === 'Ecra'
  if (modelo === 'Fotografias') return ecra ? 4 : papel === 'A3' ? 4 : papel === 'A5' ? 2 : 3
  // Tríptico: as duas partes de dentro (a terceira é a capa).
  if (modelo === 'Triptico') return 2
  if (ecra) return 3
  if (modelo === 'Jornal') return papel === 'A3' ? 4 : papel === 'A5' ? 2 : 3
  if (modelo === 'Classico') return papel === 'A3' ? 2 : 1
  if (modelo === 'Gourmet' || modelo === 'FotosLista') return papel === 'A3' ? 3 : papel === 'A5' ? 1 : 2
  return papel === 'A3' ? 3 : papel === 'A5' ? 1 : 2
}

export function iniciais(nome: string) {
  const partes = nome.trim().split(/\s+/).filter(Boolean)
  return ((partes[0]?.[0] ?? '') + (partes.length > 1 ? partes[partes.length - 1][0] : '')).toUpperCase() || 'M'
}

/** O que o endereço pede: `/menu/{chave}` (público, QR ou televisor com ?tv=1) ou `/menu/imprimir/{id}` (com sessão). */
export function rotaMenu(caminho: string, pesquisa: string): { tipo: 'publico'; chave: string; tv: boolean } | { tipo: 'imprimir'; id: number } | null {
  const imprimir = /^\/menu\/imprimir\/(\d+)\/?$/.exec(caminho)
  if (imprimir) return { tipo: 'imprimir', id: Number(imprimir[1]) }
  const publico = /^\/menu\/([0-9a-f]{32})\/?$/.exec(caminho)
  if (publico) return { tipo: 'publico', chave: publico[1], tv: new URLSearchParams(pesquisa).get('tv') === '1' }
  return null
}
