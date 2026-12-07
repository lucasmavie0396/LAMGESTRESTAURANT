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
}

export const ESTILOS: Record<ModeloMenu, Estilo> = {
  Classico: { fundo: '#FBF7EE', texto: '#2C2C2A', destaque: '#854F0B', suave: '#5F5E5A', linha: '#888780', letra: 'Georgia, "Times New Roman", serif' },
  Escuro: { fundo: '#1E1E1C', texto: '#F1EFE8', destaque: '#EF9F27', suave: '#B4B2A9', linha: '#5F5E5A', letra: '"Segoe UI", system-ui, sans-serif' },
  Fotografias: { fundo: '#FFFFFF', texto: '#2C2C2A', destaque: '#0F6E56', suave: '#5F5E5A', linha: '#D3D1C7', letra: '"Segoe UI", system-ui, sans-serif' },
  Cafe: { fundo: '#FBEAF0', texto: '#4B1528', destaque: '#993556', suave: '#72243E', linha: '#ED93B1', letra: '"Segoe UI", system-ui, sans-serif', painel: '#FFFFFF' },
  Ecra: { fundo: '#1E1E1C', texto: '#F1EFE8', destaque: '#F0997B', suave: '#B4B2A9', linha: '#444441', letra: '"Segoe UI", system-ui, sans-serif' },
}

/** Nome dos modelos, pela ordem em que se escolhem. */
export const MODELOS: { valor: ModeloMenu; nome: string; descricao: string }[] = [
  { valor: 'Classico', nome: 'Clássico', descricao: 'Papel creme, letra com serifa, pontilhado até ao preço' },
  { valor: 'Escuro', nome: 'Escuro elegante', descricao: 'Fundo escuro com dourado, em colunas' },
  { valor: 'Fotografias', nome: 'Com fotografias', descricao: 'Cartões com a imagem de cada produto' },
  { valor: 'Cafe', nome: 'Café', descricao: 'Cores suaves e lista simples' },
  { valor: 'Ecra', nome: 'Ecrã / TV', descricao: 'Horizontal e letra grande, para um televisor' },
]

export const PAPEIS: { valor: PapelMenu; nome: string }[] = [
  { valor: 'A4', nome: 'A4' },
  { valor: 'A5', nome: 'A5' },
  { valor: 'A3', nome: 'A3' },
  { valor: 'Ecra', nome: 'Ecrã 16:9' },
]

/** Cor de fundo do modelo (para pintar a página inteira atrás do menu). */
export const fundoModelo = (modelo: ModeloMenu) => ESTILOS[modelo].fundo

/** Tamanho da folha para o @page da impressão. */
export const tamanhoPagina = (papel: PapelMenu) => (papel === 'Ecra' ? 'A4 landscape' : papel)


/** Endereço público do menu (o do QR). */
export const enderecoPublico = (chave: string) => `${window.location.origin}/menu/${chave}`

export function colunas(modelo: ModeloMenu, papel: PapelMenu): number {
  const ecra = papel === 'Ecra' || modelo === 'Ecra'
  if (modelo === 'Fotografias') return ecra ? 4 : papel === 'A3' ? 4 : papel === 'A5' ? 2 : 3
  if (ecra) return 3
  if (modelo === 'Classico') return papel === 'A3' ? 2 : 1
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
