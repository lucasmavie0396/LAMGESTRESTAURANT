import { useState } from 'react'
import { CornerDownRight, Loader2, Pencil, Plus, Power, Printer, Trash2 } from 'lucide-react'
import { api, ErroApi } from '../../api/cliente'
import { Alerta, Carregando, Confirmacao, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Categoria, EstacaoPreparacao, ImpressoraTalao, Terminal } from '../../types/api'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista } from '../../utils/exportarLista'
import { COLUNAS_CATEGORIAS } from '../../utils/colunasListas'

type Edicao = { categoria?: Categoria; paiId?: number }

/** Impressora que os produtos da categoria usam: a própria ou, numa subcategoria, a da categoria principal. */
function impressoraEfectiva(c: Categoria, todas: Categoria[]): { nome: string; herdada: boolean } | null {
  if (c.impressoraNome) return { nome: c.impressoraNome, herdada: false }
  const pai = todas.find((p) => p.id === c.categoriaPaiId)
  return pai?.impressoraNome ? { nome: pai.impressoraNome, herdada: true } : null
}

export function Categorias({ podeGerir }: { podeGerir: boolean }) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const { dados: categorias, erro, recarregar } = useDados(() => api.get<Categoria[]>('/api/categorias?incluirInactivas=true'), [])
  const { dados: estacoes, recarregar: recarregarEstacoes } = useDados(() => api.get<EstacaoPreparacao[]>('/api/catalogo/estacoes'), [])
  const { dados: impressoras } = useDados(() => api.get<ImpressoraTalao[]>('/api/catalogo/impressoras'), [])
  // Postos (para escolher onde cada categoria aparece no POS); só para quem gere.
  const { dados: terminais } = useDados(() => (podeGerir ? api.get<Terminal[]>('/api/terminais?incluirInactivos=true') : Promise.resolve([] as Terminal[])), [podeGerir])
  const nomesPostos = (ids: number[]) => {
    const nomes = ids.map((id) => terminais?.find((t) => t.id === id)?.nome ?? `#${id}`)
    return nomes.length <= 2 ? nomes.join(', ') : `${nomes.length} postos`
  }
  const [editar, setEditar] = useState<Edicao | null>(null)
  const [apagar, setApagar] = useState<Categoria | null>(null)

  const principais = categorias?.filter((c) => !c.categoriaPaiId) ?? []
  const filhas = (id: number) => categorias?.filter((c) => c.categoriaPaiId === id) ?? []

  const alterarActiva = async (c: Categoria) => {
    try {
      await api.post(`/api/categorias/${c.id}/activo`, { activo: !c.activo })
      avisos.sucesso(c.activo ? 'Categoria desactivada.' : 'Categoria activada.')
      await recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const linha = (c: Categoria, nivel: number) => {
    const impressora = impressoraEfectiva(c, categorias ?? [])
    return (
      <li key={c.id} className={`flex min-h-12 items-center gap-3 px-4 py-1 ${nivel > 0 ? 'bg-slate-50/60 pl-10' : ''} ${c.activo ? '' : 'opacity-60'}`}>
        {nivel > 0 && <CornerDownRight className="h-4 w-4 shrink-0 text-slate-400" aria-hidden />}
        <span className="h-4 w-4 shrink-0 rounded" style={{ backgroundColor: c.cor ?? '#cbd5e1' }} aria-hidden />
        <div className="min-w-0 flex-1">
          <p className={nivel > 0 ? 'font-medium' : 'font-semibold'}>{c.nome}</p>
          <p className="flex flex-wrap items-center gap-x-2 text-xs text-slate-500">
            <span>{c.numeroProdutosActivos} produtos activos</span>
            {nivel === 0 && filhas(c.id).length > 0 && <span>· {filhas(c.id).length} subcategorias</span>}
            {c.estacaoPreparacaoNome && <span>· estação: {c.estacaoPreparacaoNome}</span>}
            <span className="inline-flex items-center gap-1">
              · <Printer className="h-3 w-3" aria-hidden />
              {impressora ? `${impressora.nome}${impressora.herdada ? ' (da categoria principal)' : ''}` : 'regras automáticas'}
            </span>
          </p>
        </div>
        {c.ocultaNoPos && <Etiqueta cor="amarelo">Só stock · não aparece no POS</Etiqueta>}
        {!c.ocultaNoPos && !!c.postos?.length && <Etiqueta cor="azul">Só em: {nomesPostos(c.postos)}</Etiqueta>}
        {!c.activo && <Etiqueta cor="cinza">Inactiva</Etiqueta>}
        {podeGerir && (
          <>
            {nivel === 0 && c.activo && (
              <button type="button" className="btn-secundario min-h-9 px-2 text-xs" disabled={!podeGravar} onClick={() => setEditar({ paiId: c.id })}
                aria-label={`Nova subcategoria de ${c.nome}`}>
                <Plus className="h-3.5 w-3.5" aria-hidden /> Subcategoria
              </button>
            )}
            <button type="button" className="btn-icone" aria-label={`Editar ${c.nome}`} title="Editar" disabled={!podeGravar} onClick={() => setEditar({ categoria: c })}>
              <Pencil className="h-4 w-4" />
            </button>
            <button type="button" className="btn-icone" aria-label={`${c.activo ? 'Desactivar' : 'Activar'} ${c.nome}`} title={c.activo ? 'Desactivar' : 'Activar'}
              disabled={!podeGravar} onClick={() => void alterarActiva(c)}>
              <Power className={`h-4 w-4 ${c.activo ? 'text-red-600' : 'text-green-700'}`} />
            </button>
            <button type="button" className="btn-icone" aria-label={`Apagar ${c.nome}`} title="Apagar" disabled={!podeGravar} onClick={() => setApagar(c)}>
              <Trash2 className="h-4 w-4 text-red-600" />
            </button>
          </>
        )}
      </li>
    )
  }

  return (
    <div className="cartao">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 p-4">
        <p className="max-w-3xl text-sm text-slate-600">
          As categorias organizam os botões do POS (ex.: <strong>Bebidas</strong> com as subcategorias <strong>Cervejas</strong>, <strong>Vinhos</strong>, <strong>Cidras</strong>)
          e definem a impressora onde saem os pedidos: uma subcategoria sem impressora usa a da categoria principal.
        </p>
        <div className="flex gap-2">
          <ExportarLista desactivado={!categorias} obter={async () => montarLista('categorias', 'Categorias', [], COLUNAS_CATEGORIAS, categorias ?? [])} />
          {podeGerir && (
            <button type="button" className="btn-primario" onClick={() => setEditar({})} disabled={!podeGravar}>
              <Plus className="h-4 w-4" aria-hidden /> Nova categoria
            </button>
          )}
        </div>
      </div>
      {erro && <div className="p-4"><Alerta tipo="erro">{erro}</Alerta></div>}
      {!categorias && !erro && <Carregando />}
      {categorias?.length === 0 && <Vazio texto="Ainda não há categorias." />}
      {categorias && categorias.length > 0 && (
        <ul className="divide-y divide-slate-100">
          {principais.flatMap((c) => [linha(c, 0), ...filhas(c.id).map((f) => linha(f, 1))])}
        </ul>
      )}

      {editar && categorias && (
        <EditorCategoria
          categoria={editar.categoria}
          paiInicial={editar.paiId}
          principais={principais.filter((p) => p.activo && p.id !== editar.categoria?.id)}
          temSubcategorias={!!editar.categoria && filhas(editar.categoria.id).length > 0}
          estacoes={estacoes ?? []}
          impressoras={impressoras ?? []}
          terminais={terminais ?? null}
          aoCriarEstacao={recarregarEstacoes}
          aoFechar={() => setEditar(null)}
          aoGuardar={async () => {
            setEditar(null)
            await recarregar()
          }}
        />
      )}
      {apagar && categorias && (
        <ApagarCategoria categoria={apagar} todas={categorias} subcategorias={filhas(apagar.id)} aoFechar={() => setApagar(null)}
          aoApagar={async () => { setApagar(null); await recarregar() }} />
      )}
    </div>
  )
}

function EditorCategoria({
  categoria,
  paiInicial,
  principais,
  temSubcategorias,
  estacoes,
  impressoras,
  terminais,
  aoCriarEstacao,
  aoFechar,
  aoGuardar,
}: {
  categoria?: Categoria
  paiInicial?: number
  principais: Categoria[]
  temSubcategorias: boolean
  estacoes: EstacaoPreparacao[]
  impressoras: ImpressoraTalao[]
  /** Null enquanto carrega (ou sem acesso): os postos da categoria não se alteram. */
  terminais: Terminal[] | null
  aoCriarEstacao: () => Promise<void>
  aoFechar: () => void
  aoGuardar: () => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const paiDaNova = principais.find((p) => p.id === paiInicial)
  const [nome, setNome] = useState(categoria?.nome ?? '')
  const [paiId, setPaiId] = useState(categoria?.categoriaPaiId?.toString() ?? paiInicial?.toString() ?? '')
  const [estacaoId, setEstacaoId] = useState(categoria?.estacaoPreparacaoId?.toString() ?? paiDaNova?.estacaoPreparacaoId?.toString() ?? '')
  const [impressoraId, setImpressoraId] = useState(categoria?.impressoraId?.toString() ?? '')
  const [novaEstacao, setNovaEstacao] = useState('')
  const [cor, setCor] = useState(categoria?.cor ?? paiDaNova?.cor ?? '#2563EB')
  const [ordem, setOrdem] = useState(categoria?.ordem ?? 0)
  const [ocultaNoPos, setOcultaNoPos] = useState(categoria?.ocultaNoPos ?? false)
  const [postos, setPostos] = useState<number[]>(categoria?.postos ?? [])
  const alternarPosto = (id: number) => setPostos((e) => (e.includes(id) ? e.filter((x) => x !== id) : [...e, id]))
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)

  const pai = principais.find((p) => String(p.id) === paiId)
  const titulo = categoria ? `Editar ${categoria.nome}` : pai ? `Nova subcategoria de ${pai.nome}` : 'Nova categoria'

  const criarEstacao = async () => {
    try {
      const e = await api.post<EstacaoPreparacao>('/api/catalogo/estacoes', { nome: novaEstacao })
      await aoCriarEstacao()
      setEstacaoId(e.id.toString())
      setNovaEstacao('')
    } catch (e) {
      setErro(mensagemErro(e))
    }
  }

  const guardar = async () => {
    if (!nome.trim()) {
      setErro('Indique o nome da categoria.')
      return
    }
    setErro(null)
    setAGuardar(true)
    const corpo = {
      nome: nome.trim(),
      descricao: null,
      categoriaPaiId: paiId ? Number(paiId) : null,
      estacaoPreparacaoId: estacaoId ? Number(estacaoId) : null,
      cor,
      ordem,
      impressoraId: impressoraId ? Number(impressoraId) : null,
      ocultaNoPos,
      postos: terminais ? postos : null,
    }
    try {
      if (categoria) await api.put(`/api/categorias/${categoria.id}`, corpo)
      else await api.post('/api/categorias', corpo)
      avisos.sucesso(categoria ? 'Categoria actualizada.' : pai ? 'Subcategoria criada.' : 'Categoria criada.')
      aoGuardar()
    } catch (e) {
      setErro(e instanceof ErroApi ? e.message : 'Não foi possível guardar a categoria.')
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal
      titulo={titulo}
      aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            Guardar
          </button>
        </>
      }
    >
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div>
          <label htmlFor="nomeCategoria" className="rotulo">Nome</label>
          <input id="nomeCategoria" className="campo" value={nome} maxLength={100} onChange={(e) => setNome(e.target.value)}
            placeholder={pai ? 'Ex.: Cervejas, Vinhos, Cidras' : 'Ex.: Bebidas, Pratos, Sobremesas'} />
        </div>
        <div>
          <label htmlFor="paiCategoria" className="rotulo">Categoria principal</label>
          <select id="paiCategoria" className="campo" value={paiId} onChange={(e) => setPaiId(e.target.value)} disabled={temSubcategorias}>
            <option value="">— Nenhuma (é uma categoria principal) —</option>
            {principais.map((p) => (
              <option key={p.id} value={p.id}>{p.nome}</option>
            ))}
          </select>
          {temSubcategorias && <p className="mt-1 text-xs text-slate-500">Tem subcategorias: continua a ser uma categoria principal.</p>}
        </div>
        <div>
          {pai?.ocultaNoPos ? (
            <p className="text-sm text-slate-600">A categoria principal ({pai.nome}) é só de stock: esta subcategoria também não aparece no POS.</p>
          ) : (
            <label className="flex min-h-11 items-center gap-2 text-sm">
              <input type="checkbox" className="h-4 w-4" checked={ocultaNoPos} onChange={(e) => setOcultaNoPos(e.target.checked)} />
              Não mostrar no POS (só para os artigos de stock)
            </label>
          )}
          <p className="text-xs text-slate-500">Para agrupar matérias-primas (ex.: Carnes, Legumes) em Stock → Artigos, nas compras, nas fichas técnicas e na folha de contagem, sem aparecer na tela de vendas.</p>
        </div>
        {!ocultaNoPos && !pai?.ocultaNoPos && terminais && terminais.length > 0 && (
          <fieldset>
            <legend className="rotulo">Postos onde aparece no POS</legend>
            {pai?.postos?.length ? (
              <p className="mb-2 text-xs text-slate-500">
                A categoria principal ({pai.nome}) só aparece em {pai.postos.map((id) => terminais.find((t) => t.id === id)?.nome ?? `#${id}`).join(', ')}: esta subcategoria também fica limitada a esses postos.
              </p>
            ) : null}
            <div className="grid gap-2 sm:grid-cols-2">
              {terminais.filter((t) => t.activo || postos.includes(t.id)).map((t) => (
                <label key={t.id} className="flex min-h-11 items-center gap-3 rounded-lg px-2 ring-1 ring-slate-200">
                  <input type="checkbox" className="h-5 w-5" checked={postos.includes(t.id)} onChange={() => alternarPosto(t.id)} />
                  <span>{t.nome}{t.numero ? ` (posto ${t.numero})` : ''}{!t.activo && ' — inactivo'}</span>
                </label>
              ))}
            </div>
            <p className="mt-1 text-xs text-slate-500">
              Sem nenhum marcado, aparece em todos os postos. Nos outros postos a categoria e os produtos dela não aparecem nem se vendem;
              uma conta que já os tenha pode ser paga em qualquer posto.
            </p>
          </fieldset>
        )}
        <div>
          <label htmlFor="impressoraCategoria" className="rotulo">Impressora dos pedidos</label>
          <select id="impressoraCategoria" className="campo" value={impressoraId} onChange={(e) => setImpressoraId(e.target.value)}>
            <option value="">{pai ? `Da categoria principal${pai.impressoraNome ? ` (${pai.impressoraNome})` : ''}` : 'Regras automáticas (Bar para produtos de bar, Cozinha para os restantes)'}</option>
            {impressoras.filter((i) => i.activo || String(i.id) === impressoraId).map((i) => (
              <option key={i.id} value={i.id}>{i.nome} ({i.funcao === 'Producao' ? 'outro centro' : i.funcao})</option>
            ))}
          </select>
          <p className="mt-1 text-xs text-slate-500">
            {impressoras.length === 0
              ? 'Ainda não há impressoras de Bar/Cozinha: crie-as em Configurações → Impressoras.'
              : 'Os talões dos produtos desta categoria saem nesta impressora ao «Enviar» no POS (cada produto pode escolher outra).'}
          </p>
        </div>
        <div>
          <label htmlFor="estacaoCategoria" className="rotulo">Estação de preparação (filtro do ecrã da cozinha)</label>
          <select id="estacaoCategoria" className="campo" value={estacaoId} onChange={(e) => setEstacaoId(e.target.value)}>
            <option value="">— Nenhuma —</option>
            {estacoes.filter((e) => e.activo).map((e) => (
              <option key={e.id} value={e.id}>{e.nome}</option>
            ))}
          </select>
          <div className="mt-2 flex gap-2">
            <input className="campo" placeholder="Nova estação (ex.: Bar, Grelhados)" value={novaEstacao} onChange={(e) => setNovaEstacao(e.target.value)} aria-label="Nome da nova estação" />
            <button type="button" className="btn-secundario" onClick={() => void criarEstacao()} disabled={novaEstacao.trim().length < 2 || !podeGravar}>
              Criar
            </button>
          </div>
        </div>
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label htmlFor="corCategoria" className="rotulo">Cor no POS</label>
            <input id="corCategoria" type="color" className="campo h-11 p-1" value={cor} onChange={(e) => setCor(e.target.value.toUpperCase())} />
          </div>
          <div>
            <label htmlFor="ordemCategoria" className="rotulo">Ordem</label>
            <input id="ordemCategoria" type="number" min={0} max={9999} className="campo" value={ordem} onChange={(e) => setOrdem(Number(e.target.value) || 0)} />
          </div>
        </div>
      </div>
    </Modal>
  )
}

/**
 * Apagar uma categoria ou subcategoria: as subcategorias apagam-se primeiro; os produtos (activos e inactivos) passam para outra
 * categoria escolhida aqui. Os documentos de venda não mudam (guardam o produto, não a categoria).
 */
function ApagarCategoria({ categoria: c, todas, subcategorias, aoFechar, aoApagar }: {
  categoria: Categoria; todas: Categoria[]; subcategorias: Categoria[]; aoFechar: () => void; aoApagar: () => Promise<void>
}) {
  const avisos = useAvisos()
  const produtos = c.numeroProdutos ?? c.numeroProdutosActivos
  const [destino, setDestino] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aApagar, setAApagar] = useState(false)
  const nomeCompleto = (x: Categoria) => (x.categoriaPaiNome ? `${x.categoriaPaiNome} › ${x.nome}` : x.nome)
  const opcoes = todas.filter((x) => x.activo && x.id !== c.id).sort((a, b) => nomeCompleto(a).localeCompare(nomeCompleto(b), 'pt'))

  if (subcategorias.length > 0)
    return (
      <Modal titulo={`Apagar ${c.nome}`} aoFechar={aoFechar} rodape={<button type="button" className="btn-primario" onClick={aoFechar}>Fechar</button>}>
        <Alerta tipo="aviso">
          A categoria {c.nome} tem subcategorias ({subcategorias.map((s) => s.nome).join(', ')}): apague-as primeiro.
        </Alerta>
      </Modal>
    )

  const confirmar = async () => {
    if (produtos > 0 && !destino) return setErro('Escolha para que categoria passam os produtos.')
    setAApagar(true)
    try {
      await api.delete(`/api/categorias/${c.id}${destino ? `?moverPara=${destino}` : ''}`)
      avisos.sucesso(`Categoria ${c.nome} apagada.`)
      await aoApagar()
    } catch (e) {
      setErro(mensagemErro(e))
      setAApagar(false)
    }
  }

  return (
    <Confirmacao titulo={`Apagar ${c.categoriaPaiNome ? 'a subcategoria' : 'a categoria'} ${c.nome}?`} textoConfirmar="Apagar" perigo aProcessar={aApagar}
      aoCancelar={aoFechar} aoConfirmar={() => void confirmar()}
      mensagem={
        <div className="space-y-3">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          {produtos > 0 ? (
            <div>
              <label htmlFor="destinoProdutos" className="rotulo">Os {produtos} produto(s) desta categoria passam para</label>
              <select id="destinoProdutos" className="campo" value={destino} onChange={(e) => { setDestino(e.target.value); setErro(null) }}>
                <option value="">— escolha a categoria —</option>
                {opcoes.map((x) => <option key={x.id} value={x.id}>{nomeCompleto(x)}</option>)}
              </select>
            </div>
          ) : (
            <p>A categoria não tem produtos.</p>
          )}
          <p className="text-sm text-slate-600">Sai também dos menus e dos postos. As vendas já feitas não mudam. Fica registado na auditoria.</p>
        </div>
      } />
  )
}
