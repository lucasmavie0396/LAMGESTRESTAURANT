import { useEffect, useState } from 'react'
import { Download, Loader2, Monitor, MonitorSmartphone, Scale, Pencil, Plus, Power, Printer, RefreshCw, Server, Tablet, Unplug, UsersRound, Wallet } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { AppVendaServidor, CodigoTablets, PostoEstado, RedeServidor } from '../../types/api'
import { formatarDataHora, haQuanto } from '../../utils/formatar'
import { enderecoPreferido, rotuloEndereco } from '../../utils/pda'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { ConfigurarVisor, MensagensVisor, ResumoVisor } from './VisorCliente'
import { ConfigurarEcra } from './EcraPosto'
import { ConfigurarBalanca, ResumoBalanca } from './BalancaPosto'
import { descreverEcra, ECRA_NORMAL } from '../../utils/ecraPosto'
import { RedeTablets } from './RedeTablets'
import { TabletsAparelhos } from './TabletsAparelhos'
import { UtilizadoresPosto } from './UtilizadoresPosto'
import { useSessao } from '../../contexts/SessaoContext'

/**
 * Configurações → Postos: todos os postos registados, quais estão online (o sistema aberto no posto envia um sinal a cada minuto),
 * o caixa e a impressão de cada um, e o posto escolhido para a ligação dos tablets (app Android) pela rede.
 */
export function Postos() {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const postos = useDados(() => api.get<PostoEstado[]>('/api/configuracoes/postos'), [])
  const [editar, setEditar] = useState<PostoEstado | 'novo' | null>(null)
  const [codigo, setCodigo] = useState<{ posto: PostoEstado; codigo: CodigoTablets } | null>(null)
  const [visor, setVisor] = useState<PostoEstado | null>(null)
  const [ecra, setEcra] = useState<PostoEstado | null>(null)
  const [balanca, setBalanca] = useState<PostoEstado | null>(null)
  const [utilizadores, setUtilizadores] = useState<PostoEstado | null>(null)
  const [versaoRede, setVersaoRede] = useState(0) // a instalação da app volta a ler os endereços quando a rede dos tablets muda
  const { tem } = useSessao()
  const esteComputador = lerTerminalLocal()

  // Actualiza o estado a cada 30 s (online/offline muda sem recarregar a página).
  const { recarregar } = postos
  useEffect(() => {
    const id = window.setInterval(() => void recarregar(), 30_000)
    return () => window.clearInterval(id)
  }, [recarregar])

  const executar = async (accao: () => Promise<unknown>, sucesso: string) => {
    try {
      await accao()
      avisos.sucesso(sucesso)
      await postos.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const ligarTablets = async (p: PostoEstado, novo: boolean) => {
    if (!novo && !window.confirm(`Ligar tablets ao posto «${p.nome}»? Gera-se um código só deste posto; os outros postos com tablets continuam como estão.`)) return
    if (novo && !window.confirm('Gerar um código novo? O código actual deixa de servir para emparelhar tablets.')) return
    try {
      const c = novo
        ? await api.post<CodigoTablets>(`/api/configuracoes/postos/${p.id}/tablets/codigo`)
        : await api.post<CodigoTablets>(`/api/configuracoes/postos/${p.id}/tablets`, { activo: true })
      setCodigo({ posto: p, codigo: c })
      await postos.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const lista = postos.dados ?? []
  const online = lista.filter((p) => p.online).length

  return (
    <section className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-lg font-semibold">Postos registados</h2>
          <p className="text-sm text-slate-600">
            {postos.dados ? `${online} de ${lista.filter((p) => p.activo).length} postos activos online.` : 'A carregar…'} Um posto está online quando o
            sistema está aberto nele (sinal a cada minuto; desliga ao fim de 2 minutos sem sinal).
          </p>
        </div>
        <div className="flex gap-2">
          <button type="button" className="btn-secundario" onClick={() => void postos.recarregar()}>
            <RefreshCw className={`h-4 w-4 ${postos.aCarregar ? 'animate-spin' : ''}`} aria-hidden /> Actualizar
          </button>
          <button type="button" className="btn-primario" disabled={!podeGravar} onClick={() => setEditar('novo')}>
            <Plus className="h-4 w-4" aria-hidden /> Novo posto
          </button>
        </div>
      </div>

      {postos.erro && <Alerta tipo="erro">{postos.erro}</Alerta>}
      {!postos.dados && !postos.erro && <Carregando />}
      {postos.dados?.length === 0 && <p className="text-sm text-slate-500">Nenhum posto registado.</p>}

      <ul className="grid gap-3 lg:grid-cols-2">
        {lista.map((p) => (
          <li key={p.id} className={`cartao space-y-3 p-4 ${p.activo ? '' : 'opacity-70'}`} aria-label={`Posto ${p.nome}`}>
            <div className="flex flex-wrap items-start justify-between gap-2">
              <div className="flex items-center gap-3">
                <Monitor className={`h-8 w-8 ${p.online ? 'text-green-600' : 'text-slate-400'}`} aria-hidden />
                <div>
                  <p className="font-semibold">{p.nome}{p.numero !== null && <span className="text-slate-500"> · posto n.º {p.numero}</span>}</p>
                  {p.descricao && <p className="text-sm text-slate-600">{p.descricao}</p>}
                  {esteComputador === p.id && <p className="text-xs font-medium text-primaria-700">Este computador</p>}
                </div>
              </div>
              <div className="flex flex-wrap gap-1">
                {!p.activo ? <Etiqueta cor="cinza">Desactivado</Etiqueta>
                  : p.online ? <Etiqueta cor="verde">Online</Etiqueta>
                    : <Etiqueta cor="vermelho">Offline</Etiqueta>}
                {p.doServidor && <Etiqueta cor="azul"><Server className="mr-1 inline h-3.5 w-3.5" aria-hidden />Este servidor (localhost)</Etiqueta>}
                {p.ligacaoTablets && <Etiqueta cor="azul"><Tablet className="mr-1 inline h-3.5 w-3.5" aria-hidden />Tablets</Etiqueta>}
              </div>
            </div>

            <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[auto_1fr]">
              <dt className="text-slate-500">Último sinal</dt>
              <dd>{p.vistoEmUtc ? `${haQuanto(p.vistoEmUtc)}${p.vistoPor ? ` · ${p.vistoPor}` : ''}${p.vistoEndereco ? ` · ${p.vistoEndereco}` : ''}` : 'nunca (o sistema ainda não foi aberto neste posto)'}</dd>
              <dt className="text-slate-500"><Wallet className="mr-1 inline h-3.5 w-3.5" aria-hidden />Caixa</dt>
              <dd>{p.caixasAbertos.length ? `aberto por ${p.caixasAbertos.join(', ')}` : 'fechado'}</dd>
              <dt className="text-slate-500"><Printer className="mr-1 inline h-3.5 w-3.5" aria-hidden />Impressão</dt>
              <dd>
                {!p.agenteRegistado ? 'sem agente de impressão (imprime pelo servidor ou pelo navegador)'
                  : p.agenteLigado ? <span className="text-green-700">agente ligado{p.agenteVersao ? ` (${p.agenteVersao})` : ''} · {p.impressorasWindows.length} impressoras no Windows</span>
                    : <span className="text-amber-700">agente desligado{p.agenteVistoEmUtc ? ` ${haQuanto(p.agenteVistoEmUtc)}` : ''}</span>}
                {p.impressorasConfiguradas.length > 0 && <span className="block text-slate-600">Configuradas: {p.impressorasConfiguradas.join(', ')}</span>}
              </dd>
              <dt className="text-slate-500"><MonitorSmartphone className="mr-1 inline h-3.5 w-3.5" aria-hidden />Visor do cliente</dt>
              <dd><ResumoVisor posto={p} /></dd>
              <dt className="text-slate-500"><Monitor className="mr-1 inline h-3.5 w-3.5" aria-hidden />Ecrã</dt>
              <dd>{descreverEcra(p.ecra ?? ECRA_NORMAL)}</dd>
              <dt className="text-slate-500"><Scale className="mr-1 inline h-3.5 w-3.5" aria-hidden />Balança</dt>
              <dd><ResumoBalanca posto={p} /></dd>
            </dl>

            <div className="flex flex-wrap gap-2 border-t border-slate-100 pt-3">
              <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setEditar(p)}>
                <Pencil className="h-4 w-4" aria-hidden /> Editar
              </button>
              <button type="button" className="btn-secundario" disabled={!podeGravar}
                onClick={() => void executar(() => api.post(`/api/terminais/${p.id}/activo`, { activo: !p.activo }), p.activo ? 'Posto desactivado.' : 'Posto activado.')}>
                <Power className="h-4 w-4" aria-hidden /> {p.activo ? 'Desactivar' : 'Activar'}
              </button>
              {p.activo && tem('utilizadores.gerir') && (
                <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setUtilizadores(p)}>
                  <UsersRound className="h-4 w-4" aria-hidden /> Utilizadores
                </button>
              )}
              {p.activo && (
                <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setVisor(p)}>
                  <MonitorSmartphone className="h-4 w-4" aria-hidden /> Visor do cliente
                </button>
              )}
              {p.activo && (
                <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setEcra(p)}>
                  <Monitor className="h-4 w-4" aria-hidden /> Ecrã
                </button>
              )}
              {p.activo && (
                <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setBalanca(p)}>
                  <Scale className="h-4 w-4" aria-hidden /> Balança
                </button>
              )}
              {p.agenteRegistado && (
                <button type="button" className="btn-secundario" disabled={!podeGravar}
                  onClick={() => window.confirm(`Retirar a chave do agente de impressão do posto ${p.nome}? As impressoras deste posto deixam de imprimir até voltar a instalar o agente.`)
                    && void executar(() => api.delete(`/api/terminais/${p.id}/agente`), 'Agente de impressão desligado do posto.')}>
                  <Unplug className="h-4 w-4" aria-hidden /> Desligar agente
                </button>
              )}
              {p.activo && !p.ligacaoTablets && (
                <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => void ligarTablets(p, false)}>
                  <Tablet className="h-4 w-4" aria-hidden /> Ligar tablets a este posto
                </button>
              )}
              {p.ligacaoTablets && (
                <>
                  <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => void ligarTablets(p, true)}>
                    <Tablet className="h-4 w-4" aria-hidden /> Novo código dos tablets
                  </button>
                  <button type="button" className="btn-secundario" disabled={!podeGravar}
                    onClick={() => window.confirm(`Retirar a ligação dos tablets do posto ${p.nome}? O código deixa de servir.`)
                      && void executar(() => api.post(`/api/configuracoes/postos/${p.id}/tablets`, { activo: false }), 'Ligação dos tablets retirada.')}>
                    Retirar tablets
                  </button>
                </>
              )}
            </div>
            {p.ligacaoTablets && p.tabletsCodigoGeradoEmUtc && (
              <p className="text-xs text-slate-500">Código de emparelhamento gerado em {formatarDataHora(p.tabletsCodigoGeradoEmUtc)} (só se mostra quando é gerado).</p>
            )}
          </li>
        ))}
      </ul>

      <TabletsAparelhos postos={postos.dados ?? []} aoMudar={() => void postos.recarregar()} />

      <MensagensVisor />

      <RedeTablets aoMudar={() => setVersaoRede((v) => v + 1)} />

      <AcessoExterno />

      <InstalarAppVenda key={versaoRede} />

      <Alerta tipo="info" titulo="Ligação dos tablets (Android)">
        Ligue os tablets a um ou mais postos: cada posto tem o seu código de emparelhamento e QR code, e o tablet fica no posto cujo código leu. Os pedidos feitos
        nesse tablet usam o caixa e as impressoras desse posto e só mostram as zonas de mesas desse posto (ou as escolhidas no próprio tablet).
      </Alerta>

      {editar && <EditarPosto posto={editar === 'novo' ? null : editar} aoFechar={(gravado) => { setEditar(null); if (gravado) void postos.recarregar() }} />}
      {ecra && <ConfigurarEcra posto={ecra} aoFechar={(gravado) => { setEcra(null); if (gravado) void postos.recarregar() }} />}
      {balanca && <ConfigurarBalanca posto={balanca} aoFechar={(gravado) => { setBalanca(null); if (gravado) void postos.recarregar() }} />}
      {utilizadores && <UtilizadoresPosto posto={utilizadores} aoFechar={() => setUtilizadores(null)} />}
      {visor && <ConfigurarVisor posto={visor} aoFechar={(gravado) => { setVisor(null); if (gravado) void postos.recarregar() }} />}
      {codigo && <CodigoTabletsModal posto={codigo.posto} codigo={codigo.codigo} aoFechar={() => setCodigo(null)} />}
    </section>
  )
}

function EditarPosto({ posto, aoFechar }: { posto: PostoEstado | null; aoFechar: (gravado?: boolean) => void }) {
  const avisos = useAvisos()
  const [nome, setNome] = useState(posto?.nome ?? '')
  const [descricao, setDescricao] = useState(posto?.descricao ?? '')
  const [numero, setNumero] = useState(posto?.numero?.toString() ?? '')
  const [aGuardar, setAGuardar] = useState(false)
  const numeroValido = numero === '' || (/^\d{1,3}$/.test(numero) && Number(numero) >= 1)

  const guardar = async () => {
    setAGuardar(true)
    try {
      const corpo = { nome: nome.trim(), descricao: descricao.trim() || null, numero: numero === '' ? null : Number(numero) }
      if (posto) await api.put(`/api/terminais/${posto.id}`, corpo)
      else await api.post('/api/terminais', corpo)
      avisos.sucesso(posto ? 'Posto actualizado.' : 'Posto criado.')
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={posto ? `Editar ${posto.nome}` : 'Novo posto'} aoFechar={() => aoFechar()}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !nome.trim() || !numeroValido} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="space-y-3">
        <div><label htmlFor="postoNome" className="rotulo">Nome</label><input id="postoNome" className="campo" maxLength={200} value={nome} onChange={(e) => setNome(e.target.value)} /></div>
        <div>
          <label htmlFor="postoNumero" className="rotulo">Número do posto (opcional)</label>
          <input id="postoNumero" className="campo" inputMode="numeric" maxLength={3} value={numero} onChange={(e) => setNumero(e.target.value)} />
          <p className="mt-1 text-xs text-slate-500">O número indicado no instalador do computador (atalho com ?posto=N).</p>
          {!numeroValido && <p className="mt-1 text-xs text-red-700">Número de 1 a 999.</p>}
        </div>
        <div><label htmlFor="postoDescricao" className="rotulo">Descrição (opcional)</label><input id="postoDescricao" className="campo" maxLength={1000} value={descricao} onChange={(e) => setDescricao(e.target.value)} /></div>
      </div>
    </Modal>
  )
}

/** Código de emparelhamento (mostrado só agora), endereço do servidor na rede e QR code para a app dos tablets. */
function CodigoTabletsModal({ posto, codigo, aoFechar }: { posto: PostoEstado; codigo: CodigoTablets; aoFechar: () => void }) {
  const rede = useDados(() => api.get<RedeServidor>('/api/configuracoes/postos/rede'), [])
  const [endereco, setEndereco] = useState<string | null>(null)
  // Nunca «localhost»: o tablet só chega ao servidor pelo endereço da rede local, escolhido pelo IP do posto.
  const escolhido = endereco ?? enderecoPreferido(rede.dados?.enderecos ?? [], posto.vistoEndereco)
  const semRede = !!rede.dados && !escolhido
  const texto = `lamgest://emparelhar?servidor=${encodeURIComponent(escolhido ?? '')}&posto=${posto.numero ?? posto.id}&codigo=${codigo.codigo}`
  const qr = useDados(() => (escolhido ? api.post<{ svg: string }>('/api/configuracoes/postos/qr', { texto }) : Promise.resolve(null)), [texto])

  return (
    <Modal titulo={`Tablets ligados a ${posto.nome}`} aoFechar={aoFechar} largura="max-w-xl"
      rodape={<button type="button" className="btn-primario" onClick={aoFechar}>Fechar</button>}>
      <div className="space-y-4">
        <Alerta tipo="aviso">Anote o código: só é mostrado agora. Se o perder, gere um código novo (o antigo deixa de servir).</Alerta>
        <div className="text-center">
          <p className="text-sm text-slate-600">Código de emparelhamento</p>
          <p className="font-mono text-3xl font-bold tracking-widest" aria-label="Código de emparelhamento">{codigo.codigo}</p>
        </div>
        <div>
          <label htmlFor="tabletsServidor" className="rotulo">Endereço do servidor na rede</label>
          {rede.dados && rede.dados.enderecos.length > 1 ? (
            <select id="tabletsServidor" className="campo" value={escolhido ?? ''} onChange={(e) => setEndereco(e.target.value)}>
              {rede.dados.enderecos.map((e) => <option key={e} value={e} translate="no">{rotuloEndereco(e, rede.dados?.redes)}</option>)}
            </select>
          ) : <p id="tabletsServidor" className="font-mono text-sm">{escolhido}</p>}
          {rede.dados && rede.dados.enderecos.length > 1 && (!rede.dados.redeTablets || rede.dados.porRouter) && (
            <div className="mt-2"><Alerta tipo="aviso">
              O servidor está em mais do que uma rede. Escolha o endereço da rede em que os tablets estão: com o endereço de outra rede, o tablet não encontra o servidor.
            </Alerta></div>
          )}
          {semRede && <Alerta tipo="erro">{rede.dados?.redeTablets
            ? 'O servidor não está ligado à rede escolhida para os tablets. Ligue o cabo ou o Wi-Fi dessa rede, ou escolha outra em «Rede dos tablets».'
            : 'O servidor não tem nenhuma placa ligada à rede local. Ligue-o ao router ou switch do estabelecimento.'}</Alerta>}
          <p className="mt-1 text-xs text-slate-500">
            {rede.dados?.redeTablets
              ? `Os tablets têm de estar na rede escolhida para eles (${rede.dados.redeTablets}). Não é preciso internet.`
              : 'Os tablets têm de estar na mesma rede deste endereço do servidor. Não é preciso internet.'}
          </p>
        </div>
        <div className="flex justify-center">
          {qr.dados
            ? <img src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(qr.dados.svg)}`} alt="QR code de emparelhamento dos tablets" className="h-56 w-56" />
            : qr.erro ? <Alerta tipo="erro">{qr.erro}</Alerta> : !semRede && <Carregando />}
        </div>
      </div>
    </Modal>
  )
}

/**
 * Instalação da app de venda a partir deste servidor: o telemóvel ou tablet no Wi-Fi do restaurante lê o QR com a câmara
 * e descarrega a APK directamente (sem WhatsApp nem internet). A descarga é sempre em HTTP: um telemóvel novo ainda não confia no certificado local.
 */
/** Descarga directa da APK servida por este servidor (para copiar por cabo ou guardar). */
const APK_VENDA = '/api/app-venda/LAMGest-Venda.apk'

export function InstalarAppVenda() {
  const app = useDados(() => api.get<AppVendaServidor>('/api/configuracoes/postos/app-venda'), [])
  const [endereco, setEndereco] = useState<string | null>(null)
  const enderecos = app.dados?.enderecos ?? []
  const escolhido = endereco ?? enderecos[0] ?? null
  const qr = useDados(() => (app.dados?.disponivel && escolhido
    ? api.post<{ svg: string }>('/api/configuracoes/postos/qr', { texto: escolhido })
    : Promise.resolve(null)), [app.dados?.disponivel, escolhido])

  return (
    <div className="cartao space-y-3 p-4" aria-label="Instalar a app de venda">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-semibold">Instalar a app de venda (Android)</h3>
        {app.dados && (app.dados.disponivel ? <Etiqueta cor="verde">Disponível neste servidor</Etiqueta> : <Etiqueta cor="cinza">Não disponível</Etiqueta>)}
        {app.dados?.disponivel && (
          <a className="btn-secundario ml-auto" href={APK_VENDA} download="LAMGest-Venda.apk">
            <Download className="h-4 w-4" aria-hidden /> Baixar a app (APK)
          </a>
        )}
      </div>
      {app.erro && <Alerta tipo="erro">{app.erro}</Alerta>}
      {!app.dados && !app.erro && <Carregando />}
      {app.dados && !app.dados.disponivel && (
        <Alerta tipo="aviso">Este servidor ainda não tem a app de venda. Actualize o servidor com o LAMGest-Setup.exe mais recente.</Alerta>
      )}
      {app.dados?.disponivel && (
        enderecos.length === 0 ? (
          <Alerta tipo="erro">{app.dados.redeTablets
            ? 'O servidor não está ligado à rede escolhida para os tablets. Ligue o cabo ou o Wi-Fi dessa rede, ou escolha outra em «Rede dos tablets».'
            : 'O servidor não tem nenhuma placa ligada à rede local. Ligue-o ao router ou switch do estabelecimento.'}</Alerta>
        ) : (
          <div className="flex flex-wrap items-start gap-4">
            {qr.dados
              ? <img src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(qr.dados.svg)}`} alt="QR code para descarregar a app de venda" className="h-48 w-48" />
              : qr.erro ? <Alerta tipo="erro">{qr.erro}</Alerta> : <Carregando />}
            <div className="min-w-64 flex-1 space-y-2 text-sm">
              <div>
                <label htmlFor="appVendaEndereco" className="rotulo">Endereço de descarga</label>
                {enderecos.length > 1 ? (
                  <select id="appVendaEndereco" className="campo" value={escolhido ?? ''} onChange={(e) => setEndereco(e.target.value)}>
                    {enderecos.map((e) => <option key={e} value={e} translate="no">{rotuloEndereco(e, app.dados?.redes)}</option>)}
                  </select>
                ) : <p id="appVendaEndereco" className="break-all font-mono" translate="no">{escolhido}</p>}
                <p className="mt-1 text-xs text-slate-500">
                  {app.dados.actualizadaEmUtc
                    ? `Ficheiro de ${((app.dados.tamanho ?? 0) / 1_048_576).toFixed(1)} MB, versão de ${formatarDataHora(app.dados.actualizadaEmUtc)}.`
                    : `Ficheiro de ${((app.dados.tamanho ?? 0) / 1_048_576).toFixed(1)} MB.`}
                </p>
              </div>
              <ol className="list-decimal space-y-1 pl-5 text-slate-600">
                <li>Ligue o telemóvel ou tablet ao Wi-Fi do restaurante (não é preciso internet).</li>
                <li>Leia o QR com a câmara, ou escreva o endereço no Chrome, e descarregue a app.</li>
                <li>Se o Chrome disser que a descarga não é segura, escolha «Manter»: o ficheiro vem deste servidor.</li>
                <li>Abra a app descarregada (notificação ou «Os meus ficheiros» → Transferências) e permita «Instalar apps desconhecidas».</li>
                <li>Se já tiver uma versão antiga instalada, desinstale-a primeiro.</li>
              </ol>
              <p className="text-xs text-slate-500">Não envie a app pelo WhatsApp: ao abrir o ficheiro lá, o Android costuma dar «Erro de análise do pacote».</p>
            </div>
          </div>
        )
      )}
    </div>
  )
}

/**
 * Acesso dos tablets fora do restaurante (dados móveis), por uma VPN privada (ex.: Tailscale) instalada no servidor e nos tablets.
 * O emparelhamento continua a ser feito no Wi-Fi do restaurante; a app recebe este endereço e usa-o quando a rede local não responde.
 */
function AcessoExterno() {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const config = useDados(() => api.get<{ chave: string; valor: string }[]>('/api/configuracoes'), [])
  const rede = useDados(() => api.get<RedeServidor>('/api/configuracoes/postos/rede'), [])
  const guardado = config.dados?.find((c) => c.chave === 'tablets.endereco-externo')?.valor ?? ''
  const [endereco, setEndereco] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const valor = endereco ?? guardado
  const vpn = rede.dados?.enderecosVpn ?? []

  const guardar = async (novo: string) => {
    setAGuardar(true)
    try {
      config.setDados(await api.put('/api/configuracoes', { valores: { 'tablets.endereco-externo': novo.trim() } }))
      setEndereco(null)
      avisos.sucesso(novo.trim() ? 'Acesso fora do restaurante activado. Os tablets recebem o endereço da próxima vez que abrirem no Wi-Fi do restaurante.' : 'Acesso fora do restaurante desligado.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <div className="cartao space-y-3 p-4" aria-label="Acesso dos tablets fora do restaurante">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-semibold">Tablets fora do restaurante (dados móveis)</h3>
        {guardado ? <Etiqueta cor="verde">Activo</Etiqueta> : <Etiqueta cor="cinza">Só rede local</Etiqueta>}
      </div>
      <p className="text-sm text-slate-600">
        Com uma VPN privada (por exemplo, Tailscale) instalada neste servidor e nos tablets, a app de venda funciona também com dados móveis:
        usa o Wi-Fi do restaurante quando está lá e este endereço quando não está. O servidor nunca fica aberto à internet.
        Os tablets continuam a ser emparelhados no Wi-Fi do restaurante.
      </p>
      {vpn.length > 0 ? (
        <p className="text-sm">
          VPN detectada neste servidor:{' '}
          {vpn.map((e) => (
            <button key={e} type="button" className="mr-2 font-medium text-primaria-700 underline" onClick={() => setEndereco(e)}>{e}</button>
          ))}
        </p>
      ) : rede.dados && (
        <Alerta tipo="aviso">Não foi detectada nenhuma VPN neste servidor. Instale e ligue a VPN (ex.: Tailscale) antes de activar.</Alerta>
      )}
      {(vpn.some((e) => /^https?:\/\/26\./.test(e)) || /^https?:\/\/26\./.test(valor)) && (
        <Alerta tipo="aviso" titulo="Radmin VPN">
          A Radmin VPN só tem programa oficial para Windows. Os telemóveis e tablets precisam de uma app que entre na mesma rede Radmin
          (confirme abrindo o endereço da VPN no Chrome do telemóvel). Para telemóveis recomendamos o Tailscale, que tem app oficial para Android.
        </Alerta>
      )}
      <div className="flex flex-wrap items-end gap-2">
        <div className="min-w-64 flex-1">
          <label htmlFor="enderecoExterno" className="rotulo">Endereço do servidor na VPN</label>
          <input id="enderecoExterno" className="campo" placeholder="http://100.101.102.103:8080" maxLength={200} value={valor}
            onChange={(e) => setEndereco(e.target.value)} />
        </div>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || valor.trim() === guardado} onClick={() => void guardar(valor)}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
        {guardado && (
          <button type="button" className="btn-secundario" disabled={aGuardar || !podeGravar} onClick={() => void guardar('')}>Desligar</button>
        )}
      </div>
    </div>
  )
}
