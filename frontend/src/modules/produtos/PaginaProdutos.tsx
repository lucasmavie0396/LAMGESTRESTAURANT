import { BotaoCamara } from '../../components/BotaoCamara'
import { useState } from 'react'
import { ArrowDown, ArrowUp, CircleSlash, FileSpreadsheet, Loader2, Pencil, Plus, Power, Search, Tag } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Confirmacao, Etiqueta, Modal, Paginacao, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Categoria, Pagina, Produto, TabelaPreco, TaxaImposto } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { P } from '../../utils/permissoes'
import { Acompanhamentos } from './Acompanhamentos'
import { Categorias } from './Categorias'
import { TabelasPreco } from './TabelasPreco'
import { Promocoes } from './Promocoes'
import { Menus } from '../menus/Menus'
import { FormularioProduto } from './FormularioProduto'
import { ImportarProdutos } from './ImportarProdutos'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista, obterTodasPaginas } from '../../utils/exportarLista'
import { COLUNAS_PRODUTOS } from '../../utils/colunasListas'

type Ordem = 'nome' | 'codigo' | 'preco' | 'categoria'
const TAMANHO = 25

export function PaginaProdutos() {
  const [separador, setSeparador] = useState<'produtos' | 'categorias' | 'acompanhamentos' | 'tabelas' | 'promocoes' | 'menus'>('produtos')
  const { tem } = useSessao()

  return (
    <div className="mx-auto max-w-7xl space-y-4">
      <h1 className="text-2xl font-semibold">Produtos</h1>
      <div className="flex gap-1 border-b border-slate-200" role="tablist">
        {(['produtos', 'categorias', 'acompanhamentos', 'tabelas', 'promocoes', 'menus'] as const).map((s) => (
          <button
            key={s}
            type="button"
            role="tab"
            aria-selected={separador === s}
            onClick={() => setSeparador(s)}
            className={`min-h-11 border-b-2 px-4 text-sm font-medium ${
              separador === s ? 'border-primaria-600 text-primaria-700' : 'border-transparent text-slate-600 hover:text-slate-900'
            }`}
          >
            {s === 'produtos' ? 'Produtos' : s === 'categorias' ? 'Categorias' : s === 'acompanhamentos' ? 'Acompanhamentos' : s === 'tabelas' ? 'Tabelas de preço' : s === 'promocoes' ? 'Promoções' : 'Menus'}
          </button>
        ))}
      </div>
      {separador === 'produtos' ? <ListaProdutos />
        : separador === 'categorias' ? <Categorias podeGerir={tem(P.produtosGerir)} />
        : separador === 'acompanhamentos' ? <Acompanhamentos podeGerir={tem(P.produtosGerir)} />
        : separador === 'tabelas' ? <TabelasPreco podeGerir={tem(P.produtosGerir)} />
        : separador === 'promocoes' ? <Promocoes podeGerir={tem('promocoes.gerir')} />
        : <Menus podeGerir={tem(P.produtosGerir)} />}
    </div>
  )
}

function ListaProdutos() {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const podeGerir = tem(P.produtosGerir)

  const [pesquisa, setPesquisa] = useState('')
  const pesquisaAtrasada = useAtraso(pesquisa)
  const [categoriaId, setCategoriaId] = useState('')
  const [estado, setEstado] = useState<'' | 'activos' | 'inactivos' | 'esgotados'>('activos')
  const [ordem, setOrdem] = useState<{ campo: Ordem; desc: boolean }>({ campo: 'nome', desc: false })
  const [pagina, setPagina] = useState(1)
  const [formulario, setFormulario] = useState<Produto | 'novo' | null>(null)
  const [importar, setImportar] = useState(false)
  const [etiquetas, setEtiquetas] = useState<Produto | null>(null)
  const [desactivar, setDesactivar] = useState<Produto | null>(null)
  const [aProcessar, setAProcessar] = useState(false)

  const filtrosEstado = {
    '': {},
    activos: { activo: true },
    inactivos: { activo: false },
    esgotados: { activo: true, disponivel: false },
  }[estado]

  const { dados, erro, aCarregar, recarregar } = useDados(
    () =>
      api.get<Pagina<Produto>>(
        '/api/produtos' +
          query({ pesquisa: pesquisaAtrasada, categoriaId, ...filtrosEstado, ordenar: ordem.campo, descendente: ordem.desc, pagina, tamanho: TAMANHO }),
      ),
    [pesquisaAtrasada, categoriaId, estado, ordem, pagina],
  )
  const { dados: categorias, recarregar: recarregarCategorias } = useDados(() => api.get<Categoria[]>('/api/categorias'), [])
  const { dados: taxas } = useDados(() => api.get<TaxaImposto[]>('/api/catalogo/taxas'), [])

  const mudarFiltro = <T,>(setter: (v: T) => void) => (v: T) => {
    setter(v)
    setPagina(1)
  }

  const alternarDisponivel = async (p: Produto) => {
    try {
      await api.post(`/api/produtos/${p.id}/disponibilidade`, { disponivel: !p.disponivel })
      avisos.sucesso(p.disponivel ? `${p.nome} marcado como esgotado.` : `${p.nome} disponível.`)
      await recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  const alterarActivo = async (p: Produto, activo: boolean) => {
    setAProcessar(true)
    try {
      await api.post(`/api/produtos/${p.id}/activo`, { activo, rowVersion: p.rowVersion })
      avisos.sucesso(activo ? 'Produto activado.' : 'Produto desactivado.')
      setDesactivar(null)
      await recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAProcessar(false)
    }
  }

  const Cabecalho = ({ campo, rotulo, classe = '' }: { campo: Ordem; rotulo: string; classe?: string }) => (
    <th scope="col" className={`px-4 py-3 ${classe}`}>
      <button
        type="button"
        className="inline-flex items-center gap-1 font-semibold"
        onClick={() => mudarFiltro(setOrdem)({ campo, desc: ordem.campo === campo ? !ordem.desc : false })}
      >
        {rotulo}
        {ordem.campo === campo && (ordem.desc ? <ArrowDown className="h-4 w-4" /> : <ArrowUp className="h-4 w-4" />)}
      </button>
    </th>
  )

  return (
    <>
      <div className="cartao">
        <div className="flex flex-wrap items-center gap-3 border-b border-slate-200 p-4">
          <div className="relative min-w-60 flex-1">
            <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" aria-hidden />
            <input
              type="search"
              className="campo pl-9"
              placeholder="Pesquisar por nome, código ou código de barras…"
              value={pesquisa}
              onChange={(e) => mudarFiltro(setPesquisa)(e.target.value)}
              aria-label="Pesquisar produtos"
            />
          </div>
          <BotaoCamara compacto rotulo="Pesquisar pelo código de barras (câmara)" aoLer={(c) => mudarFiltro(setPesquisa)(c)} />
          <select className="campo w-52" value={categoriaId} onChange={(e) => mudarFiltro(setCategoriaId)(e.target.value)} aria-label="Filtrar por categoria">
            <option value="">Todas as categorias</option>
            {categorias?.map((c) => (
              <option key={c.id} value={c.id}>
                {c.categoriaPaiNome ? `${c.categoriaPaiNome} › ${c.nome}` : c.nome}
              </option>
            ))}
          </select>
          <select className="campo w-40" value={estado} onChange={(e) => mudarFiltro(setEstado)(e.target.value as typeof estado)} aria-label="Filtrar por estado">
            <option value="activos">Activos</option>
            <option value="esgotados">Esgotados</option>
            <option value="inactivos">Inactivos</option>
            <option value="">Todos</option>
          </select>
          <ExportarLista obter={async () => {
            const { itens, cortada } = await obterTodasPaginas<Produto>('/api/produtos',
              { pesquisa: pesquisaAtrasada, categoriaId, ...filtrosEstado, ordenar: ordem.campo, descendente: ordem.desc })
            const categoria = categorias?.find((x) => String(x.id) === categoriaId)?.nome
            // Uma coluna por tabela de preço (o mesmo título que a importação lê).
            const tabelas = await api.get<TabelaPreco[]>('/api/tabelas-preco')
            const colunas = [...COLUNAS_PRODUTOS, ...tabelas.map((t) => ({ titulo: `Preço ${t.nome} (MT)`, valor: (p: Produto) => p.precos?.find((x) => x.tabelaPrecoId === t.id)?.preco ?? null }))]
            return montarLista('produtos', 'Produtos', [pesquisaAtrasada && `Pesquisa «${pesquisaAtrasada}»`, categoria && `Categoria ${categoria}`,
              { '': 'Todos', activos: 'Activos', inactivos: 'Inactivos', esgotados: 'Esgotados' }[estado]], colunas, itens, cortada)
          }} />
          {podeGerir && (
            <button type="button" className="btn-secundario" onClick={() => setImportar(true)} disabled={!podeGravar}>
              <FileSpreadsheet className="h-4 w-4" aria-hidden /> Importar Excel
            </button>
          )}
          {podeGerir && (
            <button type="button" className="btn-primario" onClick={() => setFormulario('novo')} disabled={!podeGravar || !categorias?.length}>
              <Plus className="h-4 w-4" aria-hidden /> Novo produto
            </button>
          )}
        </div>

        {podeGerir && categorias && categorias.length === 0 && (
          <div className="p-4">
            <Alerta tipo="info">Crie primeiro uma categoria (separador «Categorias») para poder registar produtos.</Alerta>
          </div>
        )}
        {erro && (
          <div className="p-4">
            <Alerta tipo="erro">{erro}</Alerta>
          </div>
        )}

        {aCarregar && !dados ? (
          <Carregando />
        ) : dados && dados.itens.length === 0 ? (
          <Vazio texto={pesquisaAtrasada || categoriaId ? 'Nenhum produto corresponde aos filtros.' : 'Ainda não há produtos registados.'} />
        ) : (
          dados && (
            <div className={`overflow-x-auto ${aCarregar ? 'opacity-60' : ''}`}>
              <table className="w-full text-left text-sm">
                <thead className="bg-slate-50 text-slate-600">
                  <tr>
                    <Cabecalho campo="codigo" rotulo="Código" />
                    <Cabecalho campo="nome" rotulo="Nome" />
                    <Cabecalho campo="categoria" rotulo="Categoria" />
                    <Cabecalho campo="preco" rotulo="Preço" classe="text-right" />
                    <th scope="col" className="px-4 py-3 font-semibold">Imposto</th>
                    <th scope="col" className="px-4 py-3 font-semibold">Estado</th>
                    {podeGerir && <th scope="col" className="px-4 py-3 text-right font-semibold">Acções</th>}
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {dados.itens.map((p) => (
                    <tr key={p.id} className="hover:bg-slate-50">
                      <td className="px-4 py-2 font-mono text-xs text-slate-600">{p.codigo}</td>
                      <td className="px-4 py-2">
                        <p className="font-medium">{p.nome}</p>
                        <p className="text-xs text-slate-500">
                          {p.tipo}
                          {!p.enviaCozinha && ' · não vai à cozinha'}
                          {p.codigoBarras && ` · ${p.codigoBarras}`}
                        </p>
                      </td>
                      <td className="px-4 py-2 text-slate-600">{p.categoriaNome}</td>
                      <td className="px-4 py-2 text-right font-medium tabular-nums">{formatarMoeda(p.precoVenda)}</td>
                      <td className="px-4 py-2 text-slate-600">{p.taxaImpostoNome ?? '—'}</td>
                      <td className="px-4 py-2">
                        <div className="flex flex-wrap gap-1">
                          {!p.activo ? <Etiqueta cor="cinza">Inactivo</Etiqueta> : p.disponivel ? <Etiqueta cor="verde">Disponível</Etiqueta> : <Etiqueta cor="amarelo">Esgotado</Etiqueta>}
                        </div>
                      </td>
                      {podeGerir && (
                        <td className="px-4 py-2">
                          <div className="flex justify-end">
                            <button type="button" className="btn-icone" title="Editar" aria-label={`Editar ${p.nome}`} disabled={!podeGravar} onClick={() => setFormulario(p)}>
                              <Pencil className="h-4 w-4" />
                            </button>
                            <button type="button" className="btn-icone" title="Imprimir etiquetas" aria-label={`Imprimir etiquetas de ${p.nome}`} disabled={!podeGravar} onClick={() => setEtiquetas(p)}>
                              <Tag className="h-4 w-4" />
                            </button>
                            {p.activo && (
                              <button type="button" className="btn-icone" title={p.disponivel ? 'Marcar como esgotado' : 'Marcar como disponível'}
                                aria-label={p.disponivel ? `Marcar ${p.nome} como esgotado` : `Marcar ${p.nome} como disponível`}
                                disabled={!podeGravar} onClick={() => void alternarDisponivel(p)}>
                                <CircleSlash className={`h-4 w-4 ${p.disponivel ? '' : 'text-amber-600'}`} />
                              </button>
                            )}
                            <button type="button" className="btn-icone" title={p.activo ? 'Desactivar' : 'Activar'} aria-label={`${p.activo ? 'Desactivar' : 'Activar'} ${p.nome}`}
                              disabled={!podeGravar || aProcessar} onClick={() => (p.activo ? setDesactivar(p) : void alterarActivo(p, true))}>
                              <Power className={`h-4 w-4 ${p.activo ? 'text-red-600' : 'text-green-700'}`} />
                            </button>
                          </div>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )
        )}
        {dados && dados.total > 0 && <Paginacao pagina={pagina} tamanho={TAMANHO} total={dados.total} aoMudar={setPagina} />}
      </div>

      {etiquetas && <ImprimirEtiquetas produto={etiquetas} aoFechar={() => setEtiquetas(null)} />}
      {importar && (
        <ImportarProdutos aoFechar={() => setImportar(false)}
          aoImportar={() => { setImportar(false); void recarregar(); void recarregarCategorias() }} />
      )}
      {formulario && categorias && (
        <FormularioProduto
          produto={formulario === 'novo' ? undefined : formulario}
          categorias={categorias}
          taxas={taxas ?? []}
          podeAlterarPreco={tem(P.produtosAlterarPreco)}
          podeLancarStock={tem('stock.ajustar')}
          aoFechar={() => setFormulario(null)}
          aoGuardar={async () => {
            setFormulario(null)
            await recarregar()
          }}
          aoCriar={() => void recarregar()}
        />
      )}

      {desactivar && (
        <Confirmacao
          titulo="Desactivar produto"
          mensagem={
            <>
              <strong>{desactivar.nome}</strong> deixa de aparecer no POS. O histórico de vendas mantém-se. Pode reactivá-lo mais tarde.
            </>
          }
          textoConfirmar="Desactivar"
          perigo
          aProcessar={aProcessar}
          aoCancelar={() => setDesactivar(null)}
          aoConfirmar={() => void alterarActivo(desactivar, false)}
        />
      )}
    </>
  )
}

/** Etiquetas do produto, na impressora configurada em Configurações → Etiquetas. */
function ImprimirEtiquetas({ produto, aoFechar }: { produto: Produto; aoFechar: () => void }) {
  const avisos = useAvisos()
  const [quantidade, setQuantidade] = useState('1')
  const [aImprimir, setAImprimir] = useState(false)
  const n = Number(quantidade)
  const valida = Number.isInteger(n) && n >= 1 && n <= 500
  const imprimir = async () => {
    setAImprimir(true)
    try {
      const r = await api.post<{ impressora: string }>('/api/etiquetas/imprimir', { itens: [{ produtoId: produto.id, quantidade: n }] })
      avisos.sucesso(`${n} etiqueta(s) de ${produto.nome} enviada(s) para ${r.impressora}.`)
      aoFechar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAImprimir(false)
    }
  }
  return (
    <Modal titulo={`Etiquetas — ${produto.nome}`} aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!valida || aImprimir} onClick={() => void imprimir()}>
          {aImprimir && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Imprimir
        </button>
      </>}>
      <label htmlFor="qtdEtiquetas" className="rotulo">Quantidade de etiquetas</label>
      <input id="qtdEtiquetas" className="campo w-32" inputMode="numeric" autoFocus value={quantidade} aria-invalid={!valida} onChange={(e) => setQuantidade(e.target.value.trim())}
        onKeyDown={(e) => { if (e.key === 'Enter' && valida) void imprimir() }} />
      <p className="mt-1 text-xs text-slate-500">De 1 a 500. O tamanho e os dados da etiqueta definem-se em Configurações → Etiquetas.</p>
    </Modal>
  )
}
