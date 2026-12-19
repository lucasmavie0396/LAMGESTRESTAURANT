// Contas da agenda: nomes e cores dos estados, horas visíveis e posição das marcações na grelha.
import type { BloqueioAgenda, EstadoMarcacao, MarcacaoAgenda, Profissional } from '../../types/api'
import { localParaUtc, somarDias, utcParaLocal } from '../../utils/datas'

export const NOME_ESTADO: Record<EstadoMarcacao, string> = {
  Pendente: 'Pendente', Confirmada: 'Confirmada', Chegada: 'Chegou', Concluida: 'Concluída', Cancelada: 'Cancelada', Faltou: 'Faltou',
}
export const COR_ESTADO: Record<EstadoMarcacao, 'amarelo' | 'azul' | 'verde' | 'cinza' | 'vermelho'> = {
  Pendente: 'amarelo', Confirmada: 'azul', Chegada: 'verde', Concluida: 'cinza', Cancelada: 'vermelho', Faltou: 'vermelho',
}
/** Cores do bloco na grelha. */
export const BLOCO_ESTADO: Record<EstadoMarcacao, string> = {
  Pendente: 'border-amber-400 bg-amber-50 text-amber-900', Confirmada: 'border-primaria-500 bg-primaria-50 text-primaria-900', Chegada: 'border-green-500 bg-green-50 text-green-900',
  Concluida: 'border-slate-400 bg-slate-100 text-slate-700', Cancelada: 'border-red-300 bg-red-50 text-red-800', Faltou: 'border-red-300 bg-red-50 text-red-800',
}
export const DIAS_SEMANA = ['Domingo', 'Segunda', 'Terça', 'Quarta', 'Quinta', 'Sexta', 'Sábado']

/** Ocupa a agenda (as canceladas e as faltas libertam a hora). */
export const ocupaAgenda = (m: { estado: EstadoMarcacao }) => m.estado !== 'Cancelada' && m.estado !== 'Faltou'
export const porCumprir = (m: { estado: EstadoMarcacao }) => m.estado === 'Pendente' || m.estado === 'Confirmada'

export const minutosDe = (hora: string) => Number(hora.slice(0, 2)) * 60 + Number(hora.slice(3, 5))
export const horaDe = (minutos: number) => `${String(Math.floor(minutos / 60)).padStart(2, '0')}:${String(minutos % 60).padStart(2, '0')}`

/** Dia da semana (0 = domingo) de uma data AAAA-MM-DD. */
export const diaSemana = (iso: string) => new Date(`${iso}T00:00:00Z`).getUTCDay()
/** Segunda-feira da semana de uma data. */
export const inicioSemana = (iso: string) => somarDias(iso, -((diaSemana(iso) + 6) % 7))

/** Minutos desde a meia-noite local de `dia`, limitados a esse dia (0 a 1440). */
export function minutoNoDia(isoUtc: string, dia: string) {
  const l = utcParaLocal(isoUtc)
  return l.data < dia ? 0 : l.data > dia ? 1440 : minutosDe(l.hora)
}

/** Horas a mostrar: do primeiro horário ao último, com as marcações que fiquem de fora; sem nada, das 8h às 18h. */
export function limitesDoDia(dia: string, profissionais: Profissional[], marcacoes: MarcacaoAgenda[]): { inicio: number; fim: number } {
  const semana = diaSemana(dia)
  const horarios = profissionais.flatMap((p) => p.horarios).filter((h) => h.diaSemana === semana)
  const servicos = marcacoes.filter(ocupaAgenda).flatMap((m) => m.servicos)
  const inicios = [...horarios.map((h) => minutosDe(h.inicio)), ...servicos.map((s) => minutoNoDia(s.inicioUtc, dia))]
  const fins = [...horarios.map((h) => minutosDe(h.fim)), ...servicos.map((s) => minutoNoDia(s.fimUtc, dia))]
  if (inicios.length === 0) return { inicio: 8 * 60, fim: 18 * 60 }
  return { inicio: Math.floor(Math.min(...inicios) / 60) * 60, fim: Math.ceil(Math.max(...fins) / 60) * 60 }
}

/** O profissional atende nesse minuto do dia (dentro do horário, fora da pausa). */
export function atende(p: Profissional, dia: string, minuto: number) {
  const h = p.horarios.find((x) => x.diaSemana === diaSemana(dia))
  if (!h || minuto < minutosDe(h.inicio) || minuto >= minutosDe(h.fim)) return false
  return !h.pausaInicio || !h.pausaFim || minuto < minutosDe(h.pausaInicio) || minuto >= minutosDe(h.pausaFim)
}

/** Ausências do profissional que tocam o dia, em minutos. */
export function ausenciasDoDia(ausencias: BloqueioAgenda[], profissionalId: number, dia: string) {
  const inicioDia = Date.parse(localParaUtc(dia, '00:00'))
  const fimDia = Date.parse(localParaUtc(somarDias(dia, 1), '00:00'))
  return ausencias
    .filter((a) => a.profissionalId === profissionalId && Date.parse(a.inicioUtc) < fimDia && Date.parse(a.fimUtc) > inicioDia)
    .map((a) => ({ ...a, de: minutoNoDia(a.inicioUtc, dia), ate: minutoNoDia(a.fimUtc, dia) }))
}

export const duracaoTexto = (m: number) => (m < 60 ? `${m} min` : `${Math.floor(m / 60)} h${m % 60 ? ` ${m % 60} min` : ''}`)
