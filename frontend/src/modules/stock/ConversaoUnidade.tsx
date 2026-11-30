import type { Unidade } from '../../types/api'
import { n3, numero } from './comum'

/**
 * Mudança de unidade num produto ou artigo que já existe. Entre unidades do mesmo tipo (kg ↔ g) a conversão é automática;
 * entre tipos diferentes (un → kg) pede quanto vale 1 unidade antiga na nova, para converter o stock e as fichas técnicas.
 * O histórico fica na unidade antiga (o servidor cria um artigo novo quando já há movimentos).
 */
export function ConversaoUnidade({ id, antiga, nova, valor, aoMudar, saldo, erro }: {
  id: string
  antiga: Unidade | undefined
  nova: Unidade | undefined
  valor: string
  aoMudar: (valor: string) => void
  /** Stock actual na unidade antiga (para mostrar quanto fica na nova). */
  saldo?: number
  erro?: boolean
}) {
  if (!antiga || !nova || antiga.id === nova.id) return null
  const mesmoTipo = antiga.dimensao === nova.dimensao
  const factor = mesmoTipo ? antiga.factorParaBase / nova.factorParaBase : numero(valor)
  const previsao = saldo && factor > 0 ? ` O stock actual (${n3.format(saldo)} ${antiga.codigo}) passa a ${n3.format(saldo * factor)} ${nova.codigo}.` : ''
  return (
    <div className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm sm:col-span-2" role="group" aria-label="Mudança de unidade">
      <p className="font-medium text-amber-900">Mudança de unidade: {antiga.nome} ({antiga.codigo}) → {nova.nome} ({nova.codigo})</p>
      {mesmoTipo ? (
        <p className="mt-1 text-amber-900">Conversão automática: 1 {antiga.codigo} = {n3.format(factor)} {nova.codigo}.{previsao}</p>
      ) : (
        <div className="mt-2 flex flex-wrap items-center gap-2">
          <label htmlFor={id} className="text-amber-900">1 {antiga.codigo} equivale a</label>
          <input id={id} type="number" min={0} step="any" inputMode="decimal" className={`campo w-32 ${erro ? 'campo-erro' : ''}`} value={valor}
            onChange={(e) => aoMudar(e.target.value)} placeholder="ex.: 0,25" />
          <span className="text-amber-900">{nova.codigo}</span>
          {previsao && <p className="w-full text-amber-900">{previsao.trim()}</p>}
        </div>
      )}
      <p className="mt-1 text-xs text-amber-800">
        Os movimentos já feitos ficam na unidade antiga (no artigo anterior, com o código arquivado); o stock e as fichas técnicas passam para a unidade nova.
        {!mesmoTipo && ' A conversão só é obrigatória se houver stock, movimentos ou fichas técnicas.'}
      </p>
    </div>
  )
}
