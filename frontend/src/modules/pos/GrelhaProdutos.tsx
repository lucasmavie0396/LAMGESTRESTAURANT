import { Alerta, Etiqueta, Vazio } from '../../components/ui'
import type { Categoria, Produto, StockPos } from '../../types/api'
import type { PromocaoProdutoAgora } from '../../types/catalogo'
import { formatarMoeda } from '../../utils/formatar'

/** Categorias, subcategorias e botões dos produtos do POS. */
export function GrelhaProdutos({ categorias, categoriaId, aoMudarCategoria, produtos, aCarregar, erro, semEscolha, desactivada, stock, promocaoDe, precoDe, aoEscolher }: {
  categorias: Categoria[]
  /** undefined = nenhuma escolhida (a grelha abre vazia); null = «Todas». */
  categoriaId: number | null | undefined
  aoMudarCategoria: (id: number | null) => void
  produtos: Produto[]
  aCarregar: boolean
  erro: string | null
  semEscolha: boolean
  desactivada: boolean
  /** null = o stock não aparece nos botões (Configurações → Documentos e POS). */
  stock: StockPos[] | null
  promocaoDe: (p: Produto) => PromocaoProdutoAgora | undefined
  precoDe: (p: Produto) => number
  aoEscolher: (p: Produto) => void
}) {
  const stockPorProduto = new Map((stock ?? []).map((s) => [s.produtoId, s]))
  // Categorias principais nos separadores; as subcategorias da escolhida aparecem por baixo.
  // Categorias só de stock (matérias-primas) e as subcategorias delas não aparecem no POS.
  const ocultas = new Set(categorias.filter((c) => c.ocultaNoPos).map((c) => c.id))
  const categoriasPos = categorias.filter((c) => !ocultas.has(c.id) && !(c.categoriaPaiId && ocultas.has(c.categoriaPaiId)))
  const principaisPos = categoriasPos.filter((c) => !c.categoriaPaiId)
  const seleccionada = categorias.find((c) => c.id === categoriaId)
  const principalSeleccionada = seleccionada ? seleccionada.categoriaPaiId ?? seleccionada.id : null
  const subcategoriasPos = categoriasPos.filter((c) => c.categoriaPaiId === principalSeleccionada)
  const corCategoria = (id: number) => categorias.find((c) => c.id === id)?.cor ?? '#2563EB'

  return (
    <>
      <div className="flex gap-2 overflow-x-auto pb-1" role="tablist" aria-label="Categorias">
        <button type="button" role="tab" aria-selected={categoriaId === null} onClick={() => aoMudarCategoria(null)}
          className={`min-h-11 shrink-0 rounded-full px-4 text-sm font-medium ${categoriaId === null ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>
          Todas
        </button>
        {principaisPos.map((c) => (
          <button key={c.id} type="button" role="tab" aria-selected={principalSeleccionada === c.id} onClick={() => aoMudarCategoria(c.id)}
            className={`min-h-11 shrink-0 rounded-full px-4 text-sm font-medium ${principalSeleccionada === c.id ? 'text-white' : 'bg-superficie ring-1 ring-slate-300'}`}
            style={principalSeleccionada === c.id ? { backgroundColor: c.cor ?? '#2563EB' } : undefined}>
            {c.nome}
          </button>
        ))}
      </div>
      {subcategoriasPos.length > 0 && principalSeleccionada !== null && (
        <div className="-mt-1 flex gap-2 overflow-x-auto pb-1" role="tablist" aria-label="Subcategorias">
          <button type="button" role="tab" aria-selected={categoriaId === principalSeleccionada} onClick={() => aoMudarCategoria(principalSeleccionada)}
            className={`min-h-9 shrink-0 rounded-full px-3 text-xs font-medium ${categoriaId === principalSeleccionada ? 'bg-slate-800 text-superficie' : 'bg-superficie ring-1 ring-slate-300'}`}>
            Todas
          </button>
          {subcategoriasPos.map((c) => (
            <button key={c.id} type="button" role="tab" aria-selected={categoriaId === c.id} onClick={() => aoMudarCategoria(c.id)}
              className={`min-h-9 shrink-0 rounded-full px-3 text-xs font-medium ${categoriaId === c.id ? 'text-white' : 'bg-superficie ring-1 ring-slate-300'}`}
              style={categoriaId === c.id ? { backgroundColor: c.cor ?? '#2563EB' } : undefined}>
              {c.nome}
            </button>
          ))}
        </div>
      )}

      {erro && <Alerta tipo="erro">{erro}</Alerta>}
      {/* Colunas pelo espaço realmente disponível (menu recolhido, painel do pedido), não pela largura do ecrã. */}
      <div className="grid min-h-0 flex-1 auto-rows-min grid-cols-[repeat(auto-fill,minmax(8.5rem,1fr))] gap-2 overflow-y-auto tactil:grid-cols-[repeat(auto-fill,minmax(9.5rem,1fr))] tactil:gap-3">
        {produtos.length === 0 && !aCarregar && (
          <div className="col-span-full"><Vazio texto={semEscolha ? 'Escolha uma categoria (ou pesquise) para ver os produtos.' : 'Sem produtos activos nesta categoria.'} /></div>
        )}
        {produtos.map((pr) => (
          <button key={pr.id} type="button" onClick={() => aoEscolher(pr)} disabled={desactivada || !pr.disponivel}
            className="relative flex min-h-24 flex-col justify-between rounded-xl border-l-8 bg-superficie p-3 text-left shadow-sm ring-1 ring-slate-200 transition hover:shadow active:scale-[0.98] disabled:opacity-50 tactil:min-h-28 tactil:text-lg"
            style={{ borderLeftColor: corCategoria(pr.categoriaId) }}>
            {pr.imagemUrl && <img src={pr.imagemUrl} alt="" loading="lazy" className="mb-2 h-20 w-full rounded-md object-cover" />}
            {promocaoDe(pr) && <span className="absolute right-1 top-1 rounded bg-amber-500 px-1.5 py-0.5 text-xs font-bold text-white" title={promocaoDe(pr)!.nome}>Promo</span>}
            <span className="font-medium leading-tight">{pr.nome}</span>
            <span className="mt-2 font-semibold text-primaria-700 tabular-nums">{formatarMoeda(precoDe(pr))}</span>
            {stockPorProduto.get(pr.id) && (() => {
              const s = stockPorProduto.get(pr.id)!
              const cor = s.quantidade <= 0 ? 'bg-red-100 text-red-800' : s.baixo ? 'bg-amber-100 text-amber-800' : 'bg-slate-100 text-slate-700'
              return (
                <span className={`mt-1 self-start rounded px-1.5 py-0.5 text-xs font-medium tabular-nums ${cor}`} data-testid="stock-produto">
                  Stock: {s.quantidade.toLocaleString('pt-PT', { maximumFractionDigits: 3 })}
                </span>
              )
            })()}
            {!pr.disponivel && <span className="absolute right-2 top-2"><Etiqueta cor="amarelo">Esgotado</Etiqueta></span>}
          </button>
        ))}
      </div>
    </>
  )
}
