// Agenda de marcações do salão ou spa: lugares, serviços, profissionais e marcações. (reexportados por api.ts)
import type { EstadoPedido } from './vendas'
import type { SituacaoReserva } from './relatorios'

export interface LugarAgenda { id: number; nome: string; zonaId: number; zonaNome: string }
/** `lugares` vazio = em qualquer lugar. */
export interface ServicoAgenda { id: number; produtoId: number; nome: string; categoria: string; preco: number; duracaoMinutos: number; activo: boolean; lugares: number[] }
/** Horas HH:mm; 0 = domingo … 6 = sábado. */
export interface HorarioProfissional { diaSemana: number; inicio: string; fim: string; pausaInicio: string | null; pausaFim: string | null }
/** `servicos`: ids dos serviços da agenda (vazio = todos). */
export interface Profissional {
  id: number
  nome: string
  funcionarioId: number | null
  ordem: number
  activo: boolean
  servicos: number[]
  horarios: HorarioProfissional[]
  rowVersion: string
}
export interface BloqueioAgenda { id: number; profissionalId: number; profissional: string; inicioUtc: string; fimUtc: string; motivo: string | null }

export type EstadoMarcacao = 'Pendente' | 'Confirmada' | 'Chegada' | 'Concluida' | 'Cancelada' | 'Faltou'
export interface MarcacaoServico {
  id: number
  produtoId: number
  servico: string
  precoPrevisto: number
  profissionalId: number
  profissional: string
  /** O cliente pediu este profissional (senão foi atribuído por estar livre). */
  profissionalEscolhido: boolean
  lugarId: number | null
  lugar: string | null
  inicioUtc: string
  fimUtc: string
}
export interface MarcacaoAgenda {
  id: number
  clienteId: number | null
  nomeCliente: string
  telefone: string | null
  inicioUtc: string
  fimUtc: string
  estado: EstadoMarcacao
  observacoes: string | null
  motivoCancelamento: string | null
  totalPrevisto: number
  pedidoId: number | null
  pedidoNumero: string | null
  pedidoEstado: EstadoPedido | null
  servicos: MarcacaoServico[]
  rowVersion: string
}
export interface Vaga { inicioUtc: string; fimUtc: string; profissionais: string[] }
export interface NotasSaude { texto: string | null; rowVersion: string }

export interface RelatorioMarcacoes {
  desde: string
  ate: string
  marcacoes: number
  compareceram: number
  faltaram: number
  canceladas: number
  porVir: number
  taxaComparencia: number | null
  receita: number
  ocupacaoPercentagem: number | null
  porProfissional: { profissionalId: number; profissional: string; servicos: number; faltas: number; minutosMarcados: number; minutosHorario: number; ocupacaoPercentagem: number | null; receita: number }[]
  porServico: { servico: string; marcados: number; realizados: number; receita: number }[]
  porCliente: { cliente: string; telefone: string | null; marcacoes: number; visitas: number; faltas: number; canceladas: number; receita: number }[]
  linhas: {
    id: number; inicioUtc: string; fimUtc: string; cliente: string; telefone: string | null; servicos: string; profissionais: string; lugares: string | null
    situacao: SituacaoReserva; motivo: string | null; receita: number
  }[]
  diasAusencia: number
  clientesAusentes: { clienteId: number; cliente: string; telefone: string | null; ultimaVisitaUtc: string; diasSemVir: number; visitas: number }[]
  cortado: boolean
}
