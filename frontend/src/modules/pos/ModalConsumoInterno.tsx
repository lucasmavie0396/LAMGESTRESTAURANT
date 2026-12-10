import { useMemo, useState } from 'react'
import { Coffee, Loader2 } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Pedido, TipoConsumoInterno } from '../../types/api'
import { TIPOS_CONSUMO } from './tiposPos'
import { formatarMoeda } from '../../utils/formatar'

/**
 * Fecha o pedido como consumo interno: sem pagamento, fora das vendas e do caixa; o stock sai pela ficha técnica.
 * A chave de idempotência muda só quando os dados mudam: repetir depois de um erro de rede não duplica.
 */
export function ModalConsumoInterno({ pedido, aoFechar, aoRegistar }: {
  pedido: Pedido; aoFechar: () => void; aoRegistar: (p: Pedido) => void
}) {
  const { podeGravar } = useLigacao()
  const funcionarios = useDados(() => api.get<{ id: number; nome: string }[]>('/api/funcionarios/nomes'), [])
  const [tipo, setTipo] = useState<TipoConsumoInterno | null>(null)
  const [funcionarioId, setFuncionarioId] = useState('')
  const [beneficiario, setBeneficiario] = useState('')
  const [motivo, setMotivo] = useState('')
  const [aGravar, setAGravar] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const chave = useMemo(() => novaChaveIdempotencia(), [tipo, funcionarioId, beneficiario, motivo]) // eslint-disable-line react-hooks/exhaustive-deps

  const precisaMotivo = tipo === 'OfertaCliente' || tipo === 'Outro'
  const falta = tipo === null ? 'Escolha o tipo de consumo interno.'
    : tipo === 'RefeicaoPessoal' && !funcionarioId ? 'Escolha o funcionário.'
      : precisaMotivo && motivo.trim().length < 3 ? 'Indique o motivo.'
        : null

  const confirmar = async () => {
    if (!tipo) return
    setAGravar(true)
    setErro(null)
    try {
      const actualizado = await api.post<Pedido>(`/api/pedidos/${pedido.id}/consumo-interno`, {
        tipo, funcionarioId: funcionarioId ? Number(funcionarioId) : null, beneficiario: beneficiario.trim() || null,
        motivo: motivo.trim() || null, rowVersion: pedido.rowVersion,
      }, { 'Idempotency-Key': chave })
      aoRegistar(actualizado)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }

  return (
    <Modal titulo={`Consumo interno · ${pedido.numero}`} aoFechar={aoFechar} largura="max-w-xl"
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!podeGravar || aGravar || falta !== null} onClick={() => void confirmar()} title={falta ?? undefined}>
          {aGravar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Coffee className="h-4 w-4" aria-hidden />} Fechar como consumo interno
        </button>
      </>}>
      <div className="space-y-4">
        <p className="text-sm text-slate-600">
          Valor de venda <strong className="text-slate-900">{formatarMoeda(pedido.total)}</strong>. O pedido fecha sem pagamento: não conta como venda nem
          entra no caixa; o stock sai pela ficha técnica e fica no relatório «Consumo interno».
        </p>
        <div role="group" aria-label="Tipo de consumo interno" className="grid gap-2 sm:grid-cols-2">
          {TIPOS_CONSUMO.map((t) => (
            <button key={t.tipo} type="button" aria-pressed={tipo === t.tipo} onClick={() => setTipo(t.tipo)}
              className={`min-h-14 rounded-lg px-3 py-2 text-left ring-1 ${tipo === t.tipo ? 'bg-primaria-600 text-white ring-primaria-600' : 'bg-superficie ring-slate-300'}`}>
              <span className="block font-semibold">{t.texto}</span>
              <span className={`block text-xs ${tipo === t.tipo ? 'text-white/80' : 'text-slate-500'}`}>{t.ajuda}</span>
            </button>
          ))}
        </div>
        {tipo && (
          <div className="grid gap-3 sm:grid-cols-2">
            <div>
              <label htmlFor="consumoFuncionario" className="rotulo">Funcionário{tipo === 'RefeicaoPessoal' ? '' : ' (opcional)'}</label>
              <select id="consumoFuncionario" className="campo" value={funcionarioId} onChange={(e) => setFuncionarioId(e.target.value)}>
                <option value="">{funcionarios.dados ? '— escolha —' : 'A carregar…'}</option>
                {(funcionarios.dados ?? []).map((f) => <option key={f.id} value={f.id}>{f.nome}</option>)}
              </select>
            </div>
            {tipo !== 'RefeicaoPessoal' && (
              <div>
                <label htmlFor="consumoBeneficiario" className="rotulo">Para quem (opcional)</label>
                <input id="consumoBeneficiario" className="campo" maxLength={150} value={beneficiario} onChange={(e) => setBeneficiario(e.target.value)}
                  placeholder={tipo === 'OfertaCliente' ? 'Ex.: cliente da mesa 5' : ''} />
              </div>
            )}
            <div className="sm:col-span-2">
              <label htmlFor="consumoMotivo" className="rotulo">Motivo{precisaMotivo ? '' : ' (opcional)'}</label>
              <input id="consumoMotivo" className="campo" maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)}
                placeholder={tipo === 'OfertaCliente' ? 'Ex.: aniversário, reclamação do prato' : ''} />
            </div>
          </div>
        )}
        {funcionarios.erro && <Alerta tipo="erro">{funcionarios.erro}</Alerta>}
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
      </div>
    </Modal>
  )
}
