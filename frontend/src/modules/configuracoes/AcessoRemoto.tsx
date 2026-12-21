import { useEffect, useState } from 'react'
import { Copy, Globe, Loader2, PowerOff } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import { formatarDataHora } from '../../utils/formatar'
import { AparelhosRemotos } from './AparelhosRemotos'

type EstadoTunel = 'Desligado' | 'SemPrograma' | 'SemToken' | 'ALigar' | 'Ligado' | 'Erro'

export interface AcessoRemotoDados {
  activo: boolean
  endereco: string | null
  temToken: boolean
  estado: EstadoTunel
  mensagem: string | null
  desdeUtc: string | null
  programaInstalado: boolean
  permissoesBloqueadas: string[]
  /** Só entra de fora quem tiver o código do telemóvel activo. */
  exigirCodigo: boolean
}

const ESTADOS: Record<EstadoTunel, { texto: string; cor: 'verde' | 'cinza' | 'vermelho' | 'amarelo' }> = {
  Desligado: { texto: 'Desligado', cor: 'cinza' },
  SemPrograma: { texto: 'Falta instalar o cloudflared', cor: 'amarelo' },
  SemToken: { texto: 'Falta o token', cor: 'amarelo' },
  ALigar: { texto: 'A ligar…', cor: 'amarelo' },
  Ligado: { texto: 'Ligado', cor: 'verde' },
  Erro: { texto: 'Erro', cor: 'vermelho' },
}

const URL = '/api/configuracoes/acesso-remoto'

/** Configurações → Acesso remoto: link próprio do restaurante (túnel Cloudflare), para entrar de fora pelo navegador. */
export function AcessoRemoto() {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const dados = useDados(() => api.get<AcessoRemotoDados>(URL), [])
  const [endereco, setEndereco] = useState<string | null>(null)
  const [token, setToken] = useState('')
  const [codigo, setCodigo] = useState('')
  const [exigir, setExigir] = useState<boolean | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const d = dados.dados
  const valorEndereco = endereco ?? d?.endereco ?? ''
  const exigirCodigo = exigir ?? undefined // só se foi mudado aqui

  // Enquanto está ligado, o estado do túnel actualiza-se sozinho.
  const { recarregar } = dados
  const activo = d?.activo ?? false
  useEffect(() => {
    if (!activo) return
    const t = window.setInterval(() => void recarregar(), 5000)
    return () => window.clearInterval(t)
  }, [activo, recarregar])

  const guardar = async (ligar: boolean) => {
    setAGuardar(true)
    try {
      dados.setDados(await api.put<AcessoRemotoDados>(URL, { activo: ligar, endereco: valorEndereco.trim() || null, token: token.trim() || null, exigirCodigo }))
      setEndereco(null)
      setExigir(null)
      setToken('')
      avisos.sucesso(ligar ? 'Acesso remoto ligado. O túnel liga em alguns segundos.' : 'Configuração guardada.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  /** Código enviado pela LAM Company (endereço e token num só texto): guarda e liga logo. */
  const usarCodigo = async () => {
    setAGuardar(true)
    try {
      dados.setDados(await api.put<AcessoRemotoDados>(URL, { activo: true, endereco: null, token: null, codigo: codigo.trim(), exigirCodigo }))
      setEndereco(null)
      setExigir(null)
      setToken('')
      setCodigo('')
      avisos.sucesso('Código aceite e acesso remoto ligado. O túnel liga em alguns segundos.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  const desligar = async () => {
    if (!window.confirm('Desligar já o acesso remoto? Quem estiver a usar o link deixa de conseguir entrar.')) return
    setAGuardar(true)
    try {
      await api.post(`${URL}/desligar`, {})
      await dados.recarregar()
      avisos.sucesso('Acesso remoto desligado.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  if (dados.erro) return <Alerta tipo="erro">{dados.erro}</Alerta>
  if (!d) return <Carregando />

  const link = d.endereco ? `https://${d.endereco}` : null
  // Acabado de ligar, o túnel ainda não respondeu: «A ligar…» em vez de «Desligado».
  const estado = ESTADOS[d.activo && d.estado === 'Desligado' ? 'ALigar' : d.estado]

  return (
    <div className="space-y-4">
      <section className="cartao space-y-3 p-4" aria-label="Acesso remoto">
        <div className="flex flex-wrap items-center gap-2">
          <Globe className="h-5 w-5 text-primaria-700" aria-hidden />
          <h3 className="font-semibold">Acesso remoto pelo navegador</h3>
          <Etiqueta cor={d.activo ? estado.cor : 'cinza'}>{d.activo ? estado.texto : 'Desligado'}</Etiqueta>
        </div>
        <p className="text-sm text-slate-600">
          O restaurante tem um endereço próprio que abre o LAMGest em qualquer navegador, fora do restaurante, sem abrir portas no router.
          Quem entra pelo link consulta, gere e vê relatórios; vender, cobrar, caixa e cozinha ficam só nos postos e tablets do restaurante.
        </p>

        {link && d.activo && (
          <div className="flex flex-wrap items-center gap-2 rounded-lg bg-slate-50 p-3">
            <span className="text-sm text-slate-600">Link do restaurante:</span>
            <a href={link} target="_blank" rel="noreferrer" className="font-medium text-primaria-700 underline">{link}</a>
            <button type="button" className="btn-secundario" onClick={() => void navigator.clipboard?.writeText(link).then(() => avisos.sucesso('Link copiado.'))}>
              <Copy className="h-4 w-4" aria-hidden /> Copiar
            </button>
          </div>
        )}
        {d.activo && d.mensagem && d.estado !== 'Ligado' && (
          <Alerta tipo={d.estado === 'Erro' ? 'erro' : 'aviso'}>
            {d.mensagem}{d.desdeUtc ? ` (desde ${formatarDataHora(d.desdeUtc)})` : ''}
          </Alerta>
        )}
        {!d.programaInstalado && (
          <Alerta tipo="aviso" titulo="Falta o programa do túnel">
            O programa do túnel (cloudflared) vem com o LAMGest-Setup: actualize este servidor com o Setup mais recente. Em alternativa, instale o cloudflared
            com o instalador oficial da Cloudflare para Windows (ficheiro .msi, em developers.cloudflare.com → cloudflared → Downloads).
            Não é preciso configurar mais nada nele: o LAMGest arranca-o e pára-o sozinho.
          </Alerta>
        )}

        <div>
          <label htmlFor="remotoCodigo" className="rotulo">Código de acesso remoto (enviado pela LAM Company)</label>
          <div className="flex flex-wrap gap-2">
            <input id="remotoCodigo" type="password" className="campo min-w-0 flex-1" autoComplete="off" spellCheck={false} value={codigo}
              placeholder="LAMGEST-REMOTO:…" onChange={(e) => setCodigo(e.target.value)} />
            <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !codigo.trim()} onClick={() => void usarCodigo()}>
              Usar código
            </button>
          </div>
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <label htmlFor="remotoEndereco" className="rotulo">Endereço do restaurante</label>
            <input id="remotoEndereco" className="campo" placeholder="restaurante.lamgest.co.mz" maxLength={253} value={valorEndereco}
              onChange={(e) => setEndereco(e.target.value)} />
          </div>
          <div>
            <label htmlFor="remotoToken" className="rotulo">Token do túnel {d.temToken && '(guardado: deixe vazio para manter)'}</label>
            <input id="remotoToken" type="password" className="campo" autoComplete="off" spellCheck={false} value={token}
              placeholder={d.temToken ? '••••••••' : 'Cole aqui o token da Cloudflare'} onChange={(e) => setToken(e.target.value)} />
          </div>
        </div>
        <div>
          <label className="flex min-h-11 cursor-pointer items-center gap-2 text-sm font-medium">
            <input type="checkbox" className="h-4 w-4" checked={exigir ?? d.exigirCodigo} onChange={(e) => setExigir(e.target.checked)} />
            Exigir o código do telemóvel a quem entra de fora
          </label>
          <p className="text-xs text-slate-500">
            Recomendado. Cada utilizador activa o seu uma vez, dentro do restaurante, na chave do topo do ecrã (Alterar palavra-passe). Quem ainda não o activou
            não entra de fora. Sem esta opção, o código só é pedido a quem o activou.
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {!d.activo && (
            <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !valorEndereco.trim() || (!d.temToken && !token.trim())}
              onClick={() => void guardar(true)}>
              {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Ligar acesso remoto
            </button>
          )}
          <button type="button" className="btn-secundario" disabled={aGuardar || !podeGravar} onClick={() => void guardar(d.activo)}>Guardar</button>
          {d.activo && (
            <button type="button" className="btn-perigo" disabled={aGuardar || !podeGravar} onClick={() => void desligar()}>
              <PowerOff className="h-4 w-4" aria-hidden /> Desligar acesso remoto
            </button>
          )}
        </div>
      </section>

      <AparelhosRemotos />

      <section className="cartao space-y-2 p-4 text-sm" aria-label="Quem pode entrar">
        <h3 className="font-semibold">Quem pode entrar pelo link</h3>
        <ul className="list-disc space-y-1 pl-5 text-slate-600">
          <li>Só os utilizadores com a permissão «Entrar pelo acesso remoto» (Utilizadores → Perfis). O Administrador tem-na; os outros perfis não, até lha dar.</li>
          <li>Entrada com a palavra-passe e o código do telemóvel (o código do ecrã táctil não serve de fora); 5 tentativas erradas bloqueiam a conta por 15 minutos.</li>
          <li>Quem só precisa de ver relatórios pode ficar em «Só consulta» (Utilizadores → Editar): de fora não grava nada.</li>
          <li>A sessão dura no máximo 4 horas. Cada entrada fica na auditoria com o endereço de quem entrou.</li>
          <li>Não disponível pelo link: vender, cobrar, caixa, cozinha, emparelhar tablets e o visor.</li>
        </ul>
      </section>

      <details className="cartao p-4 text-sm">
        <summary className="cursor-pointer font-semibold">Como criar o link na Cloudflare à mão (sem código da LAM Company)</summary>
        <ol className="mt-2 list-decimal space-y-1 pl-5 text-slate-600">
          <li>No painel da Cloudflare (conta com o domínio, ex.: lamgest.co.mz): Zero Trust → Networks → Tunnels → «Create a tunnel» → Cloudflared; dê o nome do restaurante.</li>
          <li>Em «Install and run a connector», escolha Windows e copie só o token (o texto comprido depois de «service install»). Cole-o acima.</li>
          <li>Em «Public hostname»: subdomínio do restaurante (ex.: omeurestaurante), domínio lamgest.co.mz, Service HTTP e URL localhost:8080 (a porta do LAMGest neste servidor).</li>
          <li>Escreva o endereço acima (ex.: omeurestaurante.lamgest.co.mz) e carregue em «Ligar acesso remoto». O estado passa a «Ligado» em alguns segundos.</li>
          <li>Opcional: em Zero Trust → Access, proteja o endereço com uma lista de e-mails autorizados (pede um código por e-mail antes da entrada do LAMGest).</li>
        </ol>
      </details>
    </div>
  )
}
