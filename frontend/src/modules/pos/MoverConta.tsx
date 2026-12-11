import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { Mesa, Pagina, Pedido, PedidoResumo } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'

/** Conta aberta da mesa, com a versão lida (para o servidor recusar se outra pessoa a alterou entretanto). */
async function contaAberta(mesa: Mesa): Promise<Pedido> {
  const r = await api.get<Pagina<PedidoResumo>>(`/api/pedidos?estado=Aberto&mesaId=${mesa.id}&tamanho=1`)
  if (!r.itens[0]) throw new Error(`A mesa ${mesa.nome} já não tem conta aberta.`)
  return api.get<Pedido>(`/api/pedidos/${r.itens[0].id}`)
}

/**
 * Mesa largada sobre outra na planta do POS: com a outra livre, a conta passa para lá (transferir); com a outra ocupada,
 * as duas contas ficam numa só, na mesa de destino (juntar). Pede confirmação; o servidor valida tudo.
 */
export function MoverConta({ origem, destino, aoFechar, aoConcluir }: {
  origem: Mesa
  destino: Mesa
  aoFechar: () => void
  aoConcluir?: () => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [motivo, setMotivo] = useState('')
  const [aGravar, setAGravar] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const juntar = destino.estado === 'Ocupada'

  const confirmar = async () => {
    setAGravar(true)
    setErro(null)
    try {
      const conta = await contaAberta(origem)
      if (juntar) {
        const outra = await contaAberta(destino)
        await api.post<Pedido>(`/api/pedidos/${conta.id}/juntar`,
          { pedidoDestinoId: outra.id, rowVersion: conta.rowVersion, rowVersionDestino: outra.rowVersion, motivo: motivo.trim() || null })
        avisos.sucesso(`A conta da mesa ${origem.nome} juntou-se à da mesa ${destino.nome}.`)
      } else {
        await api.post<Pedido>(`/api/pedidos/${conta.id}/transferir`, { mesaDestinoId: destino.id, motivo: motivo.trim() || null, rowVersion: conta.rowVersion })
        avisos.sucesso(`Pedido transferido para a mesa ${destino.nome}.`)
      }
      aoConcluir?.()
      aoFechar()
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }

  return (
    <Modal titulo={juntar ? 'Juntar contas' : 'Transferir mesa'} aoFechar={aoFechar}
      rodape={(
        <div className="flex justify-end gap-2">
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" disabled={!podeGravar || aGravar} onClick={() => void confirmar()}>
            {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {juntar ? 'Juntar' : 'Transferir'}
          </button>
        </div>
      )}>
      <div className="space-y-3">
        <p>
          {juntar
            ? `Juntar a conta da mesa ${origem.nome} (${formatarMoeda(origem.totalAberto)}) à conta da mesa ${destino.nome} (${formatarMoeda(destino.totalAberto)})? Fica uma só conta, na mesa ${destino.nome}, e a mesa ${origem.nome} fica livre.`
            : `Passar a conta da mesa ${origem.nome} (${formatarMoeda(origem.totalAberto)}) para a mesa ${destino.nome}? A mesa ${origem.nome} fica livre.`}
        </p>
        {juntar && <p className="text-sm text-slate-600">Uma conta com pagamentos já registados não se junta: receba o resto ou anule os pagamentos primeiro.</p>}
        <div>
          <label htmlFor="motivoMover" className="rotulo">Motivo (opcional)</label>
          <input id="motivoMover" className="campo" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </div>
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
      </div>
    </Modal>
  )
}
