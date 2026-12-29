// Formatação para apresentação. Os valores vêm calculados do servidor; aqui só se formatam.

export interface OpcoesRegionais {
  moeda: string
  simboloMoeda: string
  fusoHorario: string
}

export const REGIONAL_PADRAO: OpcoesRegionais = {
  moeda: 'MZN',
  simboloMoeda: 'MT',
  fusoHorario: 'Africa/Maputo',
}

const formatadorNumero = new Intl.NumberFormat('pt-MZ', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Ex.: 1234.5 → "1 234,50 MT" (o símbolo é configurável). */
export function formatarMoeda(valor: number, opcoes: OpcoesRegionais = REGIONAL_PADRAO): string {
  return `${formatadorNumero.format(valor)} ${opcoes.simboloMoeda}`
}

/** Converte uma data UTC (ISO do servidor) para data/hora local no fuso configurado. */
export function formatarDataHora(isoUtc: string, opcoes: OpcoesRegionais = REGIONAL_PADRAO): string {
  return new Intl.DateTimeFormat('pt-MZ', {
    dateStyle: 'short',
    timeStyle: 'short',
    timeZone: opcoes.fusoHorario,
  }).format(new Date(isoUtc))
}

/** Só a hora (HH:mm) de uma data UTC, no fuso configurado. */
export function formatarHora(isoUtc: string, opcoes: OpcoesRegionais = REGIONAL_PADRAO): string {
  return new Intl.DateTimeFormat('pt-PT', { hour: '2-digit', minute: '2-digit', timeZone: opcoes.fusoHorario }).format(new Date(isoUtc))
}

/** Documento do pedido pago: venda a dinheiro (VD-…) ou, em pedidos antigos, o recibo interno (REC-…). */
export function documentoVenda(numero: string | null | undefined): string {
  if (!numero) return 'recibo'
  if (numero.startsWith('FT-')) return `Fatura a crédito ${numero}`
  return numero.startsWith('VD-') ? `Venda a dinheiro ${numero}` : `Recibo ${numero}`
}

/** Há quanto tempo (texto curto): «agora», «há 5 min», «há 3 h» ou a data. */
export function haQuanto(isoUtc: string) {
  const minutos = Math.max(0, Math.round((Date.now() - new Date(isoUtc).getTime()) / 60_000))
  if (minutos < 1) return 'agora'
  if (minutos < 60) return `há ${minutos} min`
  const horas = Math.round(minutos / 60)
  return horas < 48 ? `há ${horas} h` : formatarDataHora(isoUtc)
}
