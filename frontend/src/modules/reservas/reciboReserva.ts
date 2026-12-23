import { api } from '../../api/cliente'
import { mensagemErro } from '../../hooks/useDados'
import type { ConfiguracoesPublicas, DocumentoImpressao, Reserva } from '../../types/api'
import { imprimirNoNavegador, type LarguraPapel } from '../../utils/impressaoDocumento'
import { imprimeNoPda, imprimirNoPda } from '../../utils/pda'
import { lerTerminalLocal } from '../../utils/terminalLocal'

/** «Mesa 5», «Zona Esplanada», «Todo o estabelecimento» ou «Sem mesa atribuída». */
export function localReserva(r: Pick<Reserva, 'ambito' | 'mesaNome' | 'zonaNome'>) {
  if (r.ambito === 'Estabelecimento') return 'Todo o estabelecimento'
  if (r.ambito === 'Zona') return `Zona ${r.zonaNome}`
  return r.mesaNome ? `Mesa ${r.mesaNome}` : 'Sem mesa atribuída'
}

/**
 * Recibo (com sinal) ou comprovativo da reserva, no papel e na impressora escolhidos em Configurações → Documentos e POS;
 * sem impressora no servidor, sai no PDA ou na janela de impressão deste posto.
 */
export async function imprimirReciboReserva(id: number, aoFalhar: (texto: string) => void) {
  try {
    const noPda = imprimeNoPda()
    const r = await api.post<{ impressora: string | null; larguraPapelMm: LarguraPapel | null; documento: DocumentoImpressao }>(
      `/api/reservas/${id}/recibo`, { terminalId: lerTerminalLocal(), semImpressora: noPda })
    if (noPda) imprimirNoPda(r.documento)
    else if (!r.impressora) imprimirNoNavegador(r.documento, r.larguraPapelMm ?? 80, await api.get<ConfiguracoesPublicas>('/api/configuracoes/publicas'), 'reserva')
  } catch (e) {
    aoFalhar(mensagemErro(e, 'A reserva está guardada, mas não foi possível imprimir o recibo.'))
  }
}
