import { useState } from 'react'
import { HeartPulse, Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { MarcacaoAgenda, NotasSaude } from '../../types/api'
import { formatarDataHora } from '../../utils/formatar'
import { COR_ESTADO, NOME_ESTADO } from './agenda'

/** Notas de saúde (alergias, cuidados): só aparecem a quem tem a permissão. */
export function NotasSaudeCliente({ clienteId, soLeitura = false }: { clienteId: number; soLeitura?: boolean }) {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const pode = tem('clientes.notas-saude')
  const notas = useDados(() => (pode ? api.get<NotasSaude>(`/api/clientes/${clienteId}/notas-saude`) : Promise.resolve(null)), [clienteId, pode])
  const [texto, setTexto] = useState<string | null>(null)
  const [aGravar, setAGravar] = useState(false)
  if (!pode || !notas.dados) return null
  if (soLeitura) {
    if (!notas.dados.texto) return null
    return (
      <div className="flex gap-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
        <HeartPulse className="h-5 w-5 shrink-0" aria-hidden />
        <p><span className="font-semibold">Notas de saúde:</span> <span translate="no">{notas.dados.texto}</span></p>
      </div>
    )
  }
  const gravado = notas.dados
  const valor = texto ?? gravado.texto ?? ''
  const guardar = async () => {
    setAGravar(true)
    try {
      notas.setDados(await api.put<NotasSaude>(`/api/clientes/${clienteId}/notas-saude`, { texto: valor.trim() || null, rowVersion: gravado.rowVersion }))
      setTexto(null)
      avisos.sucesso('Notas de saúde guardadas.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }
  return (
    <section>
      <label htmlFor="notasSaude" className="mb-1 flex items-center gap-2 font-semibold"><HeartPulse className="h-4 w-4" aria-hidden /> Notas de saúde</label>
      <p className="mb-2 text-xs text-slate-500">Alergias, condições e cuidados. Só as vê quem tem essa permissão no perfil.</p>
      <textarea id="notasSaude" rows={2} className="campo py-2" maxLength={1000} value={valor} onChange={(e) => setTexto(e.target.value)} />
      {valor !== (gravado.texto ?? '') && (
        <button type="button" className="btn-primario mt-2" disabled={aGravar || !podeGravar} onClick={() => void guardar()}>
          {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar notas
        </button>
      )}
    </section>
  )
}

/** Histórico de marcações na ficha do cliente (só aparece se houver alguma). */
export function MarcacoesCliente({ clienteId }: { clienteId: number }) {
  const lista = useDados(() => api.get<MarcacaoAgenda[]>(`/api/marcacoes/cliente/${clienteId}`), [clienteId])
  if (!lista.dados?.length) return null
  return (
    <section aria-labelledby="tMarcacoesCliente">
      <h3 id="tMarcacoesCliente" className="mb-2 font-semibold">Marcações</h3>
      <ul className="max-h-48 divide-y divide-slate-100 overflow-auto text-sm">
        {lista.dados.map((m) => (
          <li key={m.id} className="flex items-center justify-between gap-3 py-1.5">
            <span translate="no"><span className="tabular-nums">{formatarDataHora(m.inicioUtc)}</span> · {m.servicos.map((s) => `${s.servico} (${s.profissional})`).join(', ')}</span>
            <Etiqueta cor={COR_ESTADO[m.estado]}>{NOME_ESTADO[m.estado]}</Etiqueta>
          </li>
        ))}
      </ul>
    </section>
  )
}
