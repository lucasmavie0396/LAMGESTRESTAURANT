import type { ReactNode } from 'react'
import { Alerta } from '../../components/ui'
import type { Mesa, PedidoResumo } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { nomeConta } from './contasMesa'

/** Botão de um destino possível (conta ou mesa). */
export function OpcaoDestino({ activa, titulo, detalhe, aoEscolher }: { activa: boolean; titulo: ReactNode; detalhe?: ReactNode; aoEscolher: () => void }) {
  return (
    <button type="button" aria-pressed={activa} onClick={aoEscolher}
      className={`min-h-14 rounded-lg border-2 px-3 py-2 text-left text-sm ${activa ? 'border-primaria-600 bg-primaria-50' : 'border-slate-200 bg-superficie hover:border-primaria-500'}`}>
      <span className="block truncate font-semibold">{titulo}</span>
      {detalhe && <span className="block truncate text-slate-600">{detalhe}</span>}
    </button>
  )
}

/** Mesa com consumo: em que conta dela entra (todas as abertas), ou numa conta separada nova. */
export function ContasDestino({ mesa, contas, escolhida, textoSeparada, aoEscolher }: {
  mesa: Mesa
  contas: PedidoResumo[]
  /** A conta escolhida, 'separada' ou nada ainda. */
  escolhida: PedidoResumo | 'separada' | null
  textoSeparada: string
  aoEscolher: (escolha: PedidoResumo | 'separada') => void
}) {
  if (contas.length === 0)
    return <Alerta tipo="aviso">{`A mesa ${mesa.nome} não tem contas que possa abrir: foi paga entretanto ou é de outro responsável.`}</Alerta>
  return (
    <div className="grid gap-2 sm:grid-cols-2" role="group" aria-label={`Contas da mesa ${mesa.nome}`}>
      {contas.map((c) => (
        <OpcaoDestino key={c.id} activa={escolhida !== 'separada' && escolhida?.id === c.id} aoEscolher={() => aoEscolher(c)}
          titulo={`Juntar: ${nomeConta(c)}`} detalhe={`${c.numero} · ${formatarMoeda(c.total)}`} />
      ))}
      <OpcaoDestino activa={escolhida === 'separada'} aoEscolher={() => aoEscolher('separada')} titulo={textoSeparada} detalhe={`Na mesa ${mesa.nome}, sem juntar`} />
    </div>
  )
}
