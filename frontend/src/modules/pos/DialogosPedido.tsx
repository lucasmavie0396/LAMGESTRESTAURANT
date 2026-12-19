import { api } from '../../api/cliente'
import type { OpcoesPos, Pedido } from '../../types/api'
import { DialogoAnularItem } from './DialogoAnularItem'
import { DialogoCliente } from './DialogoCliente'
import { DialogoDesconto, DialogoMotivo, DialogoNomeCliente, DialogoObservacoes, DialogoPassarMesa } from './Dialogos'
import { repartirAnulacao } from './linhasPedido'
import { nomeTipo, type Dialogo } from './tiposPos'

/** Diálogos que só alteram o pedido aberto (nome, comentários, desconto, cliente, cancelamentos): cada um é um pedido ao servidor. */
export function DialogosPedido({ dialogo, pedido: p, opcoes, executar, aoFechar }: {
  dialogo: NonNullable<Dialogo>
  pedido: Pedido
  opcoes: OpcoesPos
  /** Faz a alteração e põe o pedido actualizado no ecrã; false = falhou (já avisou). */
  executar: (accao: () => Promise<Pedido>, sucesso?: string) => Promise<boolean>
  aoFechar: () => void
}) {
  return (
    <>
      {dialogo.tipo === 'nome-cliente' && (
        <DialogoNomeCliente titulo={`Nome do cliente — ${nomeTipo(p.tipo, p.mesaNome)}`} inicial={p.nomeEntrega ?? ''}
          obrigatorio={!p.clienteId && (p.tipo === 'Delivery' || (p.tipo === 'Mesa' && opcoes.nomeClienteMesa === 'obrigatorio'))}
          aviso="Sai no mapa das mesas, nos talões da cozinha e na conta."
          aoFechar={aoFechar}
          aoConfirmar={async (nome) => {
            if (nome === (p.nomeEntrega ?? '')) return aoFechar()
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/nome-cliente`, { nome: nome || null, rowVersion: p.rowVersion }), 'Nome do cliente guardado.'))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'passar-mesa' && (
        <DialogoPassarMesa pedido={p} aoFechar={aoFechar}
          aoConfirmar={async (id, nome) => { aoFechar(); await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/responsavel`, { utilizadorId: id, rowVersion: p.rowVersion }), `A mesa ${p.mesaNome} passou para ${nome}.`) }} />
      )}
      {dialogo.tipo === 'observacoes' && (
        <DialogoObservacoes produto={dialogo.item.nomeProduto} inicial={dialogo.item.observacoes ?? ''} aoFechar={aoFechar}
          sugestoes={opcoes.sugestoes ?? []}
          aviso={dialogo.item.estadoCozinha !== 'NaoEnviado' ? 'Este produto já foi enviado: ao guardar, sai um talão de ALTERAÇÃO na cozinha/bar com o comentário novo.' : undefined}
          aoConfirmar={async (texto) => {
            if (texto === (dialogo.item.observacoes ?? '')) return aoFechar()
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/itens/${dialogo.item.id}/comentario`, { texto: texto || null, rowVersion: p.rowVersion })))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'comentario-pedido' && (
        <DialogoObservacoes produto={`pedido ${p.numero}`} inicial={p.observacoes ?? ''} aoFechar={aoFechar}
          aviso="Sai no fim dos talões da cozinha/bar enviados a seguir."
          aoConfirmar={async (texto) => {
            if (texto === (p.observacoes ?? '')) return aoFechar()
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/comentario`, { texto: texto || null, rowVersion: p.rowVersion })))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'anular-item' && (
        <DialogoAnularItem enviadas={dialogo.enviadas} inicial={dialogo.inicial} aoFechar={aoFechar}
          aoConfirmar={async (quantidade, motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/itens/anular`,
              { itens: repartirAnulacao(dialogo.enviadas, quantidade), motivo, rowVersion: p.rowVersion }), 'Anulação enviada.'))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'cancelar-pedido' && (
        <DialogoMotivo titulo={`Cancelar o pedido ${p.numero}`} texto="Cancelar pedido" aoFechar={aoFechar}
          descricao="Todos os itens são cancelados e a mesa é libertada. Se houver pagamentos, terão de ser anulados primeiro."
          aoConfirmar={async (motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/cancelar`, { motivo, rowVersion: p.rowVersion }), 'Pedido cancelado.'))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'anular-consumo' && (
        <DialogoMotivo titulo={`Anular o consumo interno ${p.numero}`} texto="Anular consumo interno" aoFechar={aoFechar}
          descricao="O stock gasto é reposto e o pedido fica cancelado (com o registo do consumo). Só se anula no próprio dia."
          aoConfirmar={async (motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/consumo-interno/anular`, { motivo, rowVersion: p.rowVersion }), 'Consumo interno anulado.'))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'desconto' && (
        <DialogoDesconto pedido={p} aoFechar={aoFechar}
          aoConfirmar={async (d) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/desconto`, { ...d, rowVersion: p.rowVersion }), 'Desconto aplicado.'))
              aoFechar()
          }} />
      )}
      {dialogo.tipo === 'cliente' && (
        <DialogoCliente pedido={p} aoFechar={aoFechar}
          aoEscolher={(clienteId) => {
            aoFechar()
            void executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/cliente`, { clienteId, rowVersion: p.rowVersion }), clienteId ? 'Cliente associado.' : 'Cliente retirado.')
          }} />
      )}
    </>
  )
}
