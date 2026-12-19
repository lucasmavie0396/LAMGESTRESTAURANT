// Códigos de permissão usados no frontend (o catálogo completo e a verificação real estão no backend).
// No frontend servem apenas para esconder opções; a API recusa sempre o que não for permitido.

export const P = {
  dashboardVer: 'dashboard.ver',
  utilizadoresGerir: 'utilizadores.gerir',
  perfisGerir: 'perfis.gerir',
  produtosVer: 'produtos.ver',
  produtosGerir: 'produtos.gerir',
  produtosAlterarPreco: 'produtos.alterar-preco',
  posUsar: 'pos.usar',
  posMesasOutros: 'pos.mesas-outros',
  mesasVer: 'mesas.ver',
  mesasGerir: 'mesas.gerir',
  cozinhaActualizar: 'cozinha.actualizar',
  caixaOperar: 'caixa.operar',
  caixaMovimentos: 'caixa.movimentos',
  caixaVerTodas: 'caixa.ver-todas',
  caixaDia: 'caixa.dia',
  caixaDiaAnular: 'caixa.dia-anular',
  caixaDiaReabrir: 'caixa.dia-reabrir',
  configuracoesGerir: 'configuracoes.gerir',
  lojasMudar: 'lojas.mudar',
  cartoesVer: 'cartoes.ver',
  cartoesGerir: 'cartoes.gerir',
  cartoesCliente: 'cartoes.cliente',
  facturacaoVer: 'facturacao.ver',
  facturacaoEmitir: 'facturacao.emitir',
  facturacaoAnular: 'facturacao.anular',
} as const

export const NOMES_MODULOS: Record<string, string> = {
  dashboard: 'Dashboard',
  utilizadores: 'Utilizadores',
  perfis: 'Perfis',
  produtos: 'Produtos',
  pos: 'POS',
  mesas: 'Mesas',
  cozinha: 'Cozinha',
  pagamentos: 'Pagamentos',
  caixa: 'Caixa',
  stock: 'Stock',
  receitas: 'Fichas técnicas',
  compras: 'Compras',
  clientes: 'Clientes',
  reservas: 'Reservas',
  marcacoes: 'Marcações (salão e spa)',
  delivery: 'Delivery',
  despesas: 'Despesas',
  funcionarios: 'Funcionários',
  facturacao: 'Facturação',
  cartoes: 'Cartões Evento',
  relatorios: 'Relatórios',
  auditoria: 'Auditoria',
  lojas: 'Lojas',
  acesso: 'Acesso remoto',
  configuracoes: 'Configurações',
}

/**
 * Módulos opcionais escolhidos na licença (iguais a ModulosLicenca/ModulosPermissoes no servidor). Os essenciais (POS, mesas, caixa,
 * produtos, clientes, facturação, relatórios…) vêm sempre. As permissões de um módulo excluído ficam desligadas para todos.
 */
export const MODULOS_LICENCA: { codigo: string; nome: string; prefixos: string[] }[] = [
  { codigo: 'cartoes', nome: 'Cartões Evento', prefixos: ['cartoes.'] },
  { codigo: 'reservas', nome: 'Reservas e marcações', prefixos: ['reservas.', 'marcacoes.'] },
  { codigo: 'delivery', nome: 'Delivery', prefixos: ['delivery.'] },
  { codigo: 'cozinha', nome: 'Cozinha (ecrã)', prefixos: ['cozinha.'] },
  { codigo: 'stock', nome: 'Stock e Compras', prefixos: ['stock.', 'compras.', 'receitas.'] },
  { codigo: 'despesas', nome: 'Despesas', prefixos: ['despesas.'] },
  { codigo: 'funcionarios', nome: 'Funcionários e Assiduidade', prefixos: ['funcionarios.', 'assiduidade.'] },
  { codigo: 'promocoes', nome: 'Promoções', prefixos: ['promocoes.'] },
  { codigo: 'lojas', nome: 'Lojas ligadas', prefixos: ['lojas.'] },
  { codigo: 'acesso-remoto', nome: 'Acesso remoto', prefixos: ['acesso.remoto'] },
]

/** Módulo opcional da licença a que a permissão pertence (undefined = essencial). */
export function moduloLicencaDe(permissao: string) {
  return MODULOS_LICENCA.find((m) => m.prefixos.some((p) => (p.endsWith('.') ? permissao.startsWith(p) : permissao === p)))
}

/** A permissão está desligada porque o seu módulo não está incluído na licença. */
export function foraDaLicenca(permissao: string, excluidos: string[] | null | undefined) {
  const m = excluidos?.length ? moduloLicencaDe(permissao) : undefined
  return !!m && !!excluidos?.includes(m.codigo)
}
