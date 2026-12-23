import type { MetodoPagamento } from '../types/api'

export const FATURA_A_CREDITO = 'FACTURA_CREDITO'
export const CARTAO_EVENTO = 'CARTAO_EVENTO'
export const SINAL_RESERVA = 'SINAL_RESERVA'

/** Métodos em que dinheiro entra ou sai de facto (exclui a Fatura a Crédito e o sinal, que já entrou quando a reserva foi feita). */
export const naoCredito = (m: MetodoPagamento) => m.codigo !== FATURA_A_CREDITO && m.codigo !== SINAL_RESERVA

/** Dinheiro real: nem Fatura a Crédito nem saldo de Cartão Evento. */
export const metodoDeDinheiro = (m: MetodoPagamento) => naoCredito(m) && m.codigo !== CARTAO_EVENTO
