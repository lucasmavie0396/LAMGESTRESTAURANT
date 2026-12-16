import { useState } from 'react'
import type { ReactNode } from 'react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { ArtigoCustoReal, BaseComparacao, ClasseMenu, LinhaComparacao, RelatorioComparacao, RelatorioCustoReal, RelatorioEngenhariaMenu } from '../../types/api'
import { dataCurta } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { CLASSES, ORDEM_CLASSES } from './analise'
import { n3, tabela } from './formato'

/** Tabela simples: as colunas em `direita` alinham à direita (valores); `alerta` pinta a linha a vermelho. */
function Tabela({ colunas, linhas, direita = [], alerta, vazio = 'Nada no período.' }: {
  colunas: string[]; linhas: ReactNode[][]; direita?: number[]; alerta?: (i: number) => boolean; vazio?: string
}) {
  if (linhas.length === 0) return <p className="text-sm text-slate-500">{vazio}</p>
  return (
    <div className="max-h-[36rem] overflow-auto">
      <table className="w-full text-left text-sm">
        <thead className="sticky top-0 bg-superficie text-slate-600"><tr className="border-b border-slate-200">
          {colunas.map((c, i) => <th key={c} scope="col" className={`py-2 pr-2 ${direita.includes(i) ? 'text-right' : ''}`}>{c}</th>)}
        </tr></thead>
        <tbody className="divide-y divide-slate-100 tabular-nums">
          {linhas.map((l, i) => (
            <tr key={i} className={alerta?.(i) ? 'text-red-700' : ''}>
              {l.map((c, j) => <td key={j} className={`py-1.5 pr-2 ${direita.includes(j) ? 'text-right' : ''}`}>{c}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function useRelatorio<T>(caminho: string, parametros: Record<string, string | number | null | undefined>, deps: unknown[]) {
  return useDados(() => api.get<T>(`/api/relatorios/${caminho}` + query(parametros)), deps)
}

function Estado({ erro }: { erro: string | null }) {
  return erro ? <Alerta tipo="erro">{erro}</Alerta> : <Carregando />
}

const pct = (p: number | null | undefined) => (p == null ? '—' : `${p.toLocaleString('pt-PT', { minimumFractionDigits: 1, maximumFractionDigits: 1 })}%`)

// ---------------- Engenharia do menu ----------------

export function EngenhariaMenuVista({ desde, ate }: { desde: string; ate: string }) {
  const rel = useRelatorio<RelatorioEngenhariaMenu>('engenharia-menu', { desde, ate }, [desde, ate])
  const [classe, setClasse] = useState<ClasseMenu | null>(null)
  const [categoria, setCategoria] = useState('')
  const r = rel.dados
  if (!r) return <Estado erro={rel.erro} />
  const categorias = [...new Set(r.produtos.map((p) => p.categoria))]
  const produtos = r.produtos.filter((p) => (!classe || p.classe === classe) && (!categoria || p.categoria === categoria))
  const resumo = (c: ClasseMenu) => r.porClasse.find((x) => x.classe === c)

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {ORDEM_CLASSES.slice(0, 4).map((c) => {
          const s = resumo(c)
          return (
            <button key={c} type="button" aria-pressed={classe === c} onClick={() => setClasse(classe === c ? null : c)}
              className={`cartao p-4 text-left ${classe === c ? 'ring-2 ring-primaria-500' : ''}`}>
              <Etiqueta cor={CLASSES[c].cor}>{CLASSES[c].nome}</Etiqueta>
              <p className="mt-2 text-2xl font-semibold tabular-nums">{s?.produtos ?? 0} <span className="text-sm font-normal text-slate-500">pratos</span></p>
              <p className="text-sm text-slate-600 tabular-nums">Margem {formatarMoeda(s?.margem ?? 0)}</p>
              <p className="mt-1 text-xs text-slate-500">{CLASSES[c].accao}</p>
            </button>
          )
        })}
      </div>
      {resumo('SemCusto') && (
        <Alerta tipo="aviso">
          {resumo('SemCusto')!.produtos} prato(s) sem custo (sem ficha técnica nem custo de referência) ficam fora da classificação.
          Preencha a ficha técnica ou o custo do produto para os classificar.
        </Alerta>
      )}

      <Seccao titulo={`Pratos (${produtos.length})`}
        accoes={(
          <div className="flex gap-2">
            <select className="campo h-9 w-48" aria-label="Categoria" value={categoria} onChange={(e) => setCategoria(e.target.value)}>
              <option value="">Todas as categorias</option>
              {categorias.map((c) => <option key={c} value={c}>{c}</option>)}
            </select>
            <select className="campo h-9 w-44" aria-label="Classe" value={classe ?? ''} onChange={(e) => setClasse((e.target.value || null) as ClasseMenu | null)}>
              <option value="">Todas as classes</option>
              {ORDEM_CLASSES.map((c) => <option key={c} value={c}>{CLASSES[c].nome}</option>)}
            </select>
          </div>
        )}
        exportar={() => tabela(`engenharia-menu_${desde}_${ate}`,
          ['Categoria', 'Código', 'Prato', 'Classe', 'Quantidade', 'Mix %', 'Popular a partir de %', 'Receita sem IVA (MT)', 'Custo (MT)', 'Margem (MT)', 'Margem por unidade (MT)', 'Margem média da categoria (MT)'],
          produtos.map((p) => [p.categoria, p.codigo, p.produto, CLASSES[p.classe].nome, p.quantidade, p.mixPercentagem, p.mixMinimo, p.receita, p.custo, p.margem, p.margemUnitaria, p.margemMediaCategoria]))}>
        <Tabela colunas={['Categoria', 'Prato', 'Classe', 'Qtd.', 'Mix', 'Receita s/ IVA', 'Custo', 'Margem/un.', 'Margem']} direita={[3, 4, 5, 6, 7, 8]}
          vazio="Sem vendas no período."
          linhas={produtos.map((p) => [
            <span key="c" className="text-slate-600">{p.categoria}</span>,
            <span key="p" className="font-medium">{p.produto}</span>,
            <Etiqueta key="e" cor={CLASSES[p.classe].cor}>{CLASSES[p.classe].nome}</Etiqueta>,
            n3.format(p.quantidade),
            <span key="m" title={p.classe === 'SemCusto' ? undefined : `Popular a partir de ${pct(p.mixMinimo)}`}>{pct(p.mixPercentagem)}</span>,
            formatarMoeda(p.receita),
            formatarMoeda(p.custo),
            <span key="u" title={p.classe === 'SemCusto' ? undefined : `Média da categoria: ${formatarMoeda(p.margemMediaCategoria)}`}>{formatarMoeda(p.margemUnitaria)}</span>,
            <span key="t" className={p.margem < 0 ? 'text-red-700' : ''}>{formatarMoeda(p.margem)}</span>,
          ])} />
      </Seccao>

      <Metodologia>{r.metodologia}</Metodologia>
    </div>
  )
}

// ---------------- Comparação de períodos ----------------

/** Despesas e perdas: descer é bom (não ficam a vermelho). */
const DESCER_E_BOM = ['Descontos', 'Custo estimado', 'Anulações (estornos)']

function Variacao({ l, inverso = false }: { l: LinhaComparacao; inverso?: boolean }) {
  const mau = inverso ? l.variacao > 0 : l.variacao < 0
  const texto = l.variacaoPercentagem != null ? `${l.variacaoPercentagem > 0 ? '+' : ''}${pct(l.variacaoPercentagem)}`
    : l.rotulo === 'Margem (%)' ? `${l.variacao > 0 ? '+' : ''}${l.variacao.toLocaleString('pt-PT', { maximumFractionDigits: 1 })} p.p.`
    : l.variacao === 0 ? '—' : 'novo'
  return <span className={l.variacao === 0 ? 'text-slate-500' : mau ? 'text-red-700' : 'text-green-700'}>{texto}</span>
}

function valorIndicador(rotulo: string, v: number) {
  if (rotulo === 'Contas pagas') return n3.format(v)
  if (rotulo === 'Margem (%)') return pct(v)
  return formatarMoeda(v)
}

function TabelaComparacao({ linhas, coluna, comQuantidade = false }: { linhas: LinhaComparacao[]; coluna: string; comQuantidade?: boolean }) {
  return (
    <Tabela colunas={[coluna, ...(comQuantidade ? ['Qtd.', 'Qtd. antes'] : []), 'Actual', 'Antes', 'Diferença', 'Variação']}
      direita={comQuantidade ? [1, 2, 3, 4, 5, 6] : [1, 2, 3, 4]} vazio="Sem vendas nos dois períodos."
      linhas={linhas.map((l) => [
        <span key="r" className="font-medium">{l.rotulo}</span>,
        ...(comQuantidade ? [n3.format(l.quantidadeActual), n3.format(l.quantidadeAnterior)] : []),
        formatarMoeda(l.actual), formatarMoeda(l.anterior),
        `${l.variacao > 0 ? '+' : ''}${formatarMoeda(l.variacao)}`,
        <Variacao key="v" l={l} />,
      ])} />
  )
}

export function ComparacaoVista({ desde, ate, base }: { desde: string; ate: string; base: BaseComparacao }) {
  const rel = useRelatorio<RelatorioComparacao>('comparacao', { desde, ate, base }, [desde, ate, base])
  const r = rel.dados
  if (!r) return <Estado erro={rel.erro} />
  const periodo = (d: string, a: string) => (d === a ? dataCurta(d) : `${dataCurta(d)} a ${dataCurta(a)}`)
  const ind = (rotulo: string) => r.indicadores.find((i) => i.rotulo === rotulo)!
  const exportar = (nome: string, coluna: string, linhas: LinhaComparacao[]) => () => tabela(`comparacao-${nome}_${desde}_${ate}`,
    [coluna, 'Quantidade', 'Quantidade antes', 'Actual (MT)', 'Antes (MT)', 'Diferença (MT)', 'Variação %'],
    linhas.map((l) => [l.rotulo, l.quantidadeActual, l.quantidadeAnterior, l.actual, l.anterior, l.variacao, l.variacaoPercentagem]))

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <p className="text-sm text-slate-600">
        <strong>{periodo(r.desde, r.ate)}</strong> comparado com <strong>{periodo(r.desdeAnterior, r.ateAnterior)}</strong>.
      </p>
      <Indicadores itens={(['Vendas', 'Contas pagas', 'Valor médio por conta', 'Margem estimada'] as const).map((rotulo) => {
        const i = ind(rotulo)
        return [rotulo, valorIndicador(rotulo, i.actual), `Antes: ${valorIndicador(rotulo, i.anterior)} · ${i.variacaoPercentagem != null ? `${i.variacaoPercentagem > 0 ? '+' : ''}${pct(i.variacaoPercentagem)}` : '—'}`]
      })} />

      <Seccao titulo="Indicadores"
        exportar={() => tabela(`comparacao-indicadores_${desde}_${ate}`, ['Indicador', 'Actual', 'Antes', 'Diferença', 'Variação %'],
          r.indicadores.map((l) => [l.rotulo, l.actual, l.anterior, l.variacao, l.variacaoPercentagem]))}>
        <Tabela colunas={['Indicador', 'Actual', 'Antes', 'Diferença', 'Variação']} direita={[1, 2, 3, 4]}
          linhas={r.indicadores.map((l) => [
            <span key="r" className="font-medium">{l.rotulo}</span>,
            valorIndicador(l.rotulo, l.actual), valorIndicador(l.rotulo, l.anterior),
            l.rotulo === 'Margem (%)' ? '' : `${l.variacao > 0 ? '+' : ''}${valorIndicador(l.rotulo, l.variacao)}`,
            <Variacao key="v" l={l} inverso={DESCER_E_BOM.includes(l.rotulo)} />,
          ])} />
      </Seccao>

      <div className="grid gap-4 lg:grid-cols-2">
        <Seccao titulo="Por categoria" exportar={exportar('categorias', 'Categoria', r.porCategoria)}>
          <TabelaComparacao linhas={r.porCategoria} coluna="Categoria" />
        </Seccao>
        <Seccao titulo="Por tipo de venda" exportar={exportar('tipos', 'Tipo', r.porTipo)}>
          <TabelaComparacao linhas={r.porTipo} coluna="Tipo" />
        </Seccao>
      </div>
      <Seccao titulo="Por método de pagamento" exportar={exportar('metodos', 'Método', r.porMetodo)}>
        <TabelaComparacao linhas={r.porMetodo} coluna="Método" />
      </Seccao>
      <Seccao titulo="Produtos (os mais vendidos)" exportar={exportar('produtos', 'Produto', r.produtos)}>
        <TabelaComparacao linhas={r.produtos} coluna="Produto" comQuantidade />
      </Seccao>

      <Metodologia>{r.metodologia}</Metodologia>
    </div>
  )
}

// ---------------- Custo teórico e custo real ----------------

export function CustoRealVista({ desde, ate, armazemId }: { desde: string; ate: string; armazemId: number | null }) {
  const rel = useRelatorio<RelatorioCustoReal>('custo-real', { desde, ate, armazemId }, [desde, ate, armazemId])
  const [soDesvio, setSoDesvio] = useState(false)
  const r = rel.dados
  if (!r) return <Estado erro={rel.erro} />
  const artigos = soDesvio ? r.artigos.filter((a) => a.valorDesvio !== 0) : r.artigos
  const qtd = (v: number, a: ArtigoCustoReal) => (v === 0 ? '—' : `${n3.format(v)} ${a.unidade}`)

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <Indicadores itens={[
        ['Custo teórico', formatarMoeda(r.custoTeorico), r.custoTeoricoPercentagem != null ? `${pct(r.custoTeoricoPercentagem)} da receita sem IVA` : 'Sem vendas no período'],
        ['Custo real', formatarMoeda(r.custoReal), r.custoRealPercentagem != null ? `${pct(r.custoRealPercentagem)} da receita sem IVA` : 'Sem vendas no período'],
        ['Desvio', formatarMoeda(r.desvio), r.desvio > 0 ? 'Saiu mais do que as fichas técnicas mandam' : 'Sem saídas além das fichas'],
        ['Inventários', String(r.inventariosConfirmados), `${r.artigosContados} artigos contados no período`],
      ]} />
      {r.inventariosConfirmados === 0 && (
        <Alerta tipo="aviso">
          Não há inventários confirmados neste período{r.armazem ? ` em ${r.armazem}` : ''}: o custo real só tem as perdas e os ajustes registados.
          Para ver o desvio verdadeiro, faça um inventário (Stock → Inventários) no fim do período.
        </Alerta>
      )}

      <Seccao titulo={`Por artigo (${artigos.length})`}
        accoes={(
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" checked={soDesvio} onChange={(e) => setSoDesvio(e.target.checked)} /> Só com desvio
          </label>
        )}
        exportar={() => tabela(`custo-teorico-real_${desde}_${ate}`,
          ['Código', 'Artigo', 'Unidade', 'Teórico', 'Perdas', 'Inventário', 'Ajustes', 'Real', 'Desvio', 'Desvio %',
            'Teórico (MT)', 'Perdas (MT)', 'Inventário (MT)', 'Ajustes (MT)', 'Real (MT)', 'Desvio (MT)', 'Contado'],
          artigos.map((a) => [a.codigo, a.artigo, a.unidade, a.teorico, a.perdas, a.inventario, a.ajustes, a.real, a.desvio, a.desvioPercentagem,
            a.valorTeorico, a.valorPerdas, a.valorInventario, a.valorAjustes, a.valorReal, a.valorDesvio, a.contado ? 'Sim' : 'Não']))}>
        <Tabela colunas={['Artigo', 'Teórico', 'Perdas', 'Inventário', 'Ajustes', 'Real', 'Desvio', 'Desvio %', 'Valor do desvio']}
          direita={[1, 2, 3, 4, 5, 6, 7, 8]} vazio="Sem movimentos no período." alerta={(i) => artigos[i].valorDesvio > 0}
          linhas={artigos.map((a) => [
            <span key="a"><span className="font-medium">{a.artigo}</span>
              {!a.contado && <span className="ml-1 text-xs text-slate-500" title="Não foi contado em inventário no período">(não contado)</span>}</span>,
            qtd(a.teorico, a), qtd(a.perdas, a), qtd(a.inventario, a), qtd(a.ajustes, a), qtd(a.real, a), qtd(a.desvio, a),
            pct(a.desvioPercentagem), formatarMoeda(a.valorDesvio),
          ])} />
      </Seccao>

      <Metodologia>{r.metodologia}</Metodologia>
    </div>
  )
}
