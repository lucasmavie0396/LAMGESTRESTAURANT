import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { CalendarDays, ChevronLeft, ChevronRight, Pencil, Phone, Plus, Printer, Users } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { DialogoImprimir } from '../../components/DialogoImprimir'
import { Alerta, Carregando, Etiqueta, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { EstadoReserva, Mesa, Reserva } from '../../types/api'
import { dataCurta, hojeIso, horaLocal, somarDias, utcParaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { DialogoMotivo } from '../pos/Dialogos'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista } from '../../utils/exportarLista'
import { COLUNAS_RESERVAS } from '../../utils/colunasListas'
import { EscolhaVistaMesas } from '../mesas/PlantaMesas'
import { usePlantas } from '../../hooks/usePlantas'
import { guardarVistaMesas, lerVistaMesas, type VistaMesas } from '../../utils/planta'
import { FormReserva } from './FormReserva'
import { PlantaReservas } from './PlantaReservas'
import { imprimirReciboReserva, localReserva } from './reciboReserva'
import { DialogoAcertarSinal, DialogoReceberSinal } from './SinalReserva'

const COR: Record<EstadoReserva, 'amarelo' | 'azul' | 'verde' | 'cinza' | 'vermelho'> = {
  Pendente: 'amarelo', Confirmada: 'azul', Chegada: 'verde', Concluida: 'cinza', Cancelada: 'vermelho',
}
const NOME: Record<EstadoReserva, string> = { Pendente: 'Pendente', Confirmada: 'Confirmada', Chegada: 'Chegou', Concluida: 'Concluída', Cancelada: 'Cancelada' }
const ACCOES: Partial<Record<EstadoReserva, { estado: EstadoReserva; texto: string }[]>> = {
  Pendente: [{ estado: 'Confirmada', texto: 'Confirmar' }, { estado: 'Chegada', texto: 'Chegou' }],
  Confirmada: [{ estado: 'Chegada', texto: 'Chegou' }],
  Chegada: [{ estado: 'Concluida', texto: 'Concluir' }],
}

/** Dias da agenda impressa para a sala e a cozinha (o dia escolhido e os seguintes). */
const DIAS_AGENDA = 7

/** «até 21:00», com a data quando acaba noutro dia. */
function ateQuando(r: Reserva) {
  const fim = new Date(new Date(r.inicioUtc).getTime() + r.duracaoMinutos * 60_000).toISOString()
  const dia = utcParaLocal(fim).data
  return dia === utcParaLocal(r.inicioUtc).data ? `até ${horaLocal(fim)}` : `até ${dataCurta(dia)} ${horaLocal(fim)}`
}

export function PaginaReservas() {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const navegar = useNavigate()
  const [dia, setDia] = useState(hojeIso)
  const [mostrarCanceladas, setMostrarCanceladas] = useState(false)
  const [editar, setEditar] = useState<Reserva | 'nova' | { mesa: Mesa; hora: string } | null>(null)
  const [cancelar, setCancelar] = useState<Reserva | null>(null)
  const [receber, setReceber] = useState<Reserva | null>(null)
  /** Reserva com sinal por usar a cancelar, a concluir ou já fechada (estado null: só acertar o sinal). */
  const [acertar, setAcertar] = useState<{ reserva: Reserva; estado: EstadoReserva | null } | null>(null)
  const [agenda, setAgenda] = useState(false)
  const lista = useDados(() => api.get<Reserva[]>('/api/reservas' + query({ desde: dia, ate: dia })), [dia])
  // Os lugares do salão ou spa não se reservam como mesas: têm a agenda de marcações.
  const mesas = useDados(async () => (await api.get<Mesa[]>('/api/mesas')).filter((m) => m.zonaTipo !== 'Servicos'), [])
  // Lista das reservas ou também a planta da sala à hora escolhida (só com mesas desenhadas); a escolha fica no aparelho.
  const [vista, setVista] = useState<VistaMesas>(lerVistaMesas)
  const temPlanta = !!mesas.dados?.some((m) => m.activo && m.plantaX != null)
  const plantas = usePlantas(temPlanta && vista === 'planta')

  const confirmarAcerto = async (motivo: string, sinal: Record<string, unknown>, chave: string) => {
    const { reserva: r, estado } = acertar!
    if (estado) await api.post(`/api/reservas/${r.id}/estado`, { estado, motivo: estado === 'Cancelada' ? motivo : null, rowVersion: r.rowVersion, sinal })
    else await api.post(`/api/reservas/${r.id}/sinais/acerto`, sinal, { 'Idempotency-Key': chave })
    avisos.sucesso(estado ? `Reserva de ${r.nomeCliente}: ${NOME[estado].toLowerCase()}.` : 'Sinal acertado.')
    setAcertar(null)
    await lista.recarregar()
  }

  const mudarEstado = async (r: Reserva, estado: EstadoReserva, motivo: string | null = null) => {
    if (estado === 'Concluida' && (r.saldoSinal ?? 0) > 0) return setAcertar({ reserva: r, estado })
    try {
      await api.post(`/api/reservas/${r.id}/estado`, { estado, motivo, rowVersion: r.rowVersion })
      avisos.sucesso(`Reserva de ${r.nomeCliente}: ${NOME[estado].toLowerCase()}.`)
      await lista.recarregar()
      if (estado === 'Chegada' && r.mesaId && tem('pos.usar')) navegar(`/pos?mesa=${r.mesaId}`)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const reservas = (lista.dados ?? []).filter((r) => mostrarCanceladas || r.estado !== 'Cancelada')
  const pessoas = reservas.filter((r) => r.estado !== 'Cancelada').reduce((s, r) => s + r.numeroPessoas, 0)

  return (
    <div className="mx-auto max-w-5xl space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">Reservas</h1>
        <div className="flex flex-wrap gap-2">
          <ExportarLista desactivado={!lista.dados} obter={async () => montarLista(`reservas_${dia}`, 'Reservas', [`Dia ${dia}`], COLUNAS_RESERVAS, lista.dados ?? [])} />
          <button type="button" className="btn-secundario" onClick={() => setAgenda(true)}><CalendarDays className="h-4 w-4" aria-hidden /> Imprimir agenda</button>
          <button type="button" className="btn-primario" onClick={() => setEditar('nova')} disabled={!podeGravar}><Plus className="h-4 w-4" aria-hidden /> Nova reserva</button>
        </div>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <button type="button" className="btn-icone" aria-label="Dia anterior" onClick={() => setDia((d) => somarDias(d, -1))}><ChevronLeft className="h-5 w-5" /></button>
        <input type="date" className="campo w-44" value={dia} onChange={(e) => e.target.value && setDia(e.target.value)} aria-label="Dia" />
        <button type="button" className="btn-icone" aria-label="Dia seguinte" onClick={() => setDia((d) => somarDias(d, 1))}><ChevronRight className="h-5 w-5" /></button>
        {dia !== hojeIso() && <button type="button" className="btn-secundario min-h-9 px-3" onClick={() => setDia(hojeIso())}>Hoje</button>}
        <span className="text-sm text-slate-600">{reservas.length} reservas · {pessoas} pessoas</span>
        <label className="ml-auto flex items-center gap-2 text-sm"><input type="checkbox" className="h-4 w-4" checked={mostrarCanceladas} onChange={(e) => setMostrarCanceladas(e.target.checked)} /> Mostrar canceladas</label>
      </div>
      {temPlanta && <EscolhaVistaMesas vista={vista} aoMudar={(v) => { setVista(v); guardarVistaMesas(v) }} />}
      {temPlanta && vista === 'planta' && lista.dados && mesas.dados && (
        <PlantaReservas dia={dia} mesas={mesas.dados} plantas={plantas} reservas={lista.dados} aoReservar={(mesa, hora) => setEditar({ mesa, hora })} />
      )}
      {lista.erro && <Alerta tipo="erro">{lista.erro}</Alerta>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados && reservas.length === 0 && <Vazio texto={`Sem reservas para ${dataCurta(dia)}.`} />}
      <ul className="space-y-2">
        {reservas.map((r) => (
          <li key={r.id} className={`cartao flex flex-wrap items-center gap-4 p-4 ${r.estado === 'Cancelada' ? 'opacity-60' : ''}`}>
            <div className="w-20 text-center">
              <p className="text-xl font-bold tabular-nums">{horaLocal(r.inicioUtc)}</p>
              <p className="text-xs text-slate-500">{ateQuando(r)}</p>
            </div>
            <div className="min-w-48 flex-1">
              <p className="font-semibold">{r.nomeCliente}{r.evento && <span className="font-normal text-slate-600"> · {r.evento}</span>}</p>
              <p className="flex flex-wrap items-center gap-3 text-sm text-slate-600">
                <span className="flex items-center gap-1"><Users className="h-3.5 w-3.5" aria-hidden />{r.numeroPessoas}</span>
                {r.telefone && <span className="flex items-center gap-1"><Phone className="h-3.5 w-3.5" aria-hidden />{r.telefone}</span>}
                <span className={r.ambito && r.ambito !== 'Mesa' ? 'font-semibold text-primaria-700' : ''}>{localReserva(r)}</span>
              </p>
              {(!!r.valorCombinado || !!r.sinalRecebido) && (
                <p className="flex flex-wrap gap-3 text-sm text-slate-600">
                  {!!r.valorCombinado && <span>{`Combinado ${formatarMoeda(r.valorCombinado)}`}</span>}
                  {!!r.sinalRecebido && <span className="font-medium text-green-800">{`Sinal ${formatarMoeda(r.sinalRecebido)}`}</span>}
                  {(r.saldoSinal ?? 0) > 0 && <span>{`por usar ${formatarMoeda(r.saldoSinal!)}`}</span>}
                </p>
              )}
              {r.observacoes && <p className="text-sm italic text-slate-500">{r.observacoes}</p>}
              {r.motivoCancelamento && <p className="text-sm text-red-700">Cancelada: {r.motivoCancelamento}</p>}
            </div>
            <Etiqueta cor={COR[r.estado]}>{NOME[r.estado]}</Etiqueta>
            <div className="flex flex-wrap gap-2">
              {ACCOES[r.estado]?.map((a) => (
                <button key={a.estado} type="button" className="btn-primario min-h-10" disabled={!podeGravar} onClick={() => void mudarEstado(r, a.estado)}>{a.texto}</button>
              ))}
              {(r.estado === 'Pendente' || r.estado === 'Confirmada' || r.estado === 'Chegada') && (
                <button type="button" className="btn-secundario min-h-10" disabled={!podeGravar} onClick={() => setReceber(r)}>Receber sinal</button>
              )}
              {(r.estado === 'Concluida' || r.estado === 'Cancelada') && (r.saldoSinal ?? 0) > 0 && (
                <button type="button" className="btn-secundario min-h-10" disabled={!podeGravar} onClick={() => setAcertar({ reserva: r, estado: null })}>Acertar sinal</button>
              )}
              <button type="button" className="btn-icone" title="Imprimir recibo" aria-label={`Imprimir recibo da reserva de ${r.nomeCliente}`} onClick={() => void imprimirReciboReserva(r.id, avisos.erro)}><Printer className="h-4 w-4" /></button>
              {(r.estado === 'Pendente' || r.estado === 'Confirmada') && (
                <>
                  <button type="button" className="btn-icone" aria-label={`Editar reserva de ${r.nomeCliente}`} disabled={!podeGravar} onClick={() => setEditar(r)}><Pencil className="h-4 w-4" /></button>
                  <button type="button" className="btn-secundario min-h-10 text-red-700" disabled={!podeGravar} 
                    onClick={() => ((r.saldoSinal ?? 0) > 0 ? setAcertar({ reserva: r, estado: 'Cancelada' }) : setCancelar(r))}>Cancelar</button>
                </>
              )}
            </div>
          </li>
        ))}
      </ul>
      {editar && mesas.dados && (
        <FormReserva reserva={editar === 'nova' || 'mesa' in editar ? undefined : editar} diaInicial={dia} mesas={mesas.dados}
          escolha={editar !== 'nova' && 'mesa' in editar ? editar : undefined}
          aoFechar={(ok) => { setEditar(null); if (ok) void lista.recarregar() }} />
      )}
      {cancelar && (
        <DialogoMotivo titulo={`Cancelar reserva de ${cancelar.nomeCliente}`} texto="Cancelar reserva" descricao="O espaço fica livre para outras reservas nesse horário."
          aoFechar={() => setCancelar(null)} aoConfirmar={async (motivo) => { await mudarEstado(cancelar, 'Cancelada', motivo); setCancelar(null) }} />
      )}
      {receber && (
        <DialogoReceberSinal reserva={receber} aoFechar={(actualizada, imprimir) => {
          setReceber(null)
          if (!actualizada) return
          avisos.sucesso('Sinal recebido.')
          if (imprimir) void imprimirReciboReserva(actualizada.id, avisos.erro)
          void lista.recarregar()
        }} />
      )}
      {acertar && (
        <DialogoAcertarSinal reserva={acertar.reserva} aoFechar={() => setAcertar(null)} aoConfirmar={confirmarAcerto}
          titulo={acertar.estado === 'Cancelada' ? `Cancelar reserva de ${acertar.reserva.nomeCliente}` : `Sinal da reserva de ${acertar.reserva.nomeCliente}`}
          texto={acertar.estado === 'Cancelada' ? 'Cancelar reserva' : acertar.estado === 'Concluida' ? 'Concluir reserva' : 'Acertar sinal'} />
      )}
      {agenda && <DialogoImprimir tipos={['AgendaReservas']} desde={dia} ate={somarDias(dia, DIAS_AGENDA - 1)} aoFechar={() => setAgenda(false)} />}
    </div>
  )
}
