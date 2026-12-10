import { api } from '../../api/cliente'
import { Alerta, Carregando } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { LinhaConsumo, RelatorioConsumoInterno } from '../../types/api'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { n3, percentagem, tabela } from './formato'

function TabelaConsumo({ coluna, linhas, total }: { coluna: string; linhas: LinhaConsumo[]; total: number }) {
  if (linhas.length === 0) return <p className="text-sm text-slate-500">Sem consumo interno no período.</p>
  return (
    <table className="w-full text-left text-sm">
      <thead className="text-slate-600">
        <tr className="border-b border-slate-200">
          <th scope="col" className="py-2 pr-3">{coluna}</th>
          <th scope="col" className="py-2 pr-3 text-right">Pedidos</th>
          <th scope="col" className="py-2 pr-3 text-right">Valor</th>
          <th scope="col" className="py-2 pr-3 text-right">Custo</th>
          <th scope="col" className="py-2 text-right">%</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-slate-100 tabular-nums">
        {linhas.map((l) => (
          <tr key={l.rotulo}>
            <td className="py-1.5 pr-3 font-medium">{l.rotulo}</td>
            <td className="py-1.5 pr-3 text-right">{l.pedidos}</td>
            <td className="py-1.5 pr-3 text-right">{formatarMoeda(l.valor)}</td>
            <td className="py-1.5 pr-3 text-right text-slate-600">{formatarMoeda(l.custo)}</td>
            <td className="py-1.5 text-right text-slate-600">{percentagem(l.valor, total)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/** Consumo interno do período: por tipo, por pessoa, por produto, por dia e pedido a pedido. Não é venda. */
export function RelatorioConsumoInternoVista({ desde, ate }: { desde: string; ate: string }) {
  const rel = useDados(() => api.get<RelatorioConsumoInterno>(`/api/relatorios/consumo-interno?desde=${desde}&ate=${ate}`), [desde, ate])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r) return <Carregando />
  const sufixo = `${desde}_${ate}`
  const colunas = ['Pedidos', 'Valor (MT)', 'Custo (MT)']
  const exportarLinhas = (l: LinhaConsumo[]) => l.map((x) => [x.rotulo, x.pedidos, x.valor, x.custo])

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <Indicadores itens={[
        ['Valor de venda', formatarMoeda(r.valor), `${r.pedidos} pedidos`],
        ['Custo', formatarMoeda(r.custo), r.valor ? `${percentagem(r.custo, r.valor)} do valor de venda` : '—'],
        ['Pessoas', String(r.porPessoa.length), r.limiteFuncionarioDia > 0 ? `Limite da refeição: ${formatarMoeda(r.limiteFuncionarioDia)}/dia` : 'Sem limite diário'],
        ['Anulados', formatarMoeda(r.valorAnulado), `${r.anulados} pedidos`],
      ]} />

      <div className="grid gap-4 lg:grid-cols-2">
        <Seccao titulo="Por tipo" exportar={() => tabela(`consumo-por-tipo_${sufixo}`, ['Tipo', ...colunas], exportarLinhas(r.porTipo))}>
          <TabelaConsumo coluna="Tipo" linhas={r.porTipo} total={r.valor} />
        </Seccao>
        <Seccao titulo="Por pessoa" exportar={() => tabela(`consumo-por-pessoa_${sufixo}`, ['Funcionário / beneficiário', ...colunas], exportarLinhas(r.porPessoa))}>
          <TabelaConsumo coluna="Funcionário / beneficiário" linhas={r.porPessoa} total={r.valor} />
        </Seccao>
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        <Seccao titulo="Por produto"
          exportar={() => tabela(`consumo-por-produto_${sufixo}`, ['Produto', 'Quantidade', 'Valor (MT)', 'Custo (MT)'], r.porProduto.map((p) => [p.produto, p.quantidade, p.valor, p.custo]))}>
          {r.porProduto.length === 0 ? <p className="text-sm text-slate-500">Sem consumo interno no período.</p> : (
            <table className="w-full text-left text-sm">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2 pr-3">Produto</th>
                  <th scope="col" className="py-2 pr-3 text-right">Qtd.</th>
                  <th scope="col" className="py-2 pr-3 text-right">Valor</th>
                  <th scope="col" className="py-2 text-right">Custo</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 tabular-nums">
                {r.porProduto.map((p) => (
                  <tr key={p.produto}>
                    <td className="py-1.5 pr-3 font-medium">{p.produto}</td>
                    <td className="py-1.5 pr-3 text-right">{n3.format(p.quantidade)}</td>
                    <td className="py-1.5 pr-3 text-right">{formatarMoeda(p.valor)}</td>
                    <td className="py-1.5 text-right text-slate-600">{formatarMoeda(p.custo)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Seccao>
        {r.porDia.length > 1 ? (
          <Seccao titulo="Por dia" exportar={() => tabela(`consumo-por-dia_${sufixo}`, ['Dia', ...colunas], exportarLinhas(r.porDia))}>
            <TabelaConsumo coluna="Dia" linhas={r.porDia} total={r.valor} />
          </Seccao>
        ) : <div />}
      </div>

      <Seccao titulo="Pedido a pedido"
        exportar={() => tabela(`consumo-interno_${sufixo}`, ['Pedido', 'Data/hora', 'Tipo', 'Quem', 'Motivo', 'Mesa', 'Registado por', 'Valor (MT)', 'Custo (MT)', 'Itens'],
          r.lista.map((c) => [c.numero, formatarDataHora(c.dataUtc), c.tipo, c.quem, c.motivo, c.mesa, c.registadoPor, c.valor, c.custo, c.itens]))}>
        {r.lista.length === 0 ? <p className="text-sm text-slate-500">Sem consumo interno no período.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2 pr-3">Pedido</th>
                  <th scope="col" className="py-2 pr-3">Data/hora</th>
                  <th scope="col" className="py-2 pr-3">Tipo</th>
                  <th scope="col" className="py-2 pr-3">Quem / motivo</th>
                  <th scope="col" className="py-2 pr-3">Itens</th>
                  <th scope="col" className="py-2 pr-3 text-right">Valor</th>
                  <th scope="col" className="py-2 text-right">Custo</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 tabular-nums">
                {r.lista.map((c) => (
                  <tr key={c.pedidoId}>
                    <td className="py-1.5 pr-3 font-medium">{c.numero}{c.mesa && <span className="text-xs text-slate-500"> · Mesa {c.mesa}</span>}</td>
                    <td className="py-1.5 pr-3">{formatarDataHora(c.dataUtc)}</td>
                    <td className="py-1.5 pr-3">{c.tipo}</td>
                    <td className="py-1.5 pr-3">{c.quem ?? '—'}{c.motivo && <span className="block text-xs text-slate-500">{c.motivo}</span>}
                      {c.registadoPor && <span className="block text-xs text-slate-500">Registado por {c.registadoPor}</span>}</td>
                    <td className="py-1.5 pr-3 text-slate-600">{c.itens}</td>
                    <td className="py-1.5 pr-3 text-right">{formatarMoeda(c.valor)}</td>
                    <td className="py-1.5 text-right text-slate-600">{formatarMoeda(c.custo)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Seccao>

      <Metodologia>
        Pela data em que o pedido foi fechado como consumo interno. Valor = preço de venda dos itens (o que se deixou de facturar). Custo = ingredientes
        gastos pela ficha técnica (custo médio no momento) ou, sem ficha, o custo de referência do produto; entra no resultado do relatório Financeiro.
        Não conta como venda nem entra no caixa, no IVA ou nas facturas. Anulados: consumos anulados no período (o stock foi reposto).
      </Metodologia>
    </div>
  )
}
