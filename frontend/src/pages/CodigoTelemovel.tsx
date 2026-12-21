import { useState } from 'react'
import { Copy, Loader2, Smartphone } from 'lucide-react'
import { api } from '../api/cliente'
import { Alerta, Etiqueta } from '../components/ui'
import { useAvisos } from '../contexts/AvisosContext'
import { useLigacao } from '../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../hooks/useDados'
import { formatarDataHora } from '../utils/formatar'

interface EstadoCodigo {
  activo: boolean
  desdeUtc: string | null
  codigosReserva: number
}

const URL = '/api/auth/codigo-telemovel'

/**
 * Código do telemóvel para entrar pelo acesso remoto (app de autenticação). Só se activa dentro do restaurante:
 * quem descobrir a palavra-passe não o consegue activar por fora.
 */
export function MeuCodigoTelemovel() {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const estado = useDados(() => api.get<EstadoCodigo>(URL), [])
  const [palavraPasse, setPalavraPasse] = useState('')
  const [novo, setNovo] = useState<{ segredo: string; svg: string } | null>(null)
  const [codigo, setCodigo] = useState('')
  const [reserva, setReserva] = useState<string[] | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [aProcessar, setAProcessar] = useState(false)
  const d = estado.dados

  const executar = async (accao: () => Promise<void>) => {
    setErro(null)
    setAProcessar(true)
    try {
      await accao()
      await estado.recarregar()
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAProcessar(false)
    }
  }

  const iniciar = () => executar(async () => {
    setNovo(await api.post(`${URL}/iniciar`, { palavraPasse }))
    setPalavraPasse(''); setCodigo(''); setReserva(null)
  })
  const confirmar = () => executar(async () => {
    setReserva((await api.post<{ codigos: string[] }>(`${URL}/confirmar`, { codigo })).codigos)
    setNovo(null); setCodigo('')
    avisos.sucesso('Código do telemóvel activo.')
  })
  const desactivar = () => executar(async () => {
    if (!window.confirm('Retirar o código do telemóvel? Fora do restaurante, a entrada fica só com a palavra-passe ou, se o restaurante exigir o código, deixa de ser possível.')) return
    await api.post(`${URL}/desactivar`, { palavraPasse })
    setPalavraPasse(''); setReserva(null)
    avisos.sucesso('Código do telemóvel retirado.')
  })

  return (
    <section className="cartao mx-auto w-full max-w-md space-y-4 p-6" aria-label="Código do telemóvel">
      <div>
        <h2 className="flex flex-wrap items-center gap-2 text-lg font-semibold">
          <Smartphone className="h-5 w-5 text-primaria-700" aria-hidden /> Código do telemóvel
          {d && <Etiqueta cor={d.activo ? 'verde' : 'cinza'}>{d.activo ? 'Activo' : 'Por activar'}</Etiqueta>}
        </h2>
        <p className="mt-1 text-sm text-slate-600">
          Para entrar de fora do restaurante com mais segurança: além da palavra-passe, pede um código que muda a cada 30 segundos na app de
          autenticação do seu telemóvel (Google Authenticator, Microsoft Authenticator ou outra). No restaurante entra como sempre.
        </p>
        {d?.activo && d.desdeUtc && (
          <p className="mt-1 text-sm text-slate-600">{`Activo desde ${formatarDataHora(d.desdeUtc)}. Códigos de reserva por usar: ${d.codigosReserva}.`}</p>
        )}
      </div>
      {(erro ?? estado.erro) && <Alerta tipo="erro">{erro ?? estado.erro}</Alerta>}

      {reserva && (
        <Alerta tipo="aviso" titulo="Guarde os códigos de reserva">
          <p>Servem para entrar se perder o telemóvel, cada um uma só vez. Não voltam a aparecer: escreva-os num papel e guarde-o fora do telemóvel.</p>
          <ul className="my-2 grid grid-cols-2 gap-1 font-mono text-base" aria-label="Códigos de reserva" translate="no">
            {reserva.map((c) => <li key={c}>{c}</li>)}
          </ul>
          <div className="flex flex-wrap gap-2">
            <button type="button" className="btn-secundario" onClick={() => void navigator.clipboard?.writeText(reserva.join('\n')).then(() => avisos.sucesso('Códigos copiados.'))}>
              <Copy className="h-4 w-4" aria-hidden /> Copiar
            </button>
            <button type="button" className="btn-primario" onClick={() => setReserva(null)}>Já guardei</button>
          </div>
        </Alerta>
      )}

      {novo ? (
        <form className="space-y-4" onSubmit={(e) => { e.preventDefault(); void confirmar() }}>
          <ol className="list-decimal space-y-1 pl-5 text-sm text-slate-600">
            <li>Abra a app de autenticação no telemóvel e escolha juntar uma conta por QR code.</li>
            <li>Aponte a câmara para este QR code.</li>
            <li>Escreva abaixo o código de 6 algarismos que a app mostra.</li>
          </ol>
          <img alt="QR code para a app de autenticação" className="mx-auto h-52 w-52 bg-white p-2" src={`data:image/svg+xml;utf8,${encodeURIComponent(novo.svg)}`} />
          <p className="text-center text-xs text-slate-500">
            Sem câmara? Escreva esta chave na app: <span className="block select-all break-all font-mono text-sm text-slate-700" translate="no">{novo.segredo.match(/.{1,4}/g)?.join(' ')}</span>
          </p>
          <div>
            <label htmlFor="codigoConfirmar" className="rotulo">Código que a app mostra</label>
            <input id="codigoConfirmar" inputMode="numeric" autoComplete="one-time-code" maxLength={6} className="campo tracking-widest" value={codigo}
              onChange={(e) => setCodigo(e.target.value.replace(/\D/g, ''))} />
          </div>
          <div className="flex justify-end gap-2">
            <button type="button" className="btn-secundario" onClick={() => { setNovo(null); setErro(null) }}>Cancelar</button>
            <button type="submit" className="btn-primario" disabled={aProcessar || !podeGravar || codigo.length !== 6}>
              {aProcessar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Activar código
            </button>
          </div>
        </form>
      ) : d && !reserva && (
        <form className="space-y-4" onSubmit={(e) => { e.preventDefault(); void iniciar() }}>
          <div>
            <label htmlFor="codigoPalavraPasse" className="rotulo">Confirme com a sua palavra-passe</label>
            <input id="codigoPalavraPasse" type="password" autoComplete="current-password" className="campo" value={palavraPasse} onChange={(e) => setPalavraPasse(e.target.value)} />
          </div>
          <div className="flex flex-wrap justify-end gap-2">
            {d.activo && (
              <button type="button" className="btn-secundario text-red-700" disabled={aProcessar || !podeGravar || !palavraPasse} onClick={() => void desactivar()}>
                Retirar código
              </button>
            )}
            <button type="submit" className="btn-primario" disabled={aProcessar || !podeGravar || !palavraPasse}>
              {aProcessar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {d.activo ? 'Mudar de telemóvel' : 'Mostrar QR code'}
            </button>
          </div>
        </form>
      )}
    </section>
  )
}
