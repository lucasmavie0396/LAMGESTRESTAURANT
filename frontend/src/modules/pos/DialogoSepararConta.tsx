import { useMemo, useState } from 'react'
import { Loader2, Minus, Plus } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { mensagemErro } from '../../hooks/useDados'
import type { LinhaSeparar, Mesa, Pedido, PedidoItem, ResultadoSeparacao } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'

const quantidadeTexto = (q: number) => q.toLocaleString('pt-PT', { maximumFractionDigits: 3 })

/** Valor aproximado da parte escolhida de uma linha (o servidor recalcula com as promoções e o desconto da conta). */
const valorParte = (item: PedidoItem, q: number) => (item.quantidade > 0 ? (item.total / item.quantidade) * q : 0)

/**
 * «Separar a conta» de uma mesa: escolhe-se o que sai (a linha toda ou só algumas unidades) e para onde vai:
 * uma conta à parte, sem mesa, para o cliente pagar já; ou outra mesa (livre: conta nova; ocupada: junta à conta dela).
 * O servidor valida e recalcula tudo; a chave de idempotência é a mesma enquanto o diálogo está aberto.
 */
export function DialogoSepararConta({ pedido, mesas, podeOutraMesa, aoFechar, aoSeparar }: {
  pedido: Pedido
  /** Mesas do posto (para «Outra mesa»); vazio esconde a opção. */
  mesas: Mesa[] | null
  podeOutraMesa: boolean
  aoFechar: () => void
  aoSeparar: (resultado: ResultadoSeparacao, mesa: Mesa | null) => void
}) {
  const itens = pedido.itens.filter((i) => !i.cancelado)
  const [escolha, setEscolha] = useState<Record<number, number>>({})
  const [destino, setDestino] = useState<'aparte' | 'mesa'>('aparte')
  const [mesaId, setMesaId] = useState<number | ''>('')
  const [aGravar, setAGravar] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const [chave] = useState(novaChaveIdempotencia)

  const outrasMesas = useMemo(
    () => (mesas ?? []).filter((m) => m.id !== pedido.mesaId && m.activo && m.estado !== 'Indisponivel'),
    [mesas, pedido.mesaId],
  )
  const linhas: LinhaSeparar[] = itens.filter((i) => (escolha[i.id] ?? 0) > 0).map((i) => ({ itemId: i.id, quantidade: escolha[i.id] }))
  const valor = itens.reduce((s, i) => s + valorParte(i, escolha[i.id] ?? 0), 0)
  const tudo = itens.length > 0 && itens.every((i) => (escolha[i.id] ?? 0) === i.quantidade)
  const mesa = outrasMesas.find((m) => m.id === mesaId) ?? null
  const podeSeparar = linhas.length > 0 && !tudo && (destino === 'aparte' || mesa !== null) && !aGravar

  const mudar = (item: PedidoItem, q: number) => setEscolha((e) => ({ ...e, [item.id]: Math.min(Math.max(q, 0), item.quantidade) }))

  const separar = async () => {
    setAGravar(true)
    setErro(null)
    try {
      const r = await api.post<ResultadoSeparacao>(`/api/pedidos/${pedido.id}/separar`,
        { linhas, mesaDestinoId: destino === 'mesa' ? mesa?.id : null, motivo: null, rowVersion: pedido.rowVersion },
        { 'Idempotency-Key': chave })
      aoSeparar(r, destino === 'mesa' ? mesa : null)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }

  return (
    <Modal titulo="Separar a conta" aoFechar={aoFechar} largura="max-w-2xl"
      rodape={(
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" disabled={!podeSeparar} onClick={() => void separar()}>
            {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            {destino === 'aparte' ? 'Separar e pagar' : 'Passar para a mesa'}
          </button>
        </>
      )}>
      <div className="grid gap-4">
        <p className="text-sm text-slate-600">Escolha o que sai desta conta (toque na quantidade ou em «Tudo»).</p>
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
                    <span className="w-14 text-center font-semibold tabular-nums" aria-label={`${i.nomeProduto} a separar`}>{q} / {i.quantidade}</span>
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

        <fieldset className="grid gap-2">
          <legend className="mb-1 text-sm font-medium">Para onde vai</legend>
          <label className="flex items-start gap-2 text-sm">
            <input type="radio" name="destino-separar" className="mt-1" checked={destino === 'aparte'} onChange={() => setDestino('aparte')} />
            <span><strong>Conta à parte, para pagar já</strong><br />
              <span className="text-slate-500">Abre o pagamento desta parte; o resto fica na mesa {pedido.mesaNome}.</span></span>
          </label>
          {podeOutraMesa && outrasMesas.length > 0 && (
            <label className="flex items-start gap-2 text-sm">
              <input type="radio" name="destino-separar" className="mt-1" checked={destino === 'mesa'} onChange={() => setDestino('mesa')} />
              <span className="grid flex-1 gap-1">
                <strong>Outra mesa</strong>
                <select className="campo" aria-label="Mesa de destino" value={mesaId} disabled={destino !== 'mesa'}
                  onChange={(e) => setMesaId(e.target.value ? Number(e.target.value) : '')}>
                  <option value="">Escolha a mesa…</option>
                  {outrasMesas.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.nome} · {m.zonaNome} · {m.estado === 'Ocupada' ? 'ocupada: junta à conta dela' : 'livre: conta nova'}
                    </option>
                  ))}
                </select>
              </span>
            </label>
          )}
        </fieldset>

        <div className="flex items-center justify-between rounded-lg bg-slate-50 p-3 text-sm">
          <span className="text-slate-600">Valor a separar (aproximado)</span>
          <strong className="text-lg tabular-nums">{formatarMoeda(valor)}</strong>
        </div>
        {pedido.desconto > 0 && <p className="text-xs text-slate-500">O desconto da conta divide-se na proporção do que sai.</p>}
        {tudo && <Alerta tipo="aviso">Escolheu tudo: para mudar a conta inteira use «Transferir», ou pague a conta toda.</Alerta>}
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
      </div>
    </Modal>
  )
}
