import type { ContaAbertaDia } from '../../types/api'

/** Se todas as mesas que transitam já foram confirmadas: uma mesa aberta entretanto noutro posto volta a pedir a confirmação. */
export const todasConfirmadas = (mesas: ContaAbertaDia[], confirmadas: number[]) => mesas.every((m) => confirmadas.includes(m.pedidoId))
