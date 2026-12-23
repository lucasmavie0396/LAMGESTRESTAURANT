import { useMemo, useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { MetodoPagamento, Reserva } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { useMetodosSinal } from './metodosSinal'

type Metodo = { id: number | ''; referencia: string }

export function CamposMetodo({ rotulo, metodos, valor, aoMudar }: { rotulo: string; metodos: MetodoPagamento[] | null; valor: Metodo; aoMudar: (m: Metodo) => void }) {
  const escolhido = metodos?.find((m) => m.id === valor.id)
  return (
    <>
      <div>
        <label htmlFor="sMetodo" className="rotulo">{rotulo}</label>
        <select id="sMetodo" className="campo" value={valor.id} onChange={(e) => aoMudar({ ...valor, id: e.target.value ? Number(e.target.value) : '' })}>
          <option value="">Escolha o método</option>
          {metodos?.map((m) => <option key={m.id} value={m.id}>{m.nome}</option>)}
        </select>
      </div>
      {escolhido?.exigeReferencia ? (
        <div>
          <label htmlFor="sReferencia" className="rotulo">Referência da transacção</label>
          <input id="sReferencia" className="campo" maxLength={100} value={valor.referencia} onChange={(e) => aoMudar({ ...valor, referencia: e.target.value })} />
        </div>
      ) : <div className="hidden sm:block" />}
    </>
  )
}

/** Recebe um sinal numa reserva já registada (o primeiro ou mais um). */
export function DialogoReceberSinal({ reserva, aoFechar }: { reserva: Reserva; aoFechar: (actualizada?: Reserva, imprimir?: boolean) => void }) {
  const { podeGravar } = useLigacao()
  const metodos = useMetodosSinal()
  const falta = reserva.valorCombinado ? Math.max(0, reserva.valorCombinado - (reserva.sinalRecebido ?? 0)) : null
  const [valor, setValor] = useState('')
  const [metodo, setMetodo] = useState<Metodo>({ id: '', referencia: '' })
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  // Mudar os dados é outra operação; repetir a mesma leva a mesma chave.
  // eslint-disable-next-line react-hooks/exhaustive-deps -- a chave depende de os dados mudarem
  const chave = useMemo(() => novaChaveIdempotencia(), [valor, metodo])
  const receber = async (imprimir: boolean) => {
    if (!(Number(valor) > 0)) return setErro('Indique o valor do sinal.')
    if (metodo.id === '') return setErro('Escolha como foi pago o sinal.')
    setErro(null)
    setAGuardar(true)
    try {
      aoFechar(await api.post<Reserva>(`/api/reservas/${reserva.id}/sinais`,
        { valor: Number(valor), metodoPagamentoId: metodo.id, referencia: metodo.referencia.trim() || null, terminalId: lerTerminalLocal() }, { 'Idempotency-Key': chave }), imprimir)
    } catch (e) {
      setErro(mensagemErro(e))
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={`Receber sinal de ${reserva.nomeCliente}`} aoFechar={() => aoFechar()}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-secundario" disabled={aGuardar || !podeGravar} onClick={() => void receber(false)}>Receber</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar} onClick={() => void receber(true)}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Receber e imprimir recibo
        </button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erro && <div className="sm:col-span-2"><Alerta tipo="erro">{erro}</Alerta></div>}
        <p className="text-sm text-slate-600 sm:col-span-2">
          {falta === null ? `Já recebido: ${formatarMoeda(reserva.sinalRecebido ?? 0)}.` : `Já recebido: ${formatarMoeda(reserva.sinalRecebido ?? 0)}. Falta pagar ${formatarMoeda(falta)}.`}
        </p>
        <div className="sm:col-span-2">
          <label htmlFor="sValor" className="rotulo">Valor do sinal (MT)</label>
          <input id="sValor" type="number" inputMode="decimal" min={0} step="0.01" className="campo text-lg" autoFocus value={valor} onChange={(e) => setValor(e.target.value)} />
        </div>
        <CamposMetodo rotulo="Método do sinal" metodos={metodos} valor={metodo} aoMudar={setMetodo} />
      </div>
    </Modal>
  )
}

/** Sinal por usar numa reserva que se cancela ou conclui: devolver ao cliente ou ficar para a casa, sempre com motivo. */
export function DialogoAcertarSinal({ reserva, titulo, texto, aoConfirmar, aoFechar }: {
  reserva: Reserva
  titulo: string
  texto: string
  aoConfirmar: (motivo: string, sinal: Record<string, unknown>, chave: string) => Promise<void>
  aoFechar: () => void
}) {
  const { podeGravar } = useLigacao()
  const { tem } = useSessao()
  const metodos = useMetodosSinal()
  const [destino, setDestino] = useState<'Devolver' | 'Reter' | null>(null)
  const [motivo, setMotivo] = useState('')
  const [metodo, setMetodo] = useState<Metodo>({ id: '', referencia: '' })
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  // eslint-disable-next-line react-hooks/exhaustive-deps -- a chave depende de os dados mudarem
  const chave = useMemo(() => novaChaveIdempotencia(), [destino, motivo, metodo])
  const pode = tem('pagamentos.anular')
  const confirmar = async () => {
    if (!destino) return setErro('Escolha se o sinal é devolvido ou fica para a casa.')
    if (motivo.trim().length < 3) return setErro('Indique o motivo (pelo menos 3 caracteres).')
    if (destino === 'Devolver' && metodo.id === '') return setErro('Escolha como o sinal é devolvido.')
    setErro(null)
    setAGuardar(true)
    try {
      await aoConfirmar(motivo.trim(), { destino, motivo: motivo.trim(), terminalId: lerTerminalLocal(),
        metodoPagamentoId: destino === 'Devolver' ? metodo.id : null, referencia: destino === 'Devolver' ? metodo.referencia.trim() || null : null }, chave)
    } catch (e) {
      setErro(mensagemErro(e))
      setAGuardar(false)
    }
  }
  return (
    <Modal titulo={titulo} aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Voltar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !pode} onClick={() => void confirmar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {texto}
        </button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erro && <div className="sm:col-span-2"><Alerta tipo="erro">{erro}</Alerta></div>}
        {!pode && <div className="sm:col-span-2"><Alerta tipo="aviso">Só quem pode anular pagamentos devolve ou retém o sinal. Peça ao gerente.</Alerta></div>}
        <p className="text-sm sm:col-span-2">{`A reserva tem ${formatarMoeda(reserva.saldoSinal ?? 0)} de sinal por usar. O que se faz com ele?`}</p>
        <div className="grid grid-cols-2 gap-2 sm:col-span-2" role="group" aria-label="Destino do sinal">
          {([['Devolver', 'Devolver ao cliente'], ['Reter', 'Fica para a casa']] as const).map(([d, rotulo]) => (
            <button key={d} type="button" className={`${destino === d ? 'btn-primario' : 'btn-secundario'} min-h-12`} aria-pressed={destino === d} onClick={() => setDestino(d)}>{rotulo}</button>
          ))}
        </div>
        {destino === 'Devolver' && <CamposMetodo rotulo="Devolver por" metodos={metodos} valor={metodo} aoMudar={setMetodo} />}
        <p className="text-xs text-slate-500 sm:col-span-2">
          {destino === 'Reter' ? 'O dinheiro já está no caixa: só fica registado que não se devolve.' : 'O valor devolvido sai do seu caixa aberto.'}
        </p>
        <div className="sm:col-span-2">
          <label htmlFor="sMotivo" className="rotulo">Motivo (obrigatório)</label>
          <textarea id="sMotivo" rows={2} className="campo py-2" maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </div>
      </div>
    </Modal>
  )
}
