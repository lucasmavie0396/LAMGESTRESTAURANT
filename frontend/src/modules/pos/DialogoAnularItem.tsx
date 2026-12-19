import { useState } from 'react'
import { Loader2, Minus, Plus } from 'lucide-react'
import { Modal } from '../../components/ui'
import type { PedidoItem } from '../../types/api'
import { numero } from '../stock/comum'
import { somaQuantidades } from './linhasPedido'

const MOTIVOS = ['Cliente desistiu', 'Erro no pedido', 'Produto em falta', 'Demorou muito']
const texto = (q: number) => q.toLocaleString('pt-PT', { maximumFractionDigits: 3, useGrouping: false })

/** Anular um produto já enviado: quantas unidades e porquê. O talão de anulação leva só essa quantidade. */
export function DialogoAnularItem({ enviadas, inicial, aoConfirmar, aoFechar }: {
  /** Linhas enviadas do mesmo produto (uma por envio). */
  enviadas: PedidoItem[]
  /** Quantidade com que abre: 1 no «−», tudo em «Cancelar item». */
  inicial: number
  aoConfirmar: (quantidade: number, motivo: string) => Promise<void>
  aoFechar: () => void
}) {
  const maximo = somaQuantidades(enviadas)
  const [escrita, setEscrita] = useState(texto(Math.min(inicial, maximo)))
  const [motivo, setMotivo] = useState('')
  const [aProcessar, setAProcessar] = useState(false)
  const quantidade = numero(escrita.replace(',', '.'))
  const quantidadeValida = Number.isFinite(quantidade) && quantidade > 0 && quantidade <= maximo && Number(quantidade.toFixed(3)) === quantidade
  const motivoValido = motivo.trim().length >= 3
  const mudar = (q: number) => setEscrita(texto(Math.min(Math.max(q, Math.min(1, maximo)), maximo)))
  const confirmar = async () => {
    setAProcessar(true)
    try {
      await aoConfirmar(quantidade, motivo.trim())
    } finally {
      setAProcessar(false)
    }
  }
  return (
    <Modal titulo={`Anular ${enviadas[0].nomeProduto}`} aoFechar={aoFechar}
      rodape={(
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Voltar</button>
          <button type="button" className="btn-perigo" disabled={aProcessar || !quantidadeValida || !motivoValido} onClick={() => void confirmar()}>
            {aProcessar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {quantidadeValida ? `Anular ${texto(quantidade)}` : 'Anular'}
          </button>
        </>
      )}>
      <div className="grid gap-4">
        <p className="text-sm text-slate-600">Já foi enviado: a cozinha/bar recebe a anulação só desta quantidade, e fica registado com o seu nome e o motivo.</p>
        <div>
          <label htmlFor="quantidadeAnular" className="rotulo">Quantidade a anular</label>
          <div className="flex items-center gap-2">
            <button type="button" className="btn-secundario h-12 w-12 p-0" aria-label="Anular menos" disabled={!quantidadeValida || quantidade <= 1} onClick={() => mudar(quantidade - 1)}>
              <Minus className="h-5 w-5" aria-hidden />
            </button>
            <input id="quantidadeAnular" className="campo h-12 w-24 text-center text-lg font-semibold tabular-nums" inputMode="decimal" value={escrita} onChange={(e) => setEscrita(e.target.value)} />
            <button type="button" className="btn-secundario h-12 w-12 p-0" aria-label="Anular mais" disabled={!quantidadeValida || quantidade >= maximo} onClick={() => mudar(quantidade + 1)}>
              <Plus className="h-5 w-5" aria-hidden />
            </button>
            <span className="text-sm text-slate-600">{`de ${texto(maximo)}`}</span>
            <button type="button" className="btn-secundario ml-auto" disabled={quantidade === maximo} onClick={() => setEscrita(texto(maximo))}>Tudo</button>
          </div>
          {!quantidadeValida && <p className="mt-1 text-sm text-red-600">{`Escreva uma quantidade até ${texto(maximo)}.`}</p>}
        </div>
        <div>
          <label htmlFor="motivo" className="rotulo">Motivo (obrigatório)</label>
          <div className="mb-2 flex flex-wrap gap-2">
            {MOTIVOS.map((m) => (
              <button key={m} type="button" aria-pressed={motivo === m} onClick={() => setMotivo(m)}
                className={`min-h-11 rounded-full border px-3 text-sm ${motivo === m ? 'border-primaria-600 bg-primaria-50 font-medium text-primaria-700' : 'border-slate-300 bg-superficie'}`}>{m}</button>
            ))}
          </div>
          <input id="motivo" className="campo" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="Ou escreva outro motivo" />
          {!motivoValido && motivo.length > 0 && <p className="mt-1 text-sm text-red-600">Pelo menos 3 caracteres.</p>}
        </div>
      </div>
    </Modal>
  )
}
