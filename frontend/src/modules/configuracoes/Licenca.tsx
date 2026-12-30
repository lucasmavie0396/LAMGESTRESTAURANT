import { useRef, useState } from 'react'
import { BadgeCheck, FileUp, FileX2, KeyRound, Loader2, RefreshCw, ShieldAlert } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { EstadoLicenca, LicencaDto, VerificacaoRemotaDto } from '../../types/api'
import { formatarDataHora } from '../../utils/formatar'
import { MODULOS_LICENCA } from '../../utils/permissoes'
import { DesbloquearRelogioInstalacao } from './DesbloquearRelogioInstalacao'
import { TrocarLicenca } from './TrocarLicenca'

const ROTULO: Record<EstadoLicenca, { texto: string; cor: 'verde' | 'amarelo' | 'vermelho' | 'cinza' }> = {
  Valida: { texto: 'Válida', cor: 'verde' },
  AExpirar: { texto: 'A expirar', cor: 'amarelo' },
  Tolerancia: { texto: 'Expirada — em tolerância', cor: 'vermelho' },
  Expirada: { texto: 'Expirada — bloqueada', cor: 'vermelho' },
  Inexistente: { texto: 'Sem licença', cor: 'vermelho' },
  Invalida: { texto: 'Inválida', cor: 'vermelho' },
  Suspensa: { texto: 'Suspensa pela LAM Company', cor: 'vermelho' },
}

const data = (iso: string) => new Intl.DateTimeFormat('pt-MZ', { timeZone: 'UTC' }).format(new Date(`${iso}T00:00:00Z`))

/**
 * Bloqueio «relógio atrasado» (o relógio do servidor esteve adiantado e foi acertado): mostra o pedido a dar à LAM Company e
 * recebe o código de desbloqueio, que só vale para esse pedido. No computador do servidor também aceita o código de instalação.
 */
export function DesbloquearRelogio({ pedido, noServidor, aoDesbloquear }: { pedido: string; noServidor: boolean; aoDesbloquear: () => void }) {
  const { estado: ligacao } = useLigacao()
  const avisos = useAvisos()
  const [codigo, setCodigo] = useState('')
  const [aEnviar, setAEnviar] = useState(false)
  const [comInstalacao, setComInstalacao] = useState(false)

  const desbloquear = async () => {
    setAEnviar(true)
    try {
      await api.post('/api/licenca/desbloquear-relogio', { codigo })
      avisos.sucesso('Relógio desbloqueado: o sistema voltou ao normal.')
      setCodigo('')
      aoDesbloquear()
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível desbloquear.'))
    } finally {
      setAEnviar(false)
    }
  }

  return (
    <section className="cartao space-y-3 border-l-4 border-l-red-600 p-4" aria-label="Desbloquear relógio">
      <h2 className="font-semibold">Desbloquear relógio</h2>
      <ol className="list-decimal space-y-1 pl-5 text-sm text-slate-700">
        <li>Confirme que a data e a hora do Windows deste servidor estão certas.</li>
        <li>Envie à LAM Company o pedido abaixo e diga o que aconteceu (ex.: «o relógio esteve adiantado por engano»).</li>
        <li>Cole aqui o código de desbloqueio que receber (começa por «LAMGESTR1.»).</li>
      </ol>
      <p className="text-sm">Pedido: <span className="font-mono text-base font-semibold" translate="no">{pedido}</span></p>
      <textarea className="campo min-h-20 py-2 font-mono text-xs" value={codigo} onChange={(e) => setCodigo(e.target.value)}
        placeholder="LAMGESTR1.…" aria-label="Código de desbloqueio" spellCheck={false} />
      <div className="flex flex-wrap gap-2">
        <button type="button" className="btn-primario" disabled={aEnviar || ligacao !== 'ligado' || !codigo.trim()} onClick={() => void desbloquear()}>
          {aEnviar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Desbloquear
        </button>
        {noServidor && (
          <button type="button" className="btn-secundario" disabled={ligacao !== 'ligado'} onClick={() => setComInstalacao(true)}>
            <KeyRound className="h-4 w-4" aria-hidden /> Usar o código de instalação…
          </button>
        )}
      </div>
      {!noServidor && <p className="text-sm text-slate-500">Com o código de instalação, só no computador do servidor.</p>}
      {comInstalacao && <DesbloquearRelogioInstalacao aoFechar={() => setComInstalacao(false)} aoDesbloquear={aoDesbloquear} />}
    </section>
  )
}

/**
 * Licença do sistema: estado, activação de uma licença nova ou renovada (texto ou ficheiro .lic emitido pela LAM company)
 * e histórico. Activar funciona mesmo com o sistema bloqueado pela licença. No computador do servidor, a licença também se pode retirar ou
 * trocar com o código de instalação.
 */
export function Licenca() {
  const { estado: ligacao, licenca, actualizarLicenca } = useLigacao()
  const avisos = useAvisos()
  const historico = useDados(() => api.get<LicencaDto[]>('/api/licenca/historico'), [])
  const [texto, setTexto] = useState('')
  const [aActivar, setAActivar] = useState(false)
  const [aVerificar, setAVerificar] = useState(false)
  const ficheiro = useRef<HTMLInputElement>(null)
  // O código de instalação só se escreve no computador do servidor.
  const servidor = useDados(() => api.get<{ disponivel: boolean }>('/api/auth/recuperar'), [])
  const [aTrocar, setATrocar] = useState<{ repor?: LicencaDto } | null>(null)
  const noServidor = servidor.dados?.disponivel === true

  const activar = async () => {
    setAActivar(true)
    try {
      await api.post('/api/licenca/activar', { texto })
      avisos.sucesso('Licença activada.')
      setTexto('')
      actualizarLicenca()
      await historico.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível activar a licença.'))
    } finally {
      setAActivar(false)
    }
  }

  /** Consulta já pela internet se a LAM Company suspendeu ou reactivou a licença (normalmente de hora a hora). */
  const verificar = async () => {
    setAVerificar(true)
    try {
      const r = await api.post<VerificacaoRemotaDto>('/api/licenca/verificar', {})
      if (r.consultado && !r.estado.bloqueada) avisos.sucesso(r.mensagem)
      else avisos.erro(r.mensagem)
      actualizarLicenca()
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível verificar a licença.'))
    } finally {
      setAVerificar(false)
    }
  }

  const lerFicheiro = async (f: File | undefined) => {
    if (!f) return
    if (f.size > 10_000) return avisos.erro('O ficheiro não parece uma licença LAMGest.')
    setTexto((await f.text()).trim())
  }

  return (
    <div className="space-y-4">
      <section className="cartao p-4">
        <h2 className="mb-3 font-semibold">Licença actual</h2>
        {!licenca ? <Carregando /> : (
          <div className="flex flex-wrap items-start gap-4">
            {licenca.bloqueada || licenca.estado === 'Tolerancia'
              ? <ShieldAlert className="h-10 w-10 text-red-600" aria-hidden />
              : <BadgeCheck className={`h-10 w-10 ${licenca.estado === 'Valida' ? 'text-green-600' : 'text-amber-500'}`} aria-hidden />}
            <div className="min-w-0 flex-1 space-y-1">
              <p className="flex flex-wrap items-center gap-2 text-lg font-semibold">
                {licenca.nomeComercial ?? 'Sem licença'} <Etiqueta cor={ROTULO[licenca.estado].cor}>{ROTULO[licenca.estado].texto}</Etiqueta>
              </p>
              {licenca.nuit && <p className="text-sm text-slate-600">NUIT {licenca.nuit}{licenca.validaAte && ` · válida até ${data(licenca.validaAte)}`}
                {licenca.diasRestantes !== null && licenca.diasRestantes >= 0 && ` (${licenca.diasRestantes} dias)`}</p>}
              <p className="text-sm">{licenca.mensagem}</p>
              {licenca.nuit && (
                <p className="text-sm text-slate-600" data-testid="modulos-licenca">
                  {licenca.modulosExcluidos?.length
                    ? <>Módulos incluídos: todos, excepto <strong>{MODULOS_LICENCA.filter((m) => licenca.modulosExcluidos?.includes(m.codigo)).map((m) => m.nome).join(', ')}</strong> (não aparecem nos menus; peça-os à LAM Company).</>
                    : 'Módulos incluídos: todos.'}
                </p>
              )}
              {licenca.nuit && (
                <div className="flex flex-wrap items-center gap-2 pt-1 text-sm text-slate-600">
                  <span>
                    {licenca.verificacaoRemota
                      ? `Verificação pela internet: ${licenca.verificadaEmUtc ? `a última às ${formatarDataHora(licenca.verificadaEmUtc)}` : 'ainda sem resposta'} (de hora a hora).`
                      : 'Esta licença não tem verificação pela internet.'}
                  </span>
                  {licenca.verificacaoRemota && (
                    <button type="button" className="btn-secundario" disabled={aVerificar || ligacao !== 'ligado'} onClick={() => void verificar()}>
                      {aVerificar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <RefreshCw className="h-4 w-4" aria-hidden />} Verificar agora
                    </button>
                  )}
                </div>
              )}
              {licenca.nuit && servidor.dados && !noServidor &&
                <p className="text-sm text-slate-500">Para retirar ou trocar a licença, abra esta página no computador do servidor.</p>}
            </div>
            {licenca.nuit && noServidor && (
              <button type="button" className="btn-secundario" disabled={ligacao !== 'ligado'} onClick={() => setATrocar({})}>
                <FileX2 className="h-4 w-4" aria-hidden /> Retirar licença…
              </button>
            )}
          </div>
        )}
      </section>

      {aTrocar && <TrocarLicenca actual={licenca} repor={aTrocar.repor} aoFechar={() => setATrocar(null)}
        aoMudar={() => { actualizarLicenca(); void historico.recarregar() }} />}

      {licenca?.pedidoDesbloqueio && <DesbloquearRelogio pedido={licenca.pedidoDesbloqueio} noServidor={noServidor} aoDesbloquear={actualizarLicenca} />}

      <section className="cartao p-4">
        <h2 className="mb-1 font-semibold">Activar licença nova ou renovada</h2>
        <p className="mb-3 text-sm text-slate-600">
          Cole o texto da licença enviado pela LAM company (começa por «LAMGEST1.») ou carregue o ficheiro .lic. O nome comercial e o NUIT
          do estabelecimento passam a ser os da licença.
        </p>
        <textarea className="campo min-h-28 py-2 font-mono text-xs" value={texto} onChange={(e) => setTexto(e.target.value)}
          placeholder="LAMGEST1.…" aria-label="Texto da licença" spellCheck={false} />
        <div className="mt-3 flex flex-wrap gap-2">
          <button type="button" className="btn-primario" disabled={aActivar || ligacao !== 'ligado' || !texto.trim()} onClick={() => void activar()}>
            {aActivar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Activar licença
          </button>
          <button type="button" className="btn-secundario" onClick={() => ficheiro.current?.click()}>
            <FileUp className="h-4 w-4" aria-hidden /> Carregar ficheiro .lic
          </button>
          <input ref={ficheiro} type="file" accept=".lic,.txt" className="hidden" onChange={(e) => { void lerFicheiro(e.target.files?.[0]); e.target.value = '' }} />
        </div>
      </section>

      <section className="cartao p-4">
        <h2 className="mb-3 font-semibold">Histórico</h2>
        {historico.erro && <Alerta tipo="erro">{historico.erro}</Alerta>}
        {historico.dados?.length === 0 && <p className="text-sm text-slate-500">Ainda não foi activada nenhuma licença.</p>}
        {historico.dados && historico.dados.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2">Nome comercial</th>
                  <th scope="col" className="py-2">NUIT</th>
                  <th scope="col" className="py-2">Emitida</th>
                  <th scope="col" className="py-2">Válida até</th>
                  <th scope="col" className="py-2">Activada</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {historico.dados.map((l, i) => (
                  <tr key={l.licencaId} className={i === 0 && !l.retiradaEmUtc ? 'font-medium' : 'text-slate-600'}>
                    <td className="py-1.5">{l.nomeComercial}
                      {i === 0 && !l.retiradaEmUtc && <span className="ml-2"><Etiqueta cor="azul">Em vigor</Etiqueta></span>}
                      {l.retiradaEmUtc && <span className="ml-2"><Etiqueta cor="vermelho">Retirada</Etiqueta></span>}
                    </td>
                    <td className="py-1.5">{l.nuit}</td>
                    <td className="py-1.5">{data(l.emitidaEm)}</td>
                    <td className="py-1.5">{data(l.validaAte)}</td>
                    <td className="py-1.5">{formatarDataHora(l.activadaEmUtc)}{l.activadaPor && ` · ${l.activadaPor}`}
                      {l.retiradaEmUtc && (
                        <span className="block text-xs">
                          <span>{`Retirada ${formatarDataHora(l.retiradaEmUtc)}`}</span>{l.retiradaPor && ` · ${l.retiradaPor}`}{l.motivoRetirada && <> · <span translate="no">{l.motivoRetirada}</span></>}
                          {noServidor && (
                            <button type="button" className="ml-2 font-medium text-primaria-700 underline" onClick={() => setATrocar({ repor: l })}>Voltar a pôr…</button>
                          )}
                        </span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}
