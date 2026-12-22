import { useState } from 'react'
import { api, ErroApi } from '../../api/cliente'
import { Alerta, Confirmacao, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { SessaoCaixa } from '../../types/api'
import { imprimirFechoAutomatico } from '../../utils/fechoAutomatico'
import { formatarMoeda } from '../../utils/formatar'

/**
 * Fecho de caixa: contagem cega de cada método e confirmação. Usa-se no menu Caixa e, para os caixas ainda abertos, em «Fechar Dia».
 */
export function FecharCaixaModal({ sessao, titulo = 'Fechar caixa', aoFechar, aoFecharSessao }: { sessao: SessaoCaixa; titulo?: string; aoFechar: () => void; aoFecharSessao: (s: SessaoCaixa) => void }) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  // Fecho cego: o servidor diz o que contar, mas não quanto devia haver.
  const linhas = sessao.porMetodo.filter((m) => m.contar)
  const [contagens, setContagens] = useState<Record<number, string>>({})
  const [observacoes, setObservacoes] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [confirmar, setConfirmar] = useState(false)
  const [aFechar, setAFechar] = useState(false)

  const valorContado = (id: number) => (contagens[id] === undefined || contagens[id] === '' ? null : Number(contagens[id]))
  const emFalta = linhas.filter((l) => valorContado(l.metodoPagamentoId) === null)
  const invalidos = linhas.filter((l) => {
    const v = valorContado(l.metodoPagamentoId)
    return v !== null && (!Number.isFinite(v) || v < 0)
  })

  const pedirConfirmacao = () => {
    if (emFalta.length > 0) return setErro(`Indique o valor contado em: ${emFalta.map((l) => l.metodo).join(', ')}.`)
    if (invalidos.length > 0) return setErro('Há valores contados inválidos.')
    setErro(null)
    setConfirmar(true)
  }

  const fechar = async () => {
    setAFechar(true)
    try {
      const s = await api.post<SessaoCaixa>(`/api/caixa/sessoes/${sessao.id}/fechar`, {
        contagens: linhas.map((l) => ({ metodoPagamentoId: l.metodoPagamentoId, valorContado: valorContado(l.metodoPagamentoId) ?? 0 })),
        observacoes: observacoes || null,
        rowVersion: sessao.rowVersion,
      })
      avisos.sucesso('Caixa fechado.')
      void imprimirFechoAutomatico({ sessaoId: s.id }, avisos, 80)
      aoFecharSessao(s)
    } catch (e) {
      setConfirmar(false)
      setErro(e instanceof ErroApi && e.estado === 409 ? `${e.message} Feche esta janela para ver os valores actualizados.` : mensagemErro(e))
    } finally {
      setAFechar(false)
    }
  }

  return (
    <>
      <Modal titulo={titulo} aoFechar={aoFechar} largura="max-w-2xl"
        rodape={<>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-perigo" onClick={pedirConfirmacao} disabled={!podeGravar}>Fechar caixa</button>
        </>}>
        <div className="space-y-4">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          <p className="text-sm text-slate-600">
            Conte o dinheiro e os comprovativos de cada método e introduza o que contou. O valor esperado e as diferenças só aparecem
            depois de confirmar o fecho, no relatório; os valores contados não podem ser alterados depois.
          </p>
          <table className="w-full text-sm">
            <thead className="text-left text-slate-600">
              <tr>
                <th scope="col" className="py-2">Método</th>
                <th scope="col" className="py-2 text-right">Valor contado</th>
              </tr>
            </thead>
            <tbody className="tabular-nums">
              {linhas.map((l) => (
                <tr key={l.metodoPagamentoId} className="border-t border-slate-100">
                  <td className="py-2 font-medium">{l.metodo}</td>
                  <td className="py-2 pl-4">
                    <input type="number" inputMode="decimal" min={0} step="0.01" className="campo text-right" aria-label={`Valor contado em ${l.metodo}`}
                      value={contagens[l.metodoPagamentoId] ?? ''} onChange={(e) => setContagens((c) => ({ ...c, [l.metodoPagamentoId]: e.target.value }))} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <div>
            <label htmlFor="obsFecho" className="rotulo">Observações (ex.: justificação de diferenças)</label>
            <textarea id="obsFecho" rows={2} className="campo py-2" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
          </div>
        </div>
      </Modal>
      {confirmar && (
        <Confirmacao
          titulo="Confirmar fecho de caixa"
          mensagem={<>
            A sessão será fechada com os valores contados:{' '}
            <strong>{linhas.map((l) => `${l.metodo} ${formatarMoeda(valorContado(l.metodoPagamentoId) ?? 0)}`).join(' · ')}</strong>.
            Esta operação não pode ser desfeita; a seguir aparece o relatório com o valor esperado e as diferenças.
          </>}
          textoConfirmar="Confirmar fecho"
          perigo
          aProcessar={aFechar}
          aoCancelar={() => setConfirmar(false)}
          aoConfirmar={() => void fechar()}
        />
      )}
    </>
  )
}
