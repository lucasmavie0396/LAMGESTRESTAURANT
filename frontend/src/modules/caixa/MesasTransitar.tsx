import type { ContaAbertaDia } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { todasConfirmadas } from './mesasConfirmadas'

/** Contas ainda abertas: número, local, responsável e o que falta pagar. */
export function TabelaContas({ contas }: { contas: ContaAbertaDia[] }) {
  return (
    <table className="w-full text-sm" aria-label="Contas em aberto">
      <thead className="bg-slate-50 text-left text-slate-600">
        <tr><th className="px-3 py-1.5">Conta</th><th className="px-3 py-1.5">Local</th><th className="px-3 py-1.5">Responsável</th><th className="px-3 py-1.5 text-right">Por pagar</th></tr>
      </thead>
      <tbody className="divide-y divide-slate-100 tabular-nums">
        {contas.map((p) => (
          <tr key={p.pedidoId}>
            <td className="px-3 py-1.5">{p.numero}</td><td className="px-3 py-1.5">{p.local}</td><td className="px-3 py-1.5">{p.responsavel ?? '—'}</td>
            <td className="px-3 py-1.5 text-right">{formatarMoeda(p.total - p.pago)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/** Confirmação obrigatória, com a opção «Permitir fechar o dia com mesas abertas» ligada: estas mesas passam para o dia seguinte. */
export function ConfirmarMesas({ mesas, confirmadas, aoMudar }: { mesas: ContaAbertaDia[]; confirmadas: number[]; aoMudar: (ids: number[]) => void }) {
  return (
    <label className="flex items-start gap-3 rounded-lg border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900">
      <input type="checkbox" className="mt-0.5 h-5 w-5" checked={todasConfirmadas(mesas, confirmadas)}
        onChange={(e) => aoMudar(e.target.checked ? mesas.map((m) => m.pedidoId) : [])} />
      <span>
        <span className="font-medium">Confirmo que estas mesas passam para o dia seguinte:</span> {[...new Set(mesas.map((m) => m.local))].join(', ')}
      </span>
    </label>
  )
}
