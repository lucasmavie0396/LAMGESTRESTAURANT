import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { CalendarClock, Phone, ReceiptText } from 'lucide-react'
import { api } from '../../api/cliente'
import { Etiqueta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { EstadoMarcacao, MarcacaoAgenda } from '../../types/api'
import { dataCurta, horaLocal, utcParaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { P } from '../../utils/permissoes'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { DialogoMotivo } from '../pos/Dialogos'
import { COR_ESTADO, NOME_ESTADO, porCumprir } from './agenda'
import { NotasSaudeCliente } from './MarcacoesCliente'

/** Uma marcação e o que se pode fazer com ela: receber o cliente, abrir a conta, remarcar, cancelar ou registar a falta. */
export function DetalheMarcacao({ marcacao: m, aoMudar, aoRemarcar, aoFechar }: {
  marcacao: MarcacaoAgenda
  aoMudar: (m: MarcacaoAgenda) => void
  aoRemarcar: () => void
  aoFechar: () => void
}) {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const navegar = useNavigate()
  const [cancelar, setCancelar] = useState(false)
  const [aGravar, setAGravar] = useState(false)
  const contaAberta = m.pedidoId !== null && m.pedidoEstado !== 'Cancelado' && m.pedidoEstado !== 'Estornado'

  const executar = async (accao: () => Promise<void>) => {
    setAGravar(true)
    try {
      await accao()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }
  const mudarEstado = (estado: EstadoMarcacao, motivo: string | null = null) => executar(async () => {
    aoMudar(await api.post<MarcacaoAgenda>(`/api/marcacoes/${m.id}/estado`, { estado, motivo, rowVersion: m.rowVersion }))
    avisos.sucesso(`Marcação de ${m.nomeCliente}: ${NOME_ESTADO[estado].toLowerCase()}.`)
  })
  const abrirConta = () => executar(async () => {
    const aberta = await api.post<MarcacaoAgenda>(`/api/marcacoes/${m.id}/conta`, { rowVersion: m.rowVersion, terminalId: lerTerminalLocal() })
    navegar(`/pos?pedido=${aberta.pedidoId}`)
  })

  if (cancelar) {
    return <DialogoMotivo titulo={`Cancelar marcação de ${m.nomeCliente}`} texto="Cancelar marcação" descricao="A hora fica livre para outros clientes."
      aoFechar={() => setCancelar(false)} aoConfirmar={async (motivo) => { await mudarEstado('Cancelada', motivo); setCancelar(false) }} />
  }

  const bloqueado = aGravar || !podeGravar
  return (
    <Modal titulo={m.nomeCliente} aoFechar={aoFechar} largura="max-w-xl" rodape={<button type="button" className="btn-secundario" onClick={aoFechar}>Fechar</button>}>
      <div className="space-y-4">
        <div className="flex flex-wrap items-center gap-3 text-sm">
          <Etiqueta cor={COR_ESTADO[m.estado]}>{NOME_ESTADO[m.estado]}</Etiqueta>
          <span className="flex items-center gap-1 font-medium tabular-nums"><CalendarClock className="h-4 w-4" aria-hidden /> {dataCurta(utcParaLocal(m.inicioUtc).data)} · {horaLocal(m.inicioUtc)}–{horaLocal(m.fimUtc)}</span>
          {m.telefone && <a className="flex items-center gap-1 text-primaria-700 hover:underline" href={`tel:${m.telefone.replace(/\s/g, '')}`}><Phone className="h-4 w-4" aria-hidden />{m.telefone}</a>}
        </div>
        <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200 text-sm">
          {m.servicos.map((s) => (
            <li key={s.id} className="flex items-center justify-between gap-3 px-3 py-2">
              <div>
                <p className="font-medium" translate="no"><span className="tabular-nums">{horaLocal(s.inicioUtc)}</span> {s.servico}</p>
                <p className="text-xs text-slate-500"><span translate="no">{s.profissional}</span> {s.profissionalEscolhido && <span>(escolha do cliente)</span>}{s.lugar && <span translate="no"> · {s.lugar}</span>}</p>
              </div>
              <span className="tabular-nums">{formatarMoeda(s.precoPrevisto)}</span>
            </li>
          ))}
          <li className="flex justify-between px-3 py-2 font-semibold"><span>Total previsto</span><span className="tabular-nums">{formatarMoeda(m.totalPrevisto)}</span></li>
        </ul>
        {m.observacoes && <p className="text-sm italic text-slate-600" translate="no">{m.observacoes}</p>}
        {m.motivoCancelamento && <p className="text-sm text-red-700"><span>Motivo:</span> <span translate="no">{m.motivoCancelamento}</span></p>}
        {m.clienteId && <NotasSaudeCliente clienteId={m.clienteId} soLeitura />}
        <div className="flex flex-wrap gap-2">
          {(porCumprir(m) || m.estado === 'Chegada') && !contaAberta && tem(P.posUsar) && (
            <button type="button" className="btn-primario" disabled={bloqueado} onClick={() => void abrirConta()}>
              <ReceiptText className="h-4 w-4" aria-hidden /> {m.estado === 'Chegada' ? 'Abrir conta' : 'Chegou: abrir conta'}
            </button>
          )}
          {contaAberta && tem(P.posUsar) && (
            <button type="button" className="btn-primario" onClick={() => navegar(`/pos?pedido=${m.pedidoId}`)}><ReceiptText className="h-4 w-4" aria-hidden /> <span>Ver conta</span> {m.pedidoNumero}</button>
          )}
          {m.estado === 'Pendente' && <button type="button" className="btn-secundario" disabled={bloqueado} onClick={() => void mudarEstado('Confirmada')}>Confirmar</button>}
          {porCumprir(m) && (
            <>
              <button type="button" className="btn-secundario" disabled={bloqueado} onClick={() => void mudarEstado('Chegada')}>Só chegou</button>
              <button type="button" className="btn-secundario" disabled={bloqueado} onClick={aoRemarcar}>Remarcar</button>
              {Date.parse(m.inicioUtc) < Date.now() && <button type="button" className="btn-secundario" disabled={bloqueado} onClick={() => void mudarEstado('Faltou')}>Faltou</button>}
              <button type="button" className="btn-secundario text-red-700" disabled={bloqueado} onClick={() => setCancelar(true)}>Cancelar marcação</button>
            </>
          )}
        </div>
      </div>
    </Modal>
  )
}
