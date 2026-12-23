// Sala: zonas e mesas. (reexportados por api.ts)

// ---------- Sala ----------

export type EstadoMesa = 'Livre' | 'Ocupada' | 'Reservada' | 'Indisponivel'

/** Servicos = salão ou spa: as mesas são os lugares (cadeiras, salas) da agenda de marcações. */
export type TipoZona = 'Restaurante' | 'Servicos'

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
  /** Quadrícula da planta da sala (casas). */
  plantaColunas?: number
  plantaLinhas?: number
  /** Versão da planta, a enviar ao gravar (409 se outra pessoa gravou entretanto). */
  plantaVersao?: number
  tipo?: TipoZona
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
  /** Posição na planta da zona (casa do canto superior esquerdo); null = só aparece na lista. */
  plantaX?: number | null
  plantaY?: number | null
  plantaLargura?: number
  plantaAltura?: number
  plantaRedonda?: boolean
  /** Quadrícula da planta da zona da mesa. */
  zonaColunas?: number
  zonaLinhas?: number
  /** Nome do cliente do pedido aberto (escrito ao abrir a mesa, ou o do cliente associado). */
  nomeCliente?: string | null
  /** Nome da reserva desta mesa para as próximas/últimas horas (sugerido ao abrir). */
  nomeReserva?: string | null
  /** Reserva da zona ou de todo o estabelecimento que cobre a mesa agora ou nas próximas 4 h; confirmar: abrir a mesa pede confirmação. */
  reserva?: { id: number; nomeCliente: string; ambito: 'Mesa' | 'Zona' | 'Estabelecimento'; inicioUtc: string; fimUtc: string; confirmar: boolean } | null
  zonaTipo?: TipoZona
}

export type TipoElementoPlanta = 'Parede' | 'Balcao' | 'Porta' | 'Janela' | 'CasaBanho' | 'Cozinha' | 'Planta' | 'Texto'

/** Elemento de referência da planta (não é mesa), em casas. */
export interface ElementoPlanta {
  id?: number
  tipo: TipoElementoPlanta
  x: number
  y: number
  largura: number
  altura: number
  texto: string | null
}

/** Planta de uma zona (GET /api/zonas/plantas): quadrícula, fundo e elementos; as mesas vêm de /api/mesas. */
export interface PlantaZona {
  zonaId: number
  colunas: number
  linhas: number
  versao: number
  fundoUrl: string | null
  elementos: ElementoPlanta[]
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
