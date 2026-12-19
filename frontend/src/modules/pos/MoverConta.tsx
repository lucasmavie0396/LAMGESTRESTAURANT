import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Mesa, PedidoResumo } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { ContasDestino } from './ContasDestino'
import { lerContasMesa, passarMesaInteira } from './contasMesa'

/**
 * Mesa largada sobre outra na planta do POS: passa a mesa inteira (todas as contas dela). Com a outra livre, as contas passam
 * para lá como estão; com a outra ocupada, escolhe-se a conta onde tudo se junta, ou mantê-las separadas. Pede confirmação.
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
  const [escolha, setEscolha] = useState<PedidoResumo | 'separada' | null>(null)
  const ocupada = destino.estado === 'Ocupada'
  // Lidas ao abrir, com as versões (o servidor recusa se outra pessoa as alterou entretanto).
  const contas = useDados(async () => ({ origem: await lerContasMesa(origem.id), destino: ocupada ? await lerContasMesa(destino.id) : [] }), [origem.id, destino.id])
  // Uma só conta na outra mesa: é essa, se não escolher outra coisa.
  const escolhida = escolha ?? (contas.dados?.destino.length === 1 ? contas.dados.destino[0] : null)
  const juntar = ocupada && escolhida !== 'separada'

  const confirmar = async () => {
    if (!contas.dados) return
    setAGravar(true)
    setErro(null)
    try {
      if (contas.dados.origem.length === 0) throw new Error(`A mesa ${origem.nome} já não tem conta aberta.`)
      await passarMesaInteira(origem.id, contas.dados.origem, destino.id, escolhida === 'separada' ? null : escolhida, motivo.trim() || null)
      avisos.sucesso(juntar ? `A conta da mesa ${origem.nome} juntou-se à da mesa ${destino.nome}.` : `Pedido transferido para a mesa ${destino.nome}.`)
      aoConcluir?.()
      aoFechar()
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }

  return (
    <Modal titulo={ocupada ? 'Juntar contas' : 'Transferir mesa'} aoFechar={aoFechar}
      rodape={(
        <div className="flex justify-end gap-2">
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" disabled={!podeGravar || aGravar || !contas.dados || (ocupada && !escolhida)} onClick={() => void confirmar()}>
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
        {ocupada && contas.dados && (
          <ContasDestino mesa={destino} contas={contas.dados.destino} escolhida={escolhida} textoSeparada="Manter as contas separadas" aoEscolher={setEscolha} />
        )}
        {juntar && <p className="text-sm text-slate-600">Uma conta com pagamentos já registados não se junta: receba o resto ou anule os pagamentos primeiro.</p>}
        <div>
          <label htmlFor="motivoMover" className="rotulo">Motivo (opcional)</label>
          <input id="motivoMover" className="campo" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </div>
        {(erro ?? contas.erro) && <Alerta tipo="erro">{erro ?? contas.erro}</Alerta>}
      </div>
    </Modal>
  )
}
