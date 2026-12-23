// Tipos comuns (páginas, sessão, utilizadores). (reexportados por api.ts)

// Contratos da API (espelho dos DTOs do backend).

export interface Pagina<T> {
  itens: T[]
  total: number
  numeroPagina: number
  tamanhoPagina: number
}

export interface SessaoUtilizador {
  id: number
  nomeUtilizador: string
  nomeCompleto: string
  perfis: string[]
  permissoes: string[]
  deveAlterarPalavraPasse: boolean
  /** Sessão aberta pelo link externo do restaurante (acesso remoto): sem vender, cobrar, caixa nem cozinha. */
  remoto?: boolean
  /** De fora do restaurante só pode consultar. */
  soConsulta?: boolean
}

export interface EstadoSaude {
  api: boolean
  baseDados: boolean
  migracoesPendentes: boolean
  horaServidorUtc: string
}

export interface UtilizadorResumo {
  id: number
  nomeUtilizador: string
  nomeCompleto: string
  activo: boolean
  deveAlterarPalavraPasse: boolean
  bloqueadoAteUtc: string | null
  ultimoLoginUtc: string | null
  perfis: string[]
  /** Tem código de entrada (PIN) para o ecrã táctil. */
  temPin: boolean
  /** Aparece como botão no ecrã de entrada táctil. */
  ecraTactil: boolean
  /** Postos onde aparece e pode entrar (vazio = todos). */
  postos?: number[] | null
  /** Pelo acesso remoto só consulta. */
  soConsultaRemoto?: boolean
  /** Tem o código do telemóvel activo para entrar de fora. */
  codigoTelemovel?: boolean
}

/** Valida; AExpirar (≤ 15 dias); Tolerancia (expirou há ≤ 7 dias); Expirada, Inexistente, Invalida e Suspensa (pela LAM Company) bloqueiam as gravações. */
export type EstadoLicenca = 'Valida' | 'AExpirar' | 'Tolerancia' | 'Expirada' | 'Inexistente' | 'Invalida' | 'Suspensa'
export interface EstadoLicencaDto {
  estado: EstadoLicenca
  bloqueada: boolean
  mensagem: string
  nomeComercial: string | null
  nuit: string | null
  validaAte: string | null
  diasRestantes: number | null
  /** Só com o bloqueio «relógio atrasado»: o pedido a dar à LAM Company para o código de desbloqueio. */
  pedidoDesbloqueio?: string | null
  /** A licença tem a verificação pela internet (suspensão/reactivação pela LAM Company). */
  verificacaoRemota?: boolean
  /** Última consulta bem-sucedida pela internet (UTC). */
  verificadaEmUtc?: string | null
  /** Módulos opcionais que a licença não inclui (códigos de MODULOS_LICENCA): menus escondidos, permissões desligadas no servidor. */
  modulosExcluidos?: string[] | null
}
/** Resultado de «Verificar agora»: consultado = houve resposta pela internet. */
export interface VerificacaoRemotaDto { consultado: boolean; mensagem: string; estado: EstadoLicencaDto }
export interface LicencaDto { licencaId: string; nomeComercial: string; nuit: string; emitidaEm: string; validaAte: string; activadaEmUtc: string; activadaPor: string | null
  /** Retirada com o código de instalação: fica no histórico, mas já não vale. */
  retiradaEmUtc?: string | null; retiradaPor?: string | null; motivoRetirada?: string | null }

/** O que diz a licença a pôr no lugar da actual (validade já com um fim publicado pela internet). */
export interface LicencaLidaDto { nomeComercial: string; nuit: string; emitidaEm: string; validaAte: string; modulosExcluidos: string[] | null }

/** Botão do ecrã de entrada táctil. */
/** `algarismos`: tamanho do código, para entrar logo ao último; null = não se sabe (código antigo). */
export interface UtilizadorTactil { id: number; nome: string; algarismos?: number | null }

/** Utilizador na escolha de quem aparece num posto. */
export interface UtilizadorDoPosto { id: number; nome: string; perfis: string[]; aparece: boolean; todosOsPostos: boolean }

export interface PerfilResumo {
  id: number
  nome: string
  descricao: string | null
  sistema: boolean
  numeroUtilizadores: number
  permissoes: string[]
}

export interface PermissaoInfo {
  codigo: string
  modulo: string
  descricao: string
}
