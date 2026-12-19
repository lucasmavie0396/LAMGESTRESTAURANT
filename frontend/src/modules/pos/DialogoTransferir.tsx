import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { Alerta, Modal } from '../../components/ui'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Mesa, Pedido } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { OpcaoDestino } from './ContasDestino'
import { lerContasMesa, nomeConta, passarContaInteira, passarMesaInteira, type Destino } from './contasMesa'
import { AntesDepois, EscolhaDestino } from './EscolhaDestino'

/**
 * «Transferir»: esta conta, ou a mesa inteira quando tem várias, para outra mesa (livre ou com consumo) ou outra conta.
 * As versões são lidas ao abrir; o servidor recusa se alguém mexeu entretanto.
 */
export function DialogoTransferir({ pedido, mesas, podeOutraMesa, aoFechar, aoConcluir }: {
  pedido: Pedido
  mesas: Mesa[] | null
  podeOutraMesa: boolean
  aoFechar: () => void
  aoConcluir: (conta: Pedido, mensagem: string) => void
}) {
  const contas = useDados(() => lerContasMesa(pedido.mesaId!), [pedido.mesaId])
  const [mesaInteira, setMesaInteira] = useState(false)
  const [destino, setDestino] = useState<Destino | null>(null)
  const [motivo, setMotivo] = useState('')
  const [aGravar, setAGravar] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const todas = contas.dados ?? []
  const outras = todas.filter((c) => c.id !== pedido.id)
  const totalMesa = todas.reduce((s, c) => s + c.total, 0)
  const juntar = destino?.tipo === 'conta'

  const confirmar = async () => {
    if (!destino || destino.tipo === 'nova') return
    setAGravar(true)
    setErro(null)
    try {
      const texto = motivo.trim() || null
      const mesa = destino.mesa
      const onde = mesa ? `mesa ${mesa.nome}` : `conta ${destino.tipo === 'conta' ? nomeConta(destino.conta) : ''}`
      if (mesaInteira && mesa) {
        const final = await passarMesaInteira(pedido.mesaId!, todas, mesa.id, destino.tipo === 'conta' ? destino.conta : null, texto)
        aoConcluir(final, `A mesa ${pedido.mesaNome} passou para a ${onde}.`)
      } else {
        const final = await passarContaInteira(pedido, destino, texto)
        aoConcluir(final, juntar ? `Conta junta à da ${onde}.` : `Pedido transferido para a ${onde}.`)
      }
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }
  const mudarAmbito = (inteira: boolean) => { setMesaInteira(inteira); setDestino(null) }

  return (
    <Modal titulo={`Transferir: mesa ${pedido.mesaNome}`} aoFechar={aoFechar} largura="max-w-3xl"
      rodape={(
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" disabled={!destino || aGravar || !contas.dados} onClick={() => void confirmar()}>
            {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {juntar ? 'Juntar' : 'Transferir'}
          </button>
        </>
      )}>
      <div className="grid gap-4">
        {outras.length > 0 && podeOutraMesa && (
          <div className="grid gap-2 sm:grid-cols-2" role="group" aria-label="O que passa">
            <OpcaoDestino activa={!mesaInteira} aoEscolher={() => mudarAmbito(false)} titulo="Só esta conta" detalhe={`${nomeConta(pedido)} · ${formatarMoeda(pedido.total)}`} />
            <OpcaoDestino activa={mesaInteira} aoEscolher={() => mudarAmbito(true)} titulo="A mesa inteira" detalhe={`${todas.length} contas · ${formatarMoeda(totalMesa)}`} />
          </div>
        )}
        {contas.dados && (
          <EscolhaDestino key={String(mesaInteira)} mesaId={pedido.mesaId} mesaNome={pedido.mesaNome} contasMesa={mesaInteira ? [] : outras}
            mesas={mesas} podeOutraMesa={podeOutraMesa} permitirNova={false} destino={destino} aoMudar={setDestino} />
        )}
        <AntesDepois destino={destino} valor={mesaInteira ? totalMesa : pedido.total} />
        {juntar && <p className="text-sm text-slate-600">Uma conta com pagamentos já registados não se junta: receba o resto ou anule os pagamentos primeiro.</p>}
        {destino && (
          <div>
            <label htmlFor="motivoTransferir" className="rotulo">Motivo (opcional)</label>
            <input id="motivoTransferir" className="campo" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
          </div>
        )}
        {(erro ?? contas.erro) && <Alerta tipo="erro">{erro ?? contas.erro}</Alerta>}
      </div>
    </Modal>
  )
}
