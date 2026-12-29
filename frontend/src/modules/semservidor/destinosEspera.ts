import { api, ErroApi } from '../../api/cliente'
import type { EsperaLancada } from '../../types/vendas'
import { avisoMesaDeOutro, mesaDeOutro } from '../../utils/mesas'
import { apagarEspera, guardarEspera, type PedidoEspera } from '../../utils/pedidosEspera'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import type { CopiaMesas } from './useCopiaMesas'

const ESPERA_ENVIO_MS = 20_000

/** Para onde pode ir um pedido em espera, com as mesas como estão agora. `pedidoId` null = abrir a mesa. */
export interface DestinoEspera { pedidoId: number | null; rotulo: string }
export interface SituacaoEspera {
  /** A mesa está como quando se anotou: basta enviar. */
  previsto: DestinoEspera | null
  /** Senão, o que mudou e as escolhas que restam. */
  aviso: string | null
  escolhas: DestinoEspera[]
  /** Mesa reservada: enviar confirma que se ocupa. */
  reservada: boolean
}

export const nomeContaCopia = (c: { nomeEntrega?: string | null; contaMesa: number; numero: string }) =>
  c.nomeEntrega || (c.contaMesa ? `Conta ${c.contaMesa + 1}` : c.numero)

export function situacaoEspera(p: PedidoEspera, copia: CopiaMesas, utilizadorId: number | undefined, veOutros: boolean): SituacaoEspera {
  const mesa = copia.mesas.find((m) => m.id === p.mesaId)
  const nada = { previsto: null, escolhas: [], reservada: false }
  if (!mesa) return { ...nada, aviso: 'Esta mesa já não está disponível neste posto.' }
  if (mesaDeOutro(mesa, utilizadorId, veOutros)) return { ...nada, aviso: avisoMesaDeOutro(mesa) }
  const contas = copia.contas.filter((c) => c.mesaId === mesa.id)
  const juntar = contas.map((c): DestinoEspera => ({ pedidoId: c.id, rotulo: `Juntar à conta ${nomeContaCopia(c)}` }))
  const reservada = contas.length === 0 && (mesa.estado === 'Reservada' || !!mesa.reserva?.confirmar)
  const abrir: DestinoEspera = { pedidoId: null, rotulo: 'Abrir conta nova' }
  if (p.pedidoId !== null) {
    if (contas.some((c) => c.id === p.pedidoId)) return { previsto: { pedidoId: p.pedidoId, rotulo: 'Enviar' }, aviso: null, escolhas: [], reservada }
    return { previsto: null, reservada, escolhas: contas.length > 0 ? juntar : [abrir],
      aviso: `A conta ${p.conta ?? ''} foi fechada ou mudou de mesa. Confirme com o cliente antes de continuar.` }
  }
  if (contas.length === 0) return { previsto: { pedidoId: null, rotulo: 'Enviar' }, aviso: null, escolhas: [], reservada }
  return { previsto: null, reservada, escolhas: juntar, aviso: 'Esta mesa foi aberta entretanto.' }
}

/**
 * Envia o pedido para o servidor, que confirma preços, stock e permissões e o manda para a cozinha/bar.
 * Fica marcado «sem resposta» antes de sair: se a app fechar ou a rede cair a meio, só se pode voltar a enviar igual
 * (a mesma chave nunca entra duas vezes). Uma recusa do servidor quer dizer que nada foi lançado e volta a poder alterar-se.
 */
export async function enviarEspera(p: PedidoEspera, destino: DestinoEspera, confirmarReservada: boolean): Promise<{ ok: boolean; mensagem: string }> {
  // O destino fica gravado com a marca: a repetição tem de levar exactamente o mesmo.
  const aEnviar: PedidoEspera = { ...p, pedidoId: destino.pedidoId, semResposta: true, erro: null }
  if (!guardarEspera(aEnviar)) return { ok: false, mensagem: 'O tablet não conseguiu gravar. O pedido não foi enviado.' }
  try {
    const pedido = api.post<EsperaLancada>('/api/pedidos/espera', {
      mesaId: p.mesaId,
      pedidoId: destino.pedidoId,
      itens: p.itens.map((i) => ({ produtoId: i.produtoId, quantidade: i.quantidade, observacoes: i.observacoes.trim() || null,
        acompanhamentos: i.acompanhamentos.length ? i.acompanhamentos : undefined })),
      nomeEntrega: p.nomeEntrega.trim() || null,
      confirmarMesaReservada: confirmarReservada,
      anotadoEmUtc: p.anotadoEmUtc,
      anotadoPorId: p.utilizadorId,
      terminalId: lerTerminalLocal(),
    }, { 'Idempotency-Key': p.chave })
    // Rede que não responde nem falha: ao fim de algum tempo conta como «sem resposta» (repetir não duplica).
    let limite = 0
    const r = await Promise.race([pedido, new Promise<never>((_, falhar) => { limite = window.setTimeout(() => falhar(new Error('sem resposta')), ESPERA_ENVIO_MS) })])
      .finally(() => window.clearTimeout(limite))
    apagarEspera(p.chave)
    return r.aviso ? { ok: false, mensagem: r.aviso } : { ok: true, mensagem: `Mesa ${p.mesaNome}: pedido enviado.` }
  } catch (e) {
    const recusado = e instanceof ErroApi && e.estado >= 400 && e.estado < 500
    const mensagem = recusado ? e.message : 'O servidor não respondeu. Envie de novo: o pedido não entra duas vezes.'
    // Estas respostas vêm depois de o servidor procurar a chave: nada foi lançado. As outras (sessão, permissão) não dizem nada
    // sobre um envio anterior que tenha ficado sem resposta.
    const nadaLancado = recusado && ([400, 404, 409, 422].includes(e.estado) || !p.semResposta)
    guardarEspera(nadaLancado ? { ...p, semResposta: false, erro: mensagem } : { ...aEnviar, erro: mensagem })
    return { ok: false, mensagem: `Mesa ${p.mesaNome}: ${mensagem}` }
  }
}
