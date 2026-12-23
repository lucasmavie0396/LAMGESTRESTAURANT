import { useRef, useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { AmbitoReserva, Mesa, Reserva } from '../../types/api'
import { hojeIso, localParaUtc, utcParaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { zonasDasMesas } from '../../utils/planta'
import { imprimirReciboReserva } from './reciboReserva'
import { useMetodosSinal } from './metodosSinal'
import { CamposMetodo } from './SinalReserva'

const AMBITOS: { ambito: AmbitoReserva; titulo: string; aviso: string }[] = [
  { ambito: 'Mesa', titulo: 'Mesa', aviso: 'Só aparecem mesas com lugares suficientes. Conflitos de horário são verificados ao guardar.' },
  { ambito: 'Zona', titulo: 'Zona', aviso: 'Nesse horário não se reserva nenhuma mesa desta zona e, no POS, abrir uma delas pede confirmação.' },
  { ambito: 'Estabelecimento', titulo: 'Todo o estabelecimento', aviso: 'Nesse horário não se aceitam outras reservas nem marcações e, no POS, abrir qualquer mesa pede confirmação.' },
]
const utc = (d: { data: string; hora: string }) => localParaUtc(d.data, d.hora)
const maisMinutos = (d: { data: string; hora: string }, minutos: number) => utcParaLocal(new Date(new Date(utc(d)).getTime() + minutos * 60_000).toISOString())
const minutosEntre = (a: { data: string; hora: string }, b: { data: string; hora: string }) => Math.round((new Date(utc(b)).getTime() - new Date(utc(a)).getTime()) / 60_000)

/** Reserva de uma mesa, de uma zona ou de todo o estabelecimento; ao registar, também recebe o sinal. */
export function FormReserva({ reserva, diaInicial, mesas, escolha, aoFechar }: {
  reserva?: Reserva
  diaInicial: string
  mesas: Mesa[]
  /** Nova reserva a partir da planta: mesa e hora já escolhidas. */
  escolha?: { mesa: Mesa; hora: string }
  aoFechar: (ok?: boolean) => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [ambito, setAmbito] = useState<AmbitoReserva>(reserva?.ambito ?? 'Mesa')
  const [nome, setNome] = useState(reserva?.nomeCliente ?? '')
  const [telefone, setTelefone] = useState(reserva?.telefone ?? '')
  const [evento, setEvento] = useState(reserva?.evento ?? '')
  const [inicio, setInicio] = useState(() => (reserva ? utcParaLocal(reserva.inicioUtc) : { data: diaInicial, hora: escolha?.hora ?? '19:00' }))
  const [fim, setFim] = useState(() => maisMinutos(inicio, reserva?.duracaoMinutos ?? 120))
  const [pessoas, setPessoas] = useState(String(reserva?.numeroPessoas ?? Math.min(2, escolha?.mesa.capacidade ?? 2)))
  const [mesaId, setMesaId] = useState<number | ''>(reserva?.mesaId ?? escolha?.mesa.id ?? '')
  const [zonaId, setZonaId] = useState<number | ''>(reserva?.zonaId ?? '')
  const [combinado, setCombinado] = useState(reserva?.valorCombinado ? String(reserva.valorCombinado) : '')
  const [sinal, setSinal] = useState('')
  const [metodo, setMetodo] = useState<{ id: number | ''; referencia: string }>({ id: '', referencia: '' })
  const [observacoes, setObservacoes] = useState(reserva?.observacoes ?? '')
  const [confirmarLotacao, setConfirmarLotacao] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const metodos = useMetodosSinal()
  // A mesma reserva repetida (resposta perdida) leva a mesma chave: o servidor não recebe o sinal duas vezes.
  const tentativa = useRef({ corpo: '', chave: '' })

  const n = Number(pessoas) || 0
  const activas = mesas.filter((m) => m.activo)
  const zonas = zonasDasMesas(activas).map((z) => ({ ...z, lugares: z.mesas.reduce((s, m) => s + m.capacidade, 0) }))
  const mesasAdequadas = activas.filter((m) => m.estado !== 'Indisponivel' && m.capacidade >= n)
  const lugares = ambito === 'Zona' ? zonas.find((z) => z.id === zonaId)?.lugares : ambito === 'Estabelecimento' ? zonas.reduce((s, z) => s + z.lugares, 0) : undefined
  const excede = lugares !== undefined && n > lugares
  const valorSinal = Number(sinal) || 0
  const valorCombinado = Number(combinado) || 0

  /** Mudar o início leva o fim atrás (a duração mantém-se). */
  const mudarInicio = (novo: { data: string; hora: string }) => {
    if (!novo.data || !novo.hora) return
    const duracao = minutosEntre(inicio, fim)
    setInicio(novo)
    if (duracao > 0) setFim(maisMinutos(novo, duracao))
  }

  const guardar = async (imprimir: boolean) => {
    const duracaoMinutos = minutosEntre(inicio, fim)
    if (ambito === 'Zona' && zonaId === '') return setErro('Escolha a zona a reservar.')
    if (!nome.trim()) return setErro('Indique o nome do cliente.')
    if (n < 1) return setErro('Indique o número de pessoas.')
    if (duracaoMinutos < 15) return setErro('O fim tem de ser pelo menos 15 minutos depois do início.')
    if (excede && !confirmarLotacao) return setErro('Há mais pessoas do que lugares: confirme em baixo ou escolha outro espaço.')
    if (valorSinal > 0 && valorCombinado > 0 && valorSinal > valorCombinado) return setErro('O sinal não pode passar o valor combinado.')
    if (valorSinal > 0 && metodo.id === '') return setErro('Escolha como foi pago o sinal.')
    setErro(null)
    setAGuardar(true)
    const corpo = {
      clienteId: reserva?.clienteId ?? null, nomeCliente: nome.trim(), telefone: telefone.trim() || null, inicioUtc: utc(inicio), duracaoMinutos, numeroPessoas: n,
      mesaId: ambito === 'Mesa' && mesaId !== '' ? mesaId : null, observacoes: observacoes.trim() || null, rowVersion: reserva?.rowVersion ?? null,
      ambito, zonaId: ambito === 'Zona' ? zonaId : null, evento: evento.trim() || null, valorCombinado: valorCombinado > 0 ? valorCombinado : null, confirmarLotacao,
      sinal: !reserva && valorSinal > 0
        ? { valor: valorSinal, metodoPagamentoId: metodo.id, referencia: metodo.referencia.trim() || null, terminalId: lerTerminalLocal() } : null,
    }
    const texto = JSON.stringify(corpo)
    if (tentativa.current.corpo !== texto) tentativa.current = { corpo: texto, chave: novaChaveIdempotencia() }
    try {
      const guardada = reserva ? await api.put<Reserva>(`/api/reservas/${reserva.id}`, corpo)
        : await api.post<Reserva>('/api/reservas', corpo, { 'Idempotency-Key': tentativa.current.chave })
      avisos.sucesso(reserva ? 'Reserva actualizada.' : 'Reserva registada.')
      if (imprimir) void imprimirReciboReserva(guardada.id, avisos.erro)
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={reserva ? 'Editar reserva' : 'Nova reserva'} aoFechar={() => aoFechar()} largura="max-w-2xl"
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-secundario" onClick={() => void guardar(true)} disabled={aGuardar || !podeGravar}>Guardar e imprimir recibo</button>
        <button type="button" className="btn-primario" onClick={() => void guardar(false)} disabled={aGuardar || !podeGravar}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erro && <div className="sm:col-span-2"><Alerta tipo="erro">{erro}</Alerta></div>}
        <div className="sm:col-span-2" role="group" aria-label="O que se reserva">
          <p className="rotulo">O que se reserva</p>
          <div className="grid grid-cols-3 gap-2">
            {AMBITOS.map((a) => (
              <button key={a.ambito} type="button" className={`${ambito === a.ambito ? 'btn-primario' : 'btn-secundario'} min-h-12`} aria-pressed={ambito === a.ambito}
                onClick={() => { setAmbito(a.ambito); setConfirmarLotacao(false) }}>{a.titulo}</button>
            ))}
          </div>
        </div>
        {ambito === 'Mesa' && (
          <div className="sm:col-span-2">
            <label htmlFor="rMesa" className="rotulo">Mesa (opcional)</label>
            <select id="rMesa" className="campo" value={mesaId} onChange={(e) => setMesaId(e.target.value ? Number(e.target.value) : '')}>
              <option value="">Sem mesa atribuída</option>
              {mesasAdequadas.map((m) => <option key={m.id} value={m.id}>Mesa {m.nome} · {m.zonaNome} · {m.capacidade} lugares</option>)}
            </select>
          </div>
        )}
        {ambito === 'Zona' && (
          <div className="sm:col-span-2">
            <label htmlFor="rZona" className="rotulo">Zona a reservar</label>
            <select id="rZona" className="campo" value={zonaId} onChange={(e) => { setZonaId(e.target.value ? Number(e.target.value) : ''); setConfirmarLotacao(false) }}>
              <option value="">Escolha a zona</option>
              {zonas.map((z) => <option key={z.id} value={z.id}>{z.mesas.length === 1 ? `${z.nome} · 1 mesa · ${z.lugares} lugares` : `${z.nome} · ${z.mesas.length} mesas · ${z.lugares} lugares`}</option>)}
            </select>
          </div>
        )}
        <p className="-mt-2 text-xs text-slate-500 sm:col-span-2">{AMBITOS.find((a) => a.ambito === ambito)!.aviso}</p>
        <div><label htmlFor="rNome" className="rotulo">Nome do cliente</label><input id="rNome" className="campo" maxLength={200} value={nome} onChange={(e) => setNome(e.target.value)} /></div>
        <div><label htmlFor="rTel" className="rotulo">Telefone</label><input id="rTel" type="tel" className="campo" maxLength={20} value={telefone} onChange={(e) => setTelefone(e.target.value)} /></div>
        <div><label htmlFor="rEvento" className="rotulo">Evento (opcional)</label><input id="rEvento" className="campo" maxLength={200} placeholder="Ex.: aniversário, casamento" value={evento} onChange={(e) => setEvento(e.target.value)} /></div>
        <div><label htmlFor="rPessoas" className="rotulo">Pessoas</label><input id="rPessoas" type="number" min={1} max={5000} className="campo" value={pessoas} onChange={(e) => { setPessoas(e.target.value); setConfirmarLotacao(false) }} /></div>
        {excede && (
          <div className="sm:col-span-2">
            <Alerta tipo="aviso">
              {`Há ${lugares} lugares sentados para ${n} pessoas.`}
              <label className="mt-1 flex items-center gap-2 font-medium">
                <input type="checkbox" className="h-4 w-4" checked={confirmarLotacao} onChange={(e) => setConfirmarLotacao(e.target.checked)} /> Reservar mesmo assim
              </label>
            </Alerta>
          </div>
        )}
        {([['Início', 'rInicio', inicio, mudarInicio], ['Fim', 'rFim', fim, setFim]] as const).map(([rotulo, id, valor, mudar]) => (
          <div key={id}>
            <label htmlFor={id} className="rotulo">{rotulo}</label>
            <div className="flex gap-2">
              <input id={id} type="date" className="campo min-w-0 flex-1" min={id === 'rFim' ? inicio.data : hojeIso()} value={valor.data}
                onChange={(e) => e.target.value && mudar({ ...valor, data: e.target.value })} />
              <input type="time" className="campo w-28" aria-label={id === 'rFim' ? 'Hora do fim' : 'Hora do início'} value={valor.hora}
                onChange={(e) => e.target.value && mudar({ ...valor, hora: e.target.value })} />
            </div>
          </div>
        ))}
        <div>
          <label htmlFor="rCombinado" className="rotulo">Valor combinado (MT, opcional)</label>
          <input id="rCombinado" type="number" inputMode="decimal" min={0} step="0.01" className="campo" value={combinado} onChange={(e) => setCombinado(e.target.value)} />
        </div>
        {!reserva && (
          <div>
            <label htmlFor="rSinal" className="rotulo">Sinal recebido agora (MT, opcional)</label>
            <input id="rSinal" type="number" inputMode="decimal" min={0} step="0.01" className="campo" value={sinal} onChange={(e) => setSinal(e.target.value)} />
          </div>
        )}
        {!reserva && valorSinal > 0 && (
          <>
            <CamposMetodo rotulo="Método do sinal" metodos={metodos} valor={metodo} aoMudar={setMetodo} />
            <p className="-mt-2 text-xs text-slate-500 sm:col-span-2">
              O sinal entra no seu caixa aberto e desconta-se na conta quando o cliente vier.
              {valorCombinado >= valorSinal && valorCombinado > 0 && <strong className="ml-1">{`Falta pagar ${formatarMoeda(valorCombinado - valorSinal)}.`}</strong>}
            </p>
          </>
        )}
        <div className="sm:col-span-2"><label htmlFor="rObs" className="rotulo">Observações</label><textarea id="rObs" rows={2} className="campo py-2" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} /></div>
      </div>
    </Modal>
  )
}
