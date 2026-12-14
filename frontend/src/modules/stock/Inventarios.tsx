import { Fragment, useRef, useState } from 'react'
import { ClipboardCheck, Loader2, Plus, Printer, Trash2 } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { DialogoImprimir } from '../../components/DialogoImprimir'
import { ORDENS, type OrdemFolhaContagem } from '../../utils/folhaContagem'
import { Alerta, Carregando, Confirmacao, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Armazem, Artigo, Inventario, InventarioLinha, InventarioResumo, Pagina, TipoArtigo } from '../../types/api'
import { formatarDataHora } from '../../utils/formatar'
import { NOME_TIPO_ARTIGO, n3 } from './comum'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista } from '../../utils/exportarLista'
import { COLUNAS_INVENTARIOS } from '../../utils/colunasListas'

const SEM_CATEGORIA = '__sem__'
const FRASE_ZERAR = 'ZERAR'
const ORDEM_TIPO: TipoArtigo[] = ['Ingrediente', 'Revenda', 'Consumivel']

export function Inventarios({ armazens }: { armazens: Armazem[] }) {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const lista = useDados(() => api.get<InventarioResumo[]>('/api/stock/inventarios'), [])
  const [aberto, setAberto] = useState<number | null>(null)
  const [novo, setNovo] = useState(false)
  const activos = armazens.filter((a) => a.activo)
  const [armazemId, setArmazemId] = useState(activos.find((a) => a.principal)?.id ?? activos[0]?.id ?? 0)
  const [aCriar, setACriar] = useState(false)
  const [zerar, setZerar] = useState(false)
  const [todos, setTodos] = useState(false)
  const [frase, setFrase] = useState('')
  const zerarConfirmado = !zerar || frase.trim().toUpperCase() === FRASE_ZERAR

  const criar = async () => {
    setACriar(true)
    try {
      const inv = await api.post<Inventario>('/api/stock/inventarios', { armazemId, observacoes: null, zerar, vazio: !zerar && !todos })
      setNovo(false)
      setZerar(false)
      setTodos(false)
      setFrase('')
      await lista.recarregar()
      setAberto(inv.id)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setACriar(false)
    }
  }

  return (
    <div className="cartao">
      <div className="flex items-center justify-between border-b border-slate-200 p-4">
        <p className="text-sm text-slate-600">Contagem física: ao confirmar, o stock de cada artigo passa a ser a quantidade contada.</p>
        <div className="flex gap-2">
        <ExportarLista desactivado={!lista.dados} obter={async () => montarLista('inventarios', 'Inventários', [], COLUNAS_INVENTARIOS, lista.dados ?? [])} />
        {tem('stock.ajustar') && (
          <button type="button" className="btn-primario" onClick={() => setNovo(true)} disabled={!podeGravar}>
            <Plus className="h-4 w-4" aria-hidden /> Novo inventário
          </button>
        )}
        </div>
      </div>
      {lista.erro && <div className="p-4"><Alerta tipo="erro">{lista.erro}</Alerta></div>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <Vazio texto="Ainda não foram feitos inventários." />}
      {lista.dados && lista.dados.length > 0 && (
        <ul className="divide-y divide-slate-100">
          {lista.dados.map((i) => (
            <li key={i.id}>
              <button type="button" className="flex min-h-14 w-full items-center gap-3 px-4 text-left hover:bg-slate-50" onClick={() => setAberto(i.id)}>
                <ClipboardCheck className="h-5 w-5 text-slate-500" aria-hidden />
                <span className="flex-1">
                  <span className="font-medium">Inventário n.º {i.id} · {i.armazem}</span>
                  <span className="block text-xs text-slate-500">
                    Aberto em {formatarDataHora(i.criadoEmUtc)}{i.confirmadoEmUtc && ` · confirmado em ${formatarDataHora(i.confirmadoEmUtc)}`} · {i.linhas} artigos · {i.comDiferenca} com diferença
                  </span>
                </span>
                <Etiqueta cor={i.estado === 'Aberto' ? 'amarelo' : i.estado === 'Confirmado' ? 'verde' : 'cinza'}>{i.estado}</Etiqueta>
              </button>
            </li>
          ))}
        </ul>
      )}

      {novo && (
        <Modal titulo="Novo inventário" aoFechar={() => setNovo(false)}
          rodape={<>
            <button type="button" className="btn-secundario" onClick={() => setNovo(false)}>Cancelar</button>
            <button type="button" className={zerar ? 'btn-perigo' : 'btn-primario'} onClick={() => void criar()} disabled={aCriar || !podeGravar || !zerarConfirmado}>
              {aCriar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} {zerar ? 'Abrir inventário a zero' : 'Abrir inventário'}
            </button>
          </>}>
          <label htmlFor="armInv" className="rotulo">Armazém</label>
          <select id="armInv" className="campo" value={armazemId} onChange={(e) => setArmazemId(Number(e.target.value))}>
            {activos.map((a) => <option key={a.id} value={a.id}>{a.nome}</option>)}
          </select>
          <p className="mt-2 text-sm text-slate-600">
            {zerar || todos ? 'É criada uma folha com todos os artigos activos e o saldo actual.' : 'A lista começa vazia: acrescente cada artigo à medida que o conta. Ao confirmar, só os artigos da lista são acertados.'}
            {' '}Só pode haver um inventário aberto por armazém.
          </p>
          {!zerar && (
            <label className="mt-4 flex items-start gap-2 text-sm">
              <input type="checkbox" className="mt-0.5 h-4 w-4" checked={todos} onChange={(e) => setTodos(e.target.checked)} />
              <span><span className="font-medium">Trazer todos os artigos activos</span>
                <span className="block text-slate-600">A folha abre já com todos os artigos e o saldo actual (útil para imprimir a folha e contar em papel).</span></span>
            </label>
          )}
          <label className="mt-4 flex items-start gap-2 text-sm">
            <input type="checkbox" className="mt-0.5 h-4 w-4" checked={zerar} onChange={(e) => { setZerar(e.target.checked); setFrase('') }} />
            <span><span className="font-medium">Inventário a zero (zerar todo o stock deste armazém)</span>
              <span className="block text-slate-600">Todas as contagens começam em 0, incluindo os artigos inactivos que ainda têm saldo. Ao confirmar, o stock deste armazém fica todo a zero.</span></span>
          </label>
          {zerar && (
            <div className="mt-3 space-y-2">
              <Alerta tipo="aviso">
                O stock só muda quando confirmar o inventário; até lá pode corrigir contagens ou cancelá-lo. Fica registado nos movimentos de stock e na auditoria.
                {activos.length > 1 && ' Para zerar outros armazéns, abra um inventário a zero em cada um.'}
              </Alerta>
              <label htmlFor="fraseZerar" className="rotulo">Para continuar, escreva {FRASE_ZERAR}</label>
              <input id="fraseZerar" className="campo" value={frase} onChange={(e) => setFrase(e.target.value)} autoComplete="off" />
            </div>
          )}
        </Modal>
      )}
      {aberto !== null && <DetalheInventario id={aberto} aoFechar={() => { setAberto(null); void lista.recarregar() }} />}
    </div>
  )
}

function DetalheInventario({ id, aoFechar }: { id: number; aoFechar: () => void }) {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const inv = useDados(() => api.get<Inventario>(`/api/stock/inventarios/${id}`), [id])
  const [contagens, setContagens] = useState<Record<number, string>>({})
  const [confirmar, setConfirmar] = useState<'confirmar' | 'cancelar' | null>(null)
  const [aGravar, setAGravar] = useState(false)
  const [filtro, setFiltro] = useState('')
  const [imprimir, setImprimir] = useState(false)
  const [categoria, setCategoria] = useState('')
  const [ordem, setOrdem] = useState<OrdemFolhaContagem>('Alfabetica')
  const [retirar, setRetirar] = useState<number | null>(null)

  const d = inv.dados
  const editavel = d?.estado === 'Aberto' && tem('stock.ajustar')
  const valor = (linhaId: number, original: number) => (contagens[linhaId] ?? String(original))
  const alteradas = Object.entries(contagens).filter(([, v]) => v.trim() !== '')

  const guardar = async () => {
    if (!d) return null
    const linhas = alteradas.map(([linhaId, v]) => ({ linhaId: Number(linhaId), quantidadeContada: Number(v) }))
    if (linhas.some((l) => !(l.quantidadeContada >= 0))) {
      avisos.erro('Há quantidades inválidas (têm de ser zero ou positivas).')
      return null
    }
    const r = await api.put<Inventario>(`/api/stock/inventarios/${id}/contagem`, { linhas, observacoes: null, rowVersion: d.rowVersion })
    setContagens({})
    inv.setDados(r)
    return r
  }

  const executar = async (accao: 'guardar' | 'confirmar' | 'cancelar') => {
    setAGravar(true)
    try {
      let actual = d
      if (alteradas.length > 0 && accao !== 'cancelar') actual = await guardar()
      if (!actual) return
      if (accao === 'confirmar') {
        await api.post(`/api/stock/inventarios/${id}/confirmar`, { rowVersion: actual.rowVersion })
        avisos.sucesso('Inventário confirmado. O stock foi acertado.')
        aoFechar()
      } else if (accao === 'cancelar') {
        await api.post(`/api/stock/inventarios/${id}/cancelar`, { rowVersion: actual.rowVersion })
        avisos.sucesso('Inventário cancelado.')
        aoFechar()
      } else avisos.sucesso('Contagem guardada.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
      await inv.recarregar()
    } finally {
      setAGravar(false)
      setConfirmar(null)
    }
  }

  /** Leva o cursor à contagem de uma linha que já está na lista. */
  const irParaLinha = (linhaId: number) => {
    setFiltro('')
    setCategoria('')
    setTimeout(() => {
      const campo = document.getElementById(`contado-${linhaId}`) as HTMLInputElement | null
      campo?.scrollIntoView?.({ block: 'center' })
      campo?.focus()
      campo?.select()
    }, 0)
  }

  const acrescentar = async (artigo: Artigo, quantidade: number) => {
    if (!d) return false
    const existente = d.linhas.find((l) => l.artigoId === artigo.id)
    if (existente) {
      avisos.erro(`O artigo «${artigo.nome}» já está na lista. Corrija a contagem na linha dele.`)
      irParaLinha(existente.id)
      return false
    }
    try {
      inv.setDados(await api.post<Inventario>(`/api/stock/inventarios/${id}/linhas`, { artigoId: artigo.id, quantidadeContada: quantidade, rowVersion: d.rowVersion }))
      return true
    } catch (e) {
      avisos.erro(mensagemErro(e))
      await inv.recarregar()
      return false
    }
  }

  const retirarLinha = async (linhaId: number) => {
    if (!d) return
    setAGravar(true)
    try {
      inv.setDados(await api.post<Inventario>(`/api/stock/inventarios/${id}/linhas/${linhaId}/retirar`, { rowVersion: d.rowVersion }))
      setContagens((c) => Object.fromEntries(Object.entries(c).filter(([k]) => Number(k) !== linhaId)))
    } catch (e) {
      avisos.erro(mensagemErro(e))
      await inv.recarregar()
    } finally {
      setAGravar(false)
      setRetirar(null)
    }
  }

  const categoriasDoInventario = [...new Set(d?.linhas.map((l) => l.categoria).filter((c): c is string => !!c) ?? [])].sort((a, b) => a.localeCompare(b, 'pt'))
  // Mesma ordem da folha de contagem: o que se escreve no ecrã segue a ordem do papel.
  const grupo = (l: InventarioLinha) =>
    ordem === 'Categoria' ? [l.categoria ?? 'Sem categoria', l.subcategoria].filter(Boolean).join(' › ')
      : ordem === 'Tipo' ? NOME_TIPO_ARTIGO[l.tipo ?? 'Ingrediente']
        : ordem === 'Localizacao' ? l.localizacao ?? 'Sem localização' : ''
  const semGrupo = (l: InventarioLinha) => (ordem === 'Categoria' ? !l.categoria : ordem === 'Localizacao' ? !l.localizacao : false)
  const linhas = (d?.linhas.filter((l) => (!filtro || l.artigo.toLowerCase().includes(filtro.toLowerCase()) || l.codigo.toLowerCase().includes(filtro.toLowerCase()))
    && (!categoria || (categoria === SEM_CATEGORIA ? !l.categoria : l.categoria === categoria))) ?? [])
    .sort((a, b) => ordem === 'Codigo' ? a.codigo.localeCompare(b.codigo)
      : Number(semGrupo(a)) - Number(semGrupo(b)) || (ordem === 'Tipo' ? ORDEM_TIPO.indexOf(a.tipo ?? 'Ingrediente') - ORDEM_TIPO.indexOf(b.tipo ?? 'Ingrediente') : 0)
        || (ordem === 'Categoria' ? (a.categoria ?? '').localeCompare(b.categoria ?? '', 'pt') || Number(!!a.subcategoria) - Number(!!b.subcategoria) : 0)
        || grupo(a).localeCompare(grupo(b), 'pt') || a.artigo.localeCompare(b.artigo, 'pt'))
  const comDiferenca = d?.linhas.filter((l) => Number(valor(l.id, l.quantidadeContada)) !== l.quantidadeSistema).length ?? 0

  return (
    <Modal titulo={d ? `Inventário n.º ${d.id} · ${d.armazem}` : 'Inventário'} aoFechar={aoFechar} largura="max-w-4xl"
      rodape={editavel ? <>
        <button type="button" className="btn-secundario text-red-700" onClick={() => setConfirmar('cancelar')} disabled={aGravar || !podeGravar}>Cancelar inventário</button>
        <button type="button" className="btn-secundario" onClick={() => void executar('guardar')} disabled={aGravar || !podeGravar || alteradas.length === 0}>Guardar contagem</button>
        <button type="button" className="btn-primario" onClick={() => setConfirmar('confirmar')} disabled={aGravar || !podeGravar || d?.linhas.length === 0}>
          {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Confirmar e acertar stock
        </button>
      </> : <button type="button" className="btn-primario" onClick={aoFechar}>Fechar</button>}>
      {inv.erro && <Alerta tipo="erro">{inv.erro}</Alerta>}
      {!d && !inv.erro && <Carregando />}
      {d && (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center gap-3 text-sm text-slate-600">
            <Etiqueta cor={d.estado === 'Aberto' ? 'amarelo' : d.estado === 'Confirmado' ? 'verde' : 'cinza'}>{d.estado}</Etiqueta>
            <span>Aberto por {d.criadoPor} em {formatarDataHora(d.criadoEmUtc)}</span>
            {d.confirmadoEmUtc && <span>· confirmado por {d.confirmadoPor} em {formatarDataHora(d.confirmadoEmUtc)}</span>}
            <span className="ml-auto">{comDiferenca} artigos com diferença</span>
            <button type="button" className="btn-secundario" onClick={() => setImprimir(true)}>
              <Printer className="h-4 w-4" aria-hidden /> Imprimir folha de contagem
            </button>
            {imprimir && <DialogoImprimir tipos={['FolhaContagem']} inventarioId={d.id} aoFechar={() => setImprimir(false)} />}
          </div>
          {editavel && <p className="text-xs text-slate-500">Saldo do sistema no momento em que o artigo entrou na lista; ao confirmar, a diferença é calculada contra o saldo nesse momento.</p>}
          {editavel && <AcrescentarArtigo armazemId={d.armazemId} desactivado={aGravar || !podeGravar} aoAcrescentar={acrescentar} />}
          <div className="grid gap-2 sm:grid-cols-3">
            <input type="search" className="campo" placeholder="Filtrar artigos…" value={filtro} onChange={(e) => setFiltro(e.target.value)} aria-label="Filtrar artigos" />
            <select className="campo" value={categoria} onChange={(e) => setCategoria(e.target.value)} aria-label="Categoria">
              <option value="">Todas as categorias</option>
              {categoriasDoInventario.map((c) => <option key={c} value={c}>{c}</option>)}
              <option value={SEM_CATEGORIA}>Sem categoria</option>
            </select>
            <select className="campo" value={ordem} onChange={(e) => setOrdem(e.target.value as OrdemFolhaContagem)} aria-label="Ordem dos artigos">
              {ORDENS.map((o) => <option key={o.valor} value={o.valor}>{o.rotulo}</option>)}
            </select>
          </div>
          {d.linhas.length === 0 && (
            <Vazio texto={editavel ? 'A lista está vazia. Procure um artigo acima para o acrescentar.' : 'Este inventário não tem artigos.'} />
          )}
          {d.linhas.length > 0 && <div className="max-h-[50vh] overflow-auto">
            <table className="w-full text-left text-sm">
              <thead className="sticky top-0 bg-superficie text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2">Artigo</th>
                  <th scope="col" className="py-2 text-right">Sistema</th>
                  <th scope="col" className="py-2 text-right">Contado</th>
                  <th scope="col" className="py-2 text-right">Diferença</th>
                  {editavel && <th scope="col" className="w-12 py-2"><span className="sr-only">Retirar</span></th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 tabular-nums">
                {linhas.map((l, i) => {
                  const contado = Number(valor(l.id, l.quantidadeContada))
                  const dif = Number.isFinite(contado) ? contado - l.quantidadeSistema : NaN
                  const titulo = grupo(l)
                  return (
                    <Fragment key={l.id}>
                    {titulo && (i === 0 || grupo(linhas[i - 1]) !== titulo) && (
                      <tr className="bg-slate-50"><th scope="colgroup" colSpan={editavel ? 5 : 4} className="py-1.5 pl-1 text-left text-xs font-semibold uppercase text-slate-600">{titulo}</th></tr>
                    )}
                    <tr>
                      <td className="py-1.5"><span className="font-medium">{l.artigo}</span> <span className="text-xs text-slate-500">{l.codigo}</span></td>
                      <td className="py-1.5 text-right">{n3.format(l.quantidadeSistema)} {l.unidade}</td>
                      <td className="py-1.5 pl-4 text-right">
                        {editavel ? (
                          <input id={`contado-${l.id}`} type="number" min={0} step="0.001" className="campo ml-auto w-32 text-right" aria-label={`Contado ${l.artigo}`}
                            value={valor(l.id, l.quantidadeContada)} onChange={(e) => setContagens((c) => ({ ...c, [l.id]: e.target.value }))} />
                        ) : `${n3.format(l.quantidadeContada)} ${l.unidade}`}
                      </td>
                      <td className={`py-1.5 text-right font-medium ${dif < 0 ? 'text-red-700' : dif > 0 ? 'text-green-700' : 'text-slate-400'}`}>
                        {Number.isFinite(dif) ? `${dif > 0 ? '+' : ''}${n3.format(dif)}` : '—'}
                      </td>
                      {editavel && (
                        <td className="py-1.5 text-right">
                          <button type="button" className="btn-icone text-red-700" aria-label={`Retirar ${l.artigo}`} title="Retirar da lista"
                            onClick={() => setRetirar(l.id)} disabled={aGravar || !podeGravar}>
                            <Trash2 className="h-4 w-4" aria-hidden />
                          </button>
                        </td>
                      )}
                    </tr>
                    </Fragment>
                  )
                })}
              </tbody>
            </table>
          </div>}
        </div>
      )}
      {retirar !== null && (
        <Confirmacao
          titulo="Retirar artigo"
          mensagem={<>Retirar «{d?.linhas.find((l) => l.id === retirar)?.artigo}» da lista deste inventário? O stock dele não é alterado.</>}
          textoConfirmar="Retirar"
          perigo
          aProcessar={aGravar}
          aoCancelar={() => setRetirar(null)}
          aoConfirmar={() => void retirarLinha(retirar)}
        />
      )}
      {confirmar && (
        <Confirmacao
          titulo={confirmar === 'confirmar' ? 'Confirmar inventário' : 'Cancelar inventário'}
          mensagem={confirmar === 'confirmar'
            ? <>O stock de {comDiferenca} artigo(s) vai ser acertado para as quantidades contadas. Esta operação não pode ser desfeita.</>
            : <>A contagem é descartada e o stock não é alterado.</>}
          textoConfirmar={confirmar === 'confirmar' ? 'Confirmar' : 'Cancelar inventário'}
          perigo={confirmar === 'cancelar'}
          aProcessar={aGravar}
          aoCancelar={() => setConfirmar(null)}
          aoConfirmar={() => void executar(confirmar)}
        />
      )}
    </Modal>
  )
}

/** Procura um artigo e acrescenta-o à lista com a quantidade contada (Enter acrescenta e volta à pesquisa). */
function AcrescentarArtigo({ armazemId, desactivado, aoAcrescentar }: {
  armazemId: number
  desactivado: boolean
  aoAcrescentar: (artigo: Artigo, quantidade: number) => Promise<boolean>
}) {
  const avisos = useAvisos()
  const [pesquisa, setPesquisa] = useState('')
  const [escolhido, setEscolhido] = useState<Artigo | null>(null)
  const [quantidade, setQuantidade] = useState('')
  const [aAcrescentar, setAAcrescentar] = useState(false)
  const campoPesquisa = useRef<HTMLInputElement>(null)
  const campoQuantidade = useRef<HTMLInputElement>(null)
  const atrasada = useAtraso(pesquisa)
  const resultados = useDados(
    () => (atrasada.trim() && !escolhido ? api.get<Pagina<Artigo>>('/api/stock/artigos' + query({ pesquisa: atrasada.trim(), activo: true, tamanho: 8 })) : Promise.resolve(null)),
    [atrasada, escolhido],
  )
  const saldo = (a: Artigo) => a.porArmazem.find((s) => s.armazemId === armazemId)?.quantidade ?? 0

  const escolher = (a: Artigo) => {
    setEscolhido(a)
    setPesquisa(a.nome)
    setTimeout(() => campoQuantidade.current?.focus(), 0)
  }

  const recomecar = () => {
    setEscolhido(null)
    setPesquisa('')
    setQuantidade('')
    setTimeout(() => campoPesquisa.current?.focus(), 0)
  }

  const acrescentar = async () => {
    if (!escolhido) return
    const valor = Number(quantidade.replace(',', '.'))
    if (quantidade.trim() === '' || !(valor >= 0)) {
      avisos.erro('Indique a quantidade contada (zero ou positiva).')
      campoQuantidade.current?.focus()
      return
    }
    setAAcrescentar(true)
    try {
      if (await aoAcrescentar(escolhido, valor)) recomecar()
    } finally {
      setAAcrescentar(false)
    }
  }

  return (
    <div className="flex flex-wrap items-end gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3">
      <div className="relative min-w-60 flex-1">
        <label htmlFor="invPesquisa" className="rotulo">Acrescentar artigo</label>
        <input id="invPesquisa" ref={campoPesquisa} type="search" className="campo" placeholder="Nome ou código…" autoComplete="off" autoFocus
          value={pesquisa} onChange={(e) => { setPesquisa(e.target.value); setEscolhido(null) }}
          onKeyDown={(e) => { if (e.key === 'Enter' && !escolhido && resultados.dados?.itens.length === 1) { e.preventDefault(); escolher(resultados.dados.itens[0]) } }} />
        {pesquisa.trim() && !escolhido && resultados.dados && (
          <ul className="absolute z-10 mt-1 max-h-64 w-full overflow-y-auto rounded-lg border border-slate-200 bg-superficie shadow-lg">
            {resultados.dados.itens.length === 0 && <li className="p-3 text-sm text-slate-500">Sem resultados.</li>}
            {resultados.dados.itens.map((a) => (
              <li key={a.id}>
                <button type="button" className="flex min-h-11 w-full items-center justify-between gap-3 px-3 text-left text-sm hover:bg-slate-50" onClick={() => escolher(a)}>
                  <span>{a.nome} <span className="text-xs text-slate-500">{a.codigo}</span></span>
                  <span className="whitespace-nowrap text-slate-500">{n3.format(saldo(a))} {a.unidade}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
      <div>
        <label htmlFor="invQuantidade" className="rotulo">Contado{escolhido ? ` (${escolhido.unidade})` : ''}</label>
        <input id="invQuantidade" ref={campoQuantidade} type="number" min={0} step="0.001" className="campo w-32 text-right" disabled={!escolhido}
          value={quantidade} onChange={(e) => setQuantidade(e.target.value)}
          onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); void acrescentar() } }} />
      </div>
      <button type="button" className="btn-primario" onClick={() => void acrescentar()} disabled={!escolhido || desactivado || aAcrescentar}>
        {aAcrescentar ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Plus className="h-4 w-4" aria-hidden />} Acrescentar
      </button>
    </div>
  )
}
