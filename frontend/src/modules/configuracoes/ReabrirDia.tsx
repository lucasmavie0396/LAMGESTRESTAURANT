import { useState } from 'react'
import { CalendarClock } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Confirmacao } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { DiaOperacao, EstadoDiaOperacao } from '../../types/api'
import { dataCurta } from '../../utils/datas'
import { formatarDataHora } from '../../utils/formatar'
import { P } from '../../utils/permissoes'

/**
 * Configurações → Sistema: reabrir o último dia fechado por engano. Só com a permissão «Reabrir um dia fechado» (por omissão, só o
 * Administrador), com motivo, sem nenhum dia aberto. O fecho anterior fica guardado e o próximo fecho tem número novo.
 */
export function ReabrirDia() {
  const { tem } = useSessao()
  const pode = tem(P.caixaDiaReabrir)
  if (!pode) return null
  return <CartaoReabrirDia />
}

function CartaoReabrirDia() {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const estado = useDados(() => api.get<EstadoDiaOperacao>('/api/caixa/dias/estado'), [])
  const [motivo, setMotivo] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [confirmar, setConfirmar] = useState(false)
  const [aReabrir, setAReabrir] = useState(false)
  const [reaberto, setReaberto] = useState<DiaOperacao | null>(null)

  const titulo = (
    <h2 className="flex items-center gap-2 text-lg font-semibold"><CalendarClock className="h-5 w-5 text-primaria-700" aria-hidden /> Reabrir dia fechado por engano</h2>
  )
  if (estado.erro) return <section className="cartao space-y-3 p-4">{titulo}<Alerta tipo="erro">{estado.erro}</Alerta></section>
  if (!estado.dados) return <section className="cartao space-y-3 p-4">{titulo}<Carregando /></section>
  const { aberto, ultimoFechado: dia } = estado.dados

  const reabrir = async () => {
    if (!dia) return
    setAReabrir(true)
    try {
      const r = await api.post<DiaOperacao>(`/api/caixa/dias/${dia.id}/reabrir`, { motivo: motivo.trim(), rowVersion: dia.rowVersion })
      avisos.sucesso(`Dia ${dataCurta(r.data)} reaberto.`)
      setReaberto(r)
      setMotivo('')
      setConfirmar(false)
      void estado.recarregar()
    } catch (e) {
      setConfirmar(false)
      setErro(mensagemErro(e))
    } finally {
      setAReabrir(false)
    }
  }

  return (
    <section className="cartao space-y-3 p-4" aria-label="Reabrir dia fechado por engano">
      {titulo}
      <p className="text-sm text-slate-600">
        Só o último dia fechado, e só quando não há nenhum dia aberto. O fecho anterior (número e resumo) fica guardado e na auditoria;
        ao fechar de novo, o fecho tem número novo e diz que substitui o anterior. Os caixas desse dia que já estavam fechados continuam fechados.
      </p>
      {reaberto && (
        <Alerta tipo="sucesso">
          O dia {dataCurta(reaberto.data)} está aberto de novo. Feche-o no menu Caixa → «Fechar Dia» quando estiver tudo certo.
        </Alerta>
      )}
      {erro && <Alerta tipo="erro">{erro}</Alerta>}
      {aberto ? (
        !reaberto && <Alerta tipo="info">O dia {dataCurta(aberto.data)} está aberto: não há nada a reabrir. Feche-o no menu Caixa, se for preciso.</Alerta>
      ) : !dia ? (
        <Alerta tipo="info">Ainda não há nenhum dia fechado.</Alerta>
      ) : (
        <>
          <div className="rounded-lg border border-slate-200 p-3 text-sm">
            <p className="font-semibold">Dia {dataCurta(dia.data)} · {dia.numero}</p>
            <p className="text-slate-600">
              Fechado por {dia.fechadoPor ?? '—'}{dia.fechadoEmUtc ? ` em ${formatarDataHora(dia.fechadoEmUtc)}` : ''} · {dia.caixas} caixa(s)
              {dia.reaberturas ? ` · já reaberto ${dia.reaberturas} vez(es)` : ''}
            </p>
          </div>
          <div>
            <label htmlFor="motivoReabrir" className="rotulo">Motivo (obrigatório)</label>
            <textarea id="motivoReabrir" rows={2} className="campo py-2" maxLength={500} value={motivo} onChange={(e) => setMotivo(e.target.value)}
              placeholder="Ex.: o dia foi fechado a meio do turno, por engano" />
          </div>
          <button type="button" className="btn-perigo" disabled={!podeGravar || motivo.trim().length < 3} onClick={() => { setErro(null); setConfirmar(true) }}>
            <CalendarClock className="h-4 w-4" aria-hidden /> Reabrir o dia {dataCurta(dia.data)}
          </button>
        </>
      )}
      {confirmar && dia && (
        <Confirmacao titulo={`Reabrir o dia ${dataCurta(dia.data)}?`}
          mensagem={<>O fecho {dia.numero} fica guardado como fecho anterior e o dia volta a estar aberto. Fica registado que o reabriu, quando e porquê.</>}
          textoConfirmar="Reabrir o dia" perigo aProcessar={aReabrir} aoCancelar={() => setConfirmar(false)} aoConfirmar={() => void reabrir()} />
      )}
    </section>
  )
}
