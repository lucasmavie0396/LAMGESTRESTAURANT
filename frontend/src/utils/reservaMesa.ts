import type { Mesa } from '../types/api'
import { horaLocal } from './datas'

/** «Zona reservada por Ana Mondlane, das 18:00 às 23:00». */
export function descreverReserva(r: NonNullable<Mesa['reserva']>) {
  const horas = [horaLocal(r.inicioUtc), horaLocal(r.fimUtc)]
  return r.ambito === 'Estabelecimento'
    ? `Todo o estabelecimento reservado por ${r.nomeCliente}, das ${horas[0]} às ${horas[1]}`
    : `Zona reservada por ${r.nomeCliente}, das ${horas[0]} às ${horas[1]}`
}
