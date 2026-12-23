import { useRef, useState } from 'react'
import { Alerta } from '../../components/ui'
import { mensagemErro } from '../../hooks/useDados'
import type { Mesa, PedidoResumo } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { descreverReserva } from '../../utils/reservaMesa'
import { ContasDestino, OpcaoDestino } from './ContasDestino'
import { lerContasMesa, nomeConta, type Destino } from './contasMesa'
import { GrelhaMesas } from './Dialogos'

/**
 * «Para onde vai»: conta separada nova na mesma mesa, outra conta da mesma mesa, ou outra mesa, livre ou com consumo
 * (nesta escolhe-se a conta onde entra, ou uma separada nova).
 */
export function EscolhaDestino({ mesaId, mesaNome, contasMesa, mesas, podeOutraMesa, permitirNova, destino, aoMudar }: {
  mesaId: number | null
  mesaNome: string | null
  /** As outras contas abertas da mesma mesa. */
  contasMesa: PedidoResumo[]
  mesas: Mesa[] | null
  podeOutraMesa: boolean
  /** Oferece «Nova conta» na mesma mesa (ao separar produtos). */
  permitirNova: boolean
  destino: Destino | null
  aoMudar: (destino: Destino | null) => void
}) {
  const outras = (mesas ?? []).filter((m) => m.id !== mesaId && m.activo && m.estado !== 'Indisponivel')
  const soOutraMesa = !permitirNova && contasMesa.length === 0
  const [outraMesa, setOutraMesa] = useState(soOutraMesa)
  const [mesa, setMesa] = useState<Mesa | null>(null)
  const [contas, setContas] = useState<PedidoResumo[] | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  // Última mesa tocada: a resposta de uma anterior, que chegue tarde, não muda a escolha.
  const pedida = useRef<number | null>(null)

  const largarMesa = () => { pedida.current = null; setMesa(null); setContas(null); setErro(null) }
  const escolherMesa = async (m: Mesa) => {
    largarMesa()
    setMesa(m)
    if (m.estado !== 'Ocupada') return aoMudar({ tipo: 'mesa', mesa: m })
    pedida.current = m.id
    aoMudar(null)
    try {
      const lidas = await lerContasMesa(m.id)
      if (pedida.current !== m.id) return
      setContas(lidas)
      // Uma só conta lá: é quase sempre essa (continua a poder escolher a separada).
      if (lidas.length === 1) aoMudar({ tipo: 'conta', conta: lidas[0], mesa: m })
    } catch (e) {
      if (pedida.current === m.id) setErro(mensagemErro(e))
    }
  }
  const naMesma = (d: Destino) => { setOutraMesa(false); largarMesa(); aoMudar(d) }

  return (
    <div className="grid gap-2" role="group" aria-label="Para onde vai">
      <p className="text-sm font-medium">Para onde vai</p>
      {!soOutraMesa && (
        <div className="grid gap-2 sm:grid-cols-2">
          {permitirNova && (
            <OpcaoDestino activa={destino?.tipo === 'nova'} aoEscolher={() => naMesma({ tipo: 'nova' })} titulo="Nova conta" detalhe={`Separada, na mesa ${mesaNome}`} />
          )}
          {contasMesa.map((c) => (
            <OpcaoDestino key={c.id} activa={!outraMesa && destino?.tipo === 'conta' && destino.conta.id === c.id}
              aoEscolher={() => naMesma({ tipo: 'conta', conta: c, mesa: null })} titulo={nomeConta(c)} detalhe={`Nesta mesa · ${formatarMoeda(c.total)}`} />
          ))}
          {podeOutraMesa && outras.length > 0 && (
            <OpcaoDestino activa={outraMesa} aoEscolher={() => { if (!outraMesa) { setOutraMesa(true); aoMudar(null) } }} titulo="Outra mesa" detalhe="Livre ou com consumo" />
          )}
        </div>
      )}
      {outraMesa && podeOutraMesa && (mesa ? (
        <>
          <div className="flex items-center justify-between gap-2 rounded-lg bg-slate-50 px-3 py-2 text-sm">
            <span><strong>{`Mesa ${mesa.nome}`}</strong>{mesa.estado === 'Ocupada' ? ` · com consumo (${formatarMoeda(mesa.totalAberto)})` : ' · livre: conta nova'}
              {mesa.estado !== 'Ocupada' && mesa.reserva && <span className="block text-amber-800">{descreverReserva(mesa.reserva)}</span>}</span>
            <button type="button" className="btn-secundario min-h-10 px-3" onClick={() => { largarMesa(); aoMudar(null) }}>Mudar</button>
          </div>
          {mesa.estado === 'Ocupada' && contas && (
            <ContasDestino mesa={mesa} contas={contas} textoSeparada="Conta separada"
              escolhida={destino?.tipo === 'conta' ? destino.conta : destino?.tipo === 'mesa' ? 'separada' : null}
              aoEscolher={(x) => aoMudar(x === 'separada' ? { tipo: 'mesa', mesa } : { tipo: 'conta', conta: x, mesa })} />
          )}
        </>
      ) : <GrelhaMesas mesas={outras} aoEscolher={(m) => void escolherMesa(m)} />)}
      {erro && <Alerta tipo="erro">{erro}</Alerta>}
    </div>
  )
}

/** Total da conta que recebe, antes e depois (aproximado: o servidor recalcula). */
export function AntesDepois({ destino, valor }: { destino: Destino | null; valor: number }) {
  if (destino?.tipo !== 'conta' || valor <= 0) return null
  return (
    <p className="text-sm text-slate-600" data-testid="antes-depois">
      {`${destino.mesa ? `Mesa ${destino.mesa.nome} · ` : ''}${nomeConta(destino.conta)}: ${formatarMoeda(destino.conta.total)} passa a ${formatarMoeda(destino.conta.total + valor)}`}
    </p>
  )
}
