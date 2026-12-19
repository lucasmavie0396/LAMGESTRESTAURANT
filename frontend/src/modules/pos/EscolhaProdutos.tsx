import { Minus, Plus } from 'lucide-react'
import type { PedidoItem } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { valorParte } from './valorParte'

const quantidadeTexto = (q: number) => q.toLocaleString('pt-PT', { maximumFractionDigits: 3 })

/** Lista de produtos com a quantidade escolhida de cada um (a linha toda ou só algumas unidades): separar a conta, mover, devolver. */
export function EscolhaProdutos({ itens, escolha, aoMudar, verbo }: {
  itens: PedidoItem[]
  escolha: Record<number, number>
  aoMudar: (escolha: Record<number, number>) => void
  /** «separar» ou «devolver», para os leitores de ecrã. */
  verbo: string
}) {
  const mudar = (item: PedidoItem, q: number) => aoMudar({ ...escolha, [item.id]: Math.min(Math.max(q, 0), item.quantidade) })
  return (
    <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200" aria-label="Produtos da conta">
      {itens.map((i) => {
        const q = escolha[i.id] ?? 0
        const inteiro = Number.isInteger(i.quantidade)
        return (
          <li key={i.id} className={`flex items-center gap-3 p-2 ${q > 0 ? 'bg-primaria-50' : ''}`}>
            <div className="min-w-0 flex-1">
              <p className="truncate font-medium">{i.nomeProduto}</p>
              <p className="text-xs text-slate-500">{quantidadeTexto(i.quantidade)} {i.unidade} · {formatarMoeda(i.total)}</p>
            </div>
            {inteiro && i.quantidade > 1 && (
              <div className="flex items-center gap-1">
                <button type="button" className="btn-secundario h-10 w-10 p-0" aria-label={`Menos ${i.nomeProduto}`} disabled={q <= 0} onClick={() => mudar(i, q - 1)}>
                  <Minus className="h-4 w-4" aria-hidden />
                </button>
                <span className="w-14 text-center font-semibold tabular-nums" aria-label={`${i.nomeProduto} a ${verbo}`}>{q} / {i.quantidade}</span>
                <button type="button" className="btn-secundario h-10 w-10 p-0" aria-label={`Mais ${i.nomeProduto}`} disabled={q >= i.quantidade} onClick={() => mudar(i, q + 1)}>
                  <Plus className="h-4 w-4" aria-hidden />
                </button>
              </div>
            )}
            <button type="button" className={`${q === i.quantidade ? 'btn-primario' : 'btn-secundario'} min-w-20`} aria-pressed={q === i.quantidade}
              aria-label={`Tudo de ${i.nomeProduto}`} onClick={() => mudar(i, q === i.quantidade ? 0 : i.quantidade)}>
              Tudo
            </button>
            <span className="w-24 text-right text-sm font-semibold tabular-nums">{q > 0 ? formatarMoeda(valorParte(i, q)) : ''}</span>
          </li>
        )
      })}
    </ul>
  )
}
