import type { BaseComparacao, ClasseMenu } from '../../types/api'

/** Classes da engenharia do menu: nome, o que fazer e a cor da etiqueta. */
export const CLASSES: Record<ClasseMenu, { nome: string; accao: string; cor: 'verde' | 'azul' | 'amarelo' | 'vermelho' | 'cinza' }> = {
  Estrela: { nome: 'Estrela', accao: 'Vende muito e dá boa margem: manter e destacar.', cor: 'verde' },
  CavaloBatalha: { nome: 'Cavalo de batalha', accao: 'Vende muito mas dá pouca margem: rever o preço ou o custo da ficha.', cor: 'azul' },
  QuebraCabeca: { nome: 'Quebra-cabeça', accao: 'Dá boa margem mas vende pouco: promover ou mudar o lugar no menu.', cor: 'amarelo' },
  Cao: { nome: 'Cão', accao: 'Vende pouco e dá pouca margem: reformular ou retirar.', cor: 'vermelho' },
  SemCusto: { nome: 'Sem custo', accao: 'Sem ficha técnica nem custo de referência: não se classifica.', cor: 'cinza' },
}
export const ORDEM_CLASSES: ClasseMenu[] = ['Estrela', 'CavaloBatalha', 'QuebraCabeca', 'Cao', 'SemCusto']

/** Com que período se compara (separador «Comparação»). */
export const BASES_COMPARACAO: { base: BaseComparacao; titulo: string }[] = [
  { base: 'PeriodoAnterior', titulo: 'Período anterior' },
  { base: 'AnoAnterior', titulo: 'Ano anterior' },
]
