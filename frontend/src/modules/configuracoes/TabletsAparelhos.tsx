import { useEffect, useState } from 'react'
import { Ban, Download, Loader2, LockOpen, Pencil, ShieldAlert, Tablet, Trash2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Aparelho, AppVendaServidor, PostoEstado, Zona } from '../../types/api'
import { formatarDataHora, haQuanto } from '../../utils/formatar'
import { versaoAnterior } from '../../utils/versoes'

/** Porque não há botão «Actualizar» (em todos ou em alguns tablets); null = há, ou ainda não se sabe. */
function porqueNaoActualiza(app: AppVendaServidor | null, tablets: Aparelho[]): string | null {
  const activos = tablets.filter((a) => a.estado === 'Activo')
  if (!app || activos.length === 0) return null
  if (!app.versao)
    return 'A app dos tablets não se pode actualizar daqui: este servidor ainda não tem uma app que o permita. Actualize o servidor com o LAMGest-Setup.exe mais recente.'
  if (!app.chaveFixa)
    return 'O botão «Actualizar» não aparece porque a app deste servidor tem uma chave provisória: o Android não a instala por cima da anterior. Aparece quando instalar um Setup com a app assinada com a chave fixa.'
  if (activos.some((a) => versaoAnterior(a.versaoApp, app.versao) && !a.appActualizavel))
    return 'Nos tablets com «Troque-a à mão» o botão não aparece porque a app instalada tem uma chave antiga. Desinstale-a, instale a nova pelo QR code e emparelhe de novo, uma só vez.'
  if (activos.every((a) => a.versaoApp && !versaoAnterior(a.versaoApp, app.versao)))
    return 'Os tablets activos já têm a versão deste servidor. O botão «Actualizar» aparece quando o servidor tiver uma mais recente.'
  return null
}

/** Uma linha por posto que aceita tablets: activos, máximo próprio e «Bloquear todos». */
function LimitePosto({ posto, podeGravar, aoGuardar, aoBloquearTodos }: {
  posto: PostoEstado; podeGravar: boolean; aoGuardar: (maximo: number) => Promise<unknown>; aoBloquearTodos: () => void
}) {
  const actual = posto.tabletsMaximo ?? 0
  const [maximo, setMaximo] = useState(String(actual))
  useEffect(() => setMaximo(String(actual)), [actual])
  const valido = /^\d{1,3}$/.test(maximo)
  const id = `tabletsMaximo-${posto.id}`
  return (
    <div className="flex flex-wrap items-end gap-2 border-t border-slate-100 pt-2" aria-label={`Tablets do posto ${posto.nome}`}>
      <div>
        <label htmlFor={id} className="rotulo">Máximo de tablets no posto {posto.nome}</label>
        <input id={id} className="campo w-28" inputMode="numeric" maxLength={3} value={maximo} onChange={(e) => setMaximo(e.target.value)} />
      </div>
      <button type="button" className="btn-secundario" disabled={!podeGravar || !valido || Number(maximo) === actual} onClick={() => void aoGuardar(Number(maximo))}>
        Guardar máximo
      </button>
      <button type="button" className="btn-secundario text-red-700" disabled={!podeGravar || !(posto.tabletsActivos ?? 0)} onClick={aoBloquearTodos}>
        <ShieldAlert className="h-4 w-4" aria-hidden /> Bloquear todos
      </button>
      <span className="pb-2 text-sm text-slate-600">
        {posto.tabletsActivos ?? 0} activos no posto {posto.nome}
        {actual > 0 ? ` (máximo ${actual})` : ' (sem limite)'}
      </span>
    </div>
  )
}

/**
 * Tablets e telemóveis com a app de venda: cada aparelho tem o seu registo (nome, último sinal, operador), pode ser bloqueado
 * ou retirado sem afectar os outros e pode ter zonas de mesas próprias. Limite de tablets por posto.
 */
export function TabletsAparelhos({ postos, aoMudar }: { postos: PostoEstado[]; aoMudar: () => void }) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const aparelhos = useDados(() => api.get<Aparelho[]>('/api/configuracoes/postos/aparelhos'), [])
  const zonas = useDados(() => api.get<Zona[]>('/api/zonas?incluirInactivas=true'), [])
  const app = useDados(() => api.get<AppVendaServidor>('/api/configuracoes/postos/app-venda'), [])
  const [editar, setEditar] = useState<Aparelho | null>(null)
  const postosTablets = postos.filter((p) => p.ligacaoTablets)

  const { recarregar } = aparelhos
  useEffect(() => {
    const id = window.setInterval(() => void recarregar(), 30_000)
    return () => window.clearInterval(id)
  }, [recarregar])

  const executar = async (accao: () => Promise<unknown>, sucesso: string) => {
    try {
      await accao()
      avisos.sucesso(sucesso)
      await aparelhos.recarregar()
      aoMudar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const bloquear = (a: Aparelho) => {
    const motivo = window.prompt(`Bloquear «${a.nome}»? O tablet deixa de funcionar de imediato (também a sessão aberta nele).\n\nMotivo (opcional):`, '')
    if (motivo === null) return
    void executar(() => api.post(`/api/configuracoes/postos/aparelhos/${a.id}/bloquear`, { motivo }), `${a.nome} bloqueado.`)
  }

  const bloquearTodos = (p: PostoEstado) => {
    const motivo = window.prompt(`Bloquear TODOS os tablets activos do posto ${p.nome}? Deixam de funcionar de imediato.\n\nMotivo (opcional):`, '')
    if (motivo === null) return
    void executar(() => api.post(`/api/configuracoes/postos/${p.id}/tablets/bloquear-todos`, { motivo }), 'Tablets do posto bloqueados.')
  }

  const versao = app.dados?.versao ?? null
  const desactualizado = (a: Aparelho) => a.estado === 'Activo' && versaoAnterior(a.versaoApp, versao)
  const actualizaDaqui = (a: Aparelho) => !!app.dados?.chaveFixa && !!a.appActualizavel && desactualizado(a)
  const porPedir = (aparelhos.dados ?? []).filter((a) => actualizaDaqui(a) && !a.actualizarPedidoEmUtc)
  const explicacao = porqueNaoActualiza(app.dados, aparelhos.dados ?? [])
  const pedirActualizacao = (ids: number[]) => executar(() => api.post('/api/configuracoes/postos/aparelhos/actualizar-app', { ids }),
    'Actualização pedida. Aparece nos tablets quando não tiverem venda aberta.')

  const nomesZonas = (ids: number[]) =>
    ids.length === 0 ? 'As do posto' : ids.map((id) => zonas.dados?.find((z) => z.id === id)?.nome ?? `#${id}`).join(', ')

  return (
    <div className="cartao space-y-3 p-4" aria-label="Tablets emparelhados">
      <div className="flex flex-wrap items-center gap-2">
        <Tablet className="h-5 w-5 text-slate-600" aria-hidden />
        <h3 className="font-semibold">Tablets emparelhados</h3>
        {versao && <span className="text-sm text-slate-600">App neste servidor: {versao}</span>}
        {porPedir.length > 1 && (
          <button type="button" className="btn-secundario ml-auto" disabled={!podeGravar} onClick={() => void pedirActualizacao(porPedir.map((a) => a.id))}>
            <Download className="h-4 w-4" aria-hidden /> {`Actualizar todos (${porPedir.length})`}
          </button>
        )}
      </div>
      {explicacao && <p className="text-sm text-slate-600">{explicacao}</p>}

      {postosTablets.map((p) => (
        <LimitePosto key={p.id} posto={p} podeGravar={podeGravar} aoBloquearTodos={() => bloquearTodos(p)}
          aoGuardar={(maximo) => executar(() => api.put(`/api/configuracoes/postos/${p.id}/tablets/maximo`, { maximo }), `Máximo de tablets do posto ${p.nome} guardado.`)} />
      ))}
      {postosTablets.length > 0 && (
        <p className="text-xs text-slate-500">0 = sem limite. O limite só impede emparelhar tablets novos: os que já estão activos continuam.</p>
      )}

      {aparelhos.erro && <Alerta tipo="erro">{aparelhos.erro}</Alerta>}
      {!aparelhos.dados && !aparelhos.erro && <Carregando />}
      {aparelhos.dados?.length === 0 && <p className="text-sm text-slate-500">Nenhum tablet emparelhado com a app nova.</p>}
      {!!aparelhos.dados?.length && (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="text-slate-600">
              <tr className="border-b border-slate-200">
                <th scope="col" className="py-2 pr-3">Aparelho</th>
                <th scope="col" className="py-2 pr-3">Estado</th>
                <th scope="col" className="py-2 pr-3">Último sinal</th>
                <th scope="col" className="py-2 pr-3">Zonas</th>
                <th scope="col" className="py-2 text-right"><span className="sr-only">Acções</span></th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {aparelhos.dados.map((a) => (
                <tr key={a.id}>
                  <td className="py-2 pr-3">
                    <span className="font-medium">{a.nome}</span>
                    <span className="block text-xs text-slate-500">
                      {[a.modelo, a.versaoApp && `app ${a.versaoApp}`, `posto ${a.posto}`].filter(Boolean).join(' · ')}
                    </span>
                    {desactualizado(a) && (
                      <span className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs">
                        {a.actualizarPedidoEmUtc ? <>
                          <Etiqueta cor="azul">À espera do tablet</Etiqueta>
                          <button type="button" className="underline" aria-label={`Cancelar a actualização de ${a.nome}`} disabled={!podeGravar}
                            onClick={() => void executar(() => api.post(`/api/configuracoes/postos/aparelhos/${a.id}/cancelar-actualizacao`), 'Actualização cancelada.')}>Cancelar</button>
                        </> : <Etiqueta cor="amarelo">App desactualizada</Etiqueta>}
                        {!actualizaDaqui(a) && <span className="text-slate-500">Troque-a à mão, pelo QR code.</span>}
                        {a.actualizarErro && <span className="basis-full text-red-700">Não actualizou: {a.actualizarErro}</span>}
                      </span>
                    )}
                  </td>
                  <td className="py-2 pr-3">
                    {a.estado === 'Bloqueado'
                      ? <><Etiqueta cor="vermelho">Bloqueado</Etiqueta>
                        <span className="block text-xs text-slate-500">
                          {a.bloqueadoEmUtc && formatarDataHora(a.bloqueadoEmUtc)}{a.bloqueadoPor && ` por ${a.bloqueadoPor}`}{a.motivoBloqueio && `: ${a.motivoBloqueio}`}
                        </span></>
                      : a.online ? <Etiqueta cor="verde">Online</Etiqueta> : <Etiqueta cor="cinza">Offline</Etiqueta>}
                  </td>
                  <td className="py-2 pr-3 text-slate-600">
                    {a.vistoEmUtc ? haQuanto(a.vistoEmUtc) : '—'}
                    {(a.vistoPor || a.vistoEndereco) && <span className="block text-xs text-slate-500">{[a.vistoPor, a.vistoEndereco].filter(Boolean).join(' · ')}</span>}
                  </td>
                  <td className="py-2 pr-3 text-slate-600">{nomesZonas(a.zonas)}</td>
                  <td className="py-2 text-right">
                    <div className="flex justify-end gap-1">
                      {actualizaDaqui(a) && !a.actualizarPedidoEmUtc && (
                        <button type="button" className="btn-icone" title="Actualizar a app" aria-label={`Actualizar a app de ${a.nome}`} disabled={!podeGravar} onClick={() => void pedirActualizacao([a.id])}>
                          <Download className="h-4 w-4" />
                        </button>
                      )}
                      <button type="button" className="btn-icone" title="Nome e zonas" aria-label={`Editar ${a.nome}`} disabled={!podeGravar} onClick={() => setEditar(a)}>
                        <Pencil className="h-4 w-4" />
                      </button>
                      {a.estado === 'Bloqueado'
                        ? <button type="button" className="btn-icone" title="Desbloquear" aria-label={`Desbloquear ${a.nome}`} disabled={!podeGravar}
                          onClick={() => void executar(() => api.post(`/api/configuracoes/postos/aparelhos/${a.id}/desbloquear`), `${a.nome} desbloqueado.`)}>
                          <LockOpen className="h-4 w-4" />
                        </button>
                        : <button type="button" className="btn-icone text-red-700" title="Bloquear" aria-label={`Bloquear ${a.nome}`} disabled={!podeGravar} onClick={() => bloquear(a)}>
                          <Ban className="h-4 w-4" />
                        </button>}
                      <button type="button" className="btn-icone" title="Retirar da lista" aria-label={`Retirar ${a.nome}`} disabled={!podeGravar}
                        onClick={() => window.confirm(`Retirar «${a.nome}» da lista? Deixa de funcionar; para voltar, emparelha-se de novo com o código do posto.`)
                          && void executar(() => api.post(`/api/configuracoes/postos/aparelhos/${a.id}/remover`), `${a.nome} retirado.`)}>
                        <Trash2 className="h-4 w-4" />
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p className="text-xs text-slate-500">
        Um tablet perdido ou roubado: bloqueie-o aqui (os outros continuam). Tablets com a app antiga não aparecem nesta lista: instale a app nova e emparelhe-os de novo.
      </p>

      {editar && (
        <EditarAparelho aparelho={editar} zonas={zonas.dados ?? []}
          aoFechar={(gravado) => { setEditar(null); if (gravado) void aparelhos.recarregar() }} />
      )}
    </div>
  )
}

function EditarAparelho({ aparelho, zonas, aoFechar }: { aparelho: Aparelho; zonas: Zona[]; aoFechar: (gravado?: boolean) => void }) {
  const avisos = useAvisos()
  const [nome, setNome] = useState(aparelho.nome)
  const [escolhidas, setEscolhidas] = useState<number[]>(aparelho.zonas)
  const [aGuardar, setAGuardar] = useState(false)
  const alternar = (id: number) => setEscolhidas((z) => (z.includes(id) ? z.filter((x) => x !== id) : [...z, id]))

  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put(`/api/configuracoes/postos/aparelhos/${aparelho.id}`, { nome: nome.trim(), zonas: escolhidas })
      avisos.sucesso('Tablet actualizado.')
      aoFechar(true)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={`Tablet ${aparelho.nome}`} aoFechar={() => aoFechar()}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || nome.trim().length < 2} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="space-y-3">
        <div>
          <label htmlFor="aparelhoNome" className="rotulo">Nome</label>
          <input id="aparelhoNome" className="campo" maxLength={60} value={nome} onChange={(e) => setNome(e.target.value)} />
          <p className="mt-1 text-xs text-slate-500">Ex.: Tablet Sala 1, Telemóvel do Carlos.</p>
        </div>
        <fieldset>
          <legend className="rotulo">Zonas de mesas neste tablet</legend>
          <div className="grid gap-1 sm:grid-cols-2">
            {zonas.filter((z) => z.activo || escolhidas.includes(z.id)).map((z) => (
              <label key={z.id} className="flex min-h-10 items-center gap-2 text-sm">
                <input type="checkbox" className="h-4 w-4" checked={escolhidas.includes(z.id)} onChange={() => alternar(z.id)} /> {z.nome}
              </label>
            ))}
          </div>
          <p className="mt-1 text-xs text-slate-500">Nenhuma escolhida = as zonas do posto. O tablet só vê e abre contas nas mesas destas zonas.</p>
        </fieldset>
      </div>
    </Modal>
  )
}
