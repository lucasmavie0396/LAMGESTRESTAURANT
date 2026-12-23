import { api } from '../../api/cliente'
import { useDados } from '../../hooks/useDados'
import type { MetodoPagamento } from '../../types/api'
import { metodoDeDinheiro } from '../../utils/metodos'

/** Métodos em que entra ou sai dinheiro de facto (para receber ou devolver o sinal). */
export function useMetodosSinal() {
  return useDados(() => api.get<MetodoPagamento[]>('/api/caixa/metodos-pagamento').then((l) => l.filter((m) => m.activo && metodoDeDinheiro(m))), []).dados
}
