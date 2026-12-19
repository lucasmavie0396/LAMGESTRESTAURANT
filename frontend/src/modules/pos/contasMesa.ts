import { api } from '../../api/cliente'
import type { Mesa, Pagina, Pedido, PedidoResumo } from '../../types/api'

export const ordenarContas = (contas: PedidoResumo[]) => [...contas].sort((a, b) => (a.contaMesa ?? 0) - (b.contaMesa ?? 0))

/** Contas abertas da mesa (a conta da mesa primeiro, depois as separadas), com as versões lidas agora. */
export async function lerContasMesa(mesaId: number): Promise<PedidoResumo[]> {
  const r = await api.get<Pagina<PedidoResumo>>(`/api/pedidos?estado=Aberto&mesaId=${mesaId}&tamanho=100`)
  return ordenarContas(r.itens)
}

/** Nome da conta dentro da mesa: o do cliente, se foi escrito; senão «Conta da mesa», «Conta 2»… */
export const nomeConta = (c: { nomeEntrega?: string | null; contaMesa?: number }) =>
  c.nomeEntrega || (c.contaMesa ? `Conta ${c.contaMesa + 1}` : 'Conta da mesa')

/** Para onde vão os produtos ou a conta. */
export type Destino =
  /** Conta separada nova, na mesma mesa. */
  | { tipo: 'nova' }
  /** Conta que já está aberta: da mesma mesa (`mesa` null) ou de outra. */
  | { tipo: 'conta'; conta: PedidoResumo; mesa: Mesa | null }
  /** Outra mesa: livre, conta nova; ocupada, mais uma conta separada nela. */
  | { tipo: 'mesa'; mesa: Mesa }

/** Passa a conta inteira para o destino: junta-a a outra conta ou muda-a de mesa. Devolve a conta onde tudo ficou. */
export function passarContaInteira(conta: { id: number; rowVersion?: string }, destino: Destino, motivo: string | null = null): Promise<Pedido> {
  if (destino.tipo === 'conta')
    return api.post<Pedido>(`/api/pedidos/${conta.id}/juntar`,
      { pedidoDestinoId: destino.conta.id, rowVersion: conta.rowVersion, rowVersionDestino: destino.conta.rowVersion, motivo })
  if (destino.tipo === 'mesa')
    return api.post<Pedido>(`/api/pedidos/${conta.id}/transferir`,
      { mesaDestinoId: destino.mesa.id, motivo, rowVersion: conta.rowVersion, manterSeparada: destino.mesa.estado === 'Ocupada' })
  return Promise.reject(new Error('Escolha outra mesa ou outra conta.'))
}

/** Passa todas as contas da mesa: separadas como estão, ou juntas na conta indicada da mesa de destino. */
export function passarMesaInteira(mesaOrigemId: number, contas: PedidoResumo[], mesaDestinoId: number, juntarA: PedidoResumo | null, motivo: string | null = null): Promise<Pedido> {
  return api.post<Pedido>('/api/pedidos/mover-mesa', {
    mesaOrigemId, mesaDestinoId, contas: contas.map((c) => ({ pedidoId: c.id, rowVersion: c.rowVersion })),
    pedidoDestinoId: juntarA?.id ?? null, rowVersionDestino: juntarA?.rowVersion ?? null, motivo,
  })
}
