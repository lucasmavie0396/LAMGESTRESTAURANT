import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Loader2 } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Carregando, Modal } from '../../components/ui'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { MetodoPagamento, Pedido, ResultadoDevolucao, SessaoCaixa } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { naoCredito } from '../../utils/metodos'
import { OpcaoDestino } from './ContasDestino'
import { EscolhaProdutos } from './EscolhaProdutos'
import { valorParte } from './valorParte'

/**
 * Estorno de um pedido pago, todo ou só de alguns produtos: devolve o valor pela sessão de caixa aberta deste terminal, emite a
 * nota de crédito e repõe o stock (na devolução de produtos, só se ainda se aproveitam). Exige permissão e motivo; fica na auditoria.
 */
export function DialogoEstorno({ pedido, aoEstornar, aoFechar }: { pedido: Pedido; aoEstornar: (p: Pedido, mensagem: string) => void; aoFechar: () => void }) {
  const { podeGravar } = useLigacao()
  const terminalId = lerTerminalLocal()
  const sessao = useDados(
    () => (terminalId ? api.get<SessaoCaixa | undefined>(`/api/caixa/terminais/${terminalId}/sessao-aberta`) : Promise.resolve(undefined)),
    [terminalId],
  )
  const { dados: metodos } = useDados(() => api.get<MetodoPagamento[]>('/api/caixa/metodos-pagamento').then((l) => l.filter(naoCredito)), [])
  // Por omissão, devolve pelo método do primeiro pagamento.
  const sugerido = metodos?.find((m) => m.nome === pedido.pagamentos.find((p) => p.estado === 'Valido')?.metodo)?.id ?? null
  const [metodoId, setMetodoId] = useState<number | null>(null)
  const metodo = metodoId ?? sugerido
  const [motivo, setMotivo] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aProcessar, setAProcessar] = useState(false)
  const itens = pedido.itens.filter((i) => !i.cancelado)
  const podeParte = !!pedido.reciboNumero?.startsWith('VD-') && (itens.length > 1 || itens.some((i) => i.quantidade > 1))
  const [parte, setParte] = useState(false)
  const [escolha, setEscolha] = useState<Record<number, number>>({})
  const [reporStock, setReporStock] = useState(true)
  const [chave] = useState(novaChaveIdempotencia)
  const linhas = itens.filter((i) => (escolha[i.id] ?? 0) > 0).map((i) => ({ itemId: i.id, quantidade: escolha[i.id] }))
  const tudo = itens.every((i) => (escolha[i.id] ?? 0) === i.quantidade)
  // Aproximado: o valor certo é o da nota de crédito, calculado no servidor.
  const valor = itens.reduce((s, i) => s + valorParte(i, escolha[i.id] ?? 0), 0) * (pedido.subtotal > 0 ? 1 - pedido.desconto / pedido.subtotal : 1)

  const estornar = async () => {
    if (!sessao.dados || !metodo) return
    setErro(null)
    setAProcessar(true)
    try {
      if (parte) {
        const r = await api.post<ResultadoDevolucao>(`/api/pedidos/${pedido.id}/devolver`,
          { sessaoCaixaId: sessao.dados.id, metodoPagamentoId: metodo, motivo: motivo.trim(), rowVersion: pedido.rowVersion, linhas, reporStock },
          { 'Idempotency-Key': chave })
        return aoEstornar(r.pedido, `Devolva ${formatarMoeda(r.valor)} ao cliente. Nota de crédito ${r.notaCredito}.`)
      }
      const estornado = await api.post<Pedido>(`/api/pedidos/${pedido.id}/estornar`, {
        sessaoCaixaId: sessao.dados.id, metodoPagamentoId: metodo, motivo: motivo.trim(), rowVersion: pedido.rowVersion,
      })
      aoEstornar(estornado, `Pedido ${estornado.numero} estornado.`)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAProcessar(false)
    }
  }

  const semCaixa = !terminalId || (!sessao.aCarregar && !sessao.dados)
  return (
    <Modal titulo={`Estornar ${pedido.numero}`} aoFechar={aoFechar} largura={parte ? 'max-w-2xl' : undefined}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-perigo" onClick={() => void estornar()}
          disabled={aProcessar || !podeGravar || semCaixa || !metodo || motivo.trim().length < 3 || (parte && (linhas.length === 0 || tudo))}>
          {aProcessar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {parte ? `Devolver ≈ ${formatarMoeda(valor)}` : `Estornar ${formatarMoeda(pedido.totalPago)}`}
        </button>
      </>}>
      {sessao.aCarregar ? <Carregando /> : semCaixa ? (
        <Alerta tipo="aviso">O reembolso sai da caixa: abra o caixa neste terminal. <Link to="/caixa" className="font-medium underline">Ir para o Caixa</Link></Alerta>
      ) : (
        <div className="space-y-4">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          {podeParte && (
            <div className="grid gap-2 sm:grid-cols-2" role="group" aria-label="O que se devolve">
              <OpcaoDestino activa={!parte} aoEscolher={() => setParte(false)} titulo="O pedido todo" detalhe={formatarMoeda(pedido.totalPago)} />
              <OpcaoDestino activa={parte} aoEscolher={() => setParte(true)} titulo="Só alguns produtos" detalhe="O resto do pedido continua pago" />
            </div>
          )}
          {parte && (
            <>
              <EscolhaProdutos itens={itens} escolha={escolha} aoMudar={setEscolha} verbo="devolver" />
              {tudo && <Alerta tipo="aviso">Escolheu todos os produtos: escolha «O pedido todo».</Alerta>}
              <label className="flex items-start gap-2 text-sm">
                <input type="checkbox" className="mt-1" checked={reporStock} onChange={(e) => setReporStock(e.target.checked)} />
                <span>Repor o stock<span className="block text-xs text-slate-500">Desligue se o produto já não se aproveita (ex.: prato servido).</span></span>
              </label>
              <p className="text-sm text-slate-600">É emitida a nota de crédito destes produtos, e é ela que dá o valor certo a devolver.{pedido.desconto > 0 && ' O desconto do pedido é descontado na proporção.'}</p>
            </>
          )}
          {!parte && <p className="text-sm text-slate-600">
            O cliente recebe <strong>{formatarMoeda(pedido.totalPago)}</strong>. {pedido.reciboNumero?.startsWith('VD-') ? <>É emitida a nota de crédito da venda a dinheiro {pedido.reciboNumero}</> : <>O recibo {pedido.reciboNumero} fica anulado</>}, o stock é reposto e a operação
            fica registada.
          </p>}
          <div>
            <label htmlFor="metodoEstorno" className="rotulo">Devolver por</label>
            <select id="metodoEstorno" className="campo" value={metodo ?? ''} onChange={(e) => setMetodoId(Number(e.target.value))}>
              <option value="" disabled>Seleccione…</option>
              {metodos?.filter((m) => m.activo).map((m) => <option key={m.id} value={m.id}>{m.nome}</option>)}
            </select>
          </div>
          <div>
            <label htmlFor="motivoEstorno" className="rotulo">Motivo (obrigatório)</label>
            <textarea id="motivoEstorno" rows={3} className="campo py-2" maxLength={1000} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
          </div>
          <p className="text-xs text-slate-500">Sessão de caixa n.º {sessao.dados?.id} · {sessao.dados?.terminal}</p>
        </div>
      )}
    </Modal>
  )
}
