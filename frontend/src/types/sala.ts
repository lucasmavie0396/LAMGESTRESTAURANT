// Sala: zonas e mesas. (reexportados por api.ts)

// ---------- Sala ----------

export type EstadoMesa = 'Livre' | 'Ocupada' | 'Reservada' | 'Indisponivel'

export interface Zona {
  id: number
  nome: string
  ordem: number
  activo: boolean
  numeroMesas: number
  /** Tabela de preço das mesas desta zona (vazio = preço normal). */
  tabelaPrecoId?: number | null
  tabelaPreco?: string | null
  /** Postos (terminais) onde as mesas desta zona aparecem; vazio = todos. */
  postos?: number[]
}

export interface Mesa {
  id: number
  nome: string
  zonaId: number
  zonaNome: string
  capacidade: number
  estado: EstadoMesa
  ocupadaDesdeUtc: string | null
  activo: boolean
  pedidosAbertos: number
  totalAberto: number
  rowVersion: string
  /** Utilizador responsável pelo pedido aberto (quem abriu a mesa, ou a quem foi passada). */
  responsavelId?: number | null
  responsavel?: string | null
}

/** Sugestão para criar mesas em série numa zona (GET /api/mesas/serie/sugestao). */
export interface SugestaoSerieMesas {
  prefixo: string
  proximoNumero: number
  /** Maior mesa da zona com este prefixo. */
  ultimaMesa: string | null
  /** Outra zona que já usa este prefixo. */
  zonaDoPrefixo: string | null
}
