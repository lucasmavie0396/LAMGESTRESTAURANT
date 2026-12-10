import { api } from '../../api/cliente'
import { Alerta, Carregando } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { LinhaValor, RelatorioGorjetas } from '../../types/api'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { percentagem, tabela } from './formato'

function TabelaValores({ coluna, linhas, total }: { coluna: string; linhas: LinhaValor[]; total: number }) {
  if (linhas.length === 0) return <p className="text-sm text-slate-500">Nenhuma gorjeta no período.</p>
  return (
    <table className="w-full text-left text-sm">
      <thead className="text-slate-600">
        <tr className="border-b border-slate-200">
          <th scope="col" className="py-2 pr-3">{coluna}</th>
          <th scope="col" className="py-2 pr-3 text-right">Pagamentos</th>
          <th scope="col" className="py-2 pr-3 text-right">Gorjetas</th>
          <th scope="col" className="py-2 text-right">%</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-slate-100 tabular-nums">
        {linhas.map((l) => (
          <tr key={l.rotulo}>
            <td className="py-1.5 pr-3 font-medium">{l.rotulo}</td>
            <td className="py-1.5 pr-3 text-right">{l.quantidade}</td>
            <td className="py-1.5 pr-3 text-right">{formatarMoeda(l.valor)}</td>
            <td className="py-1.5 text-right text-slate-600">{percentagem(l.valor, total)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/** Gorjetas do período: por empregado (o que há a entregar), por método, por dia e pagamento a pagamento. Não são vendas. */
export function RelatorioGorjetasVista({ desde, ate }: { desde: string; ate: string }) {
  const rel = useDados(() => api.get<RelatorioGorjetas>(`/api/relatorios/gorjetas?desde=${desde}&ate=${ate}`), [desde, ate])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r) return <Carregando />
  const sufixo = `${desde}_${ate}`
  const maior = r.porEmpregado[0]

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      {!r.activas && (
        <Alerta tipo="aviso">As gorjetas estão desligadas (Configurações → Modos de pagamento). Aparecem aqui as que foram recebidas enquanto estavam ligadas.</Alerta>
      )}
      <Indicadores itens={[
        ['Total de gorjetas', formatarMoeda(r.total), `${r.pagamentos} pagamentos`],
        ['Gorjeta média', formatarMoeda(r.pagamentos ? r.total / r.pagamentos : 0), 'Por pagamento com gorjeta'],
        ['Empregados', String(r.porEmpregado.length), maior ? `Mais: ${maior.rotulo} (${formatarMoeda(maior.valor)})` : '—'],
        ['Métodos', String(r.porMetodo.length), r.porMetodo.map((m) => m.rotulo).join(', ') || '—'],
      ]} />

      <div className="grid gap-4 lg:grid-cols-2">
        <Seccao titulo="Por empregado (a entregar)"
          exportar={() => tabela(`gorjetas-por-empregado_${sufixo}`, ['Empregado', 'Pagamentos', 'Gorjetas (MT)'], r.porEmpregado.map((l) => [l.rotulo, l.quantidade, l.valor]))}>
          <TabelaValores coluna="Empregado" linhas={r.porEmpregado} total={r.total} />
        </Seccao>
        <Seccao titulo="Por método de pagamento"
          exportar={() => tabela(`gorjetas-por-metodo_${sufixo}`, ['Método', 'Pagamentos', 'Gorjetas (MT)'], r.porMetodo.map((l) => [l.rotulo, l.quantidade, l.valor]))}>
          <TabelaValores coluna="Método" linhas={r.porMetodo} total={r.total} />
        </Seccao>
      </div>

      {r.porDia.length > 1 && (
        <Seccao titulo="Por dia" exportar={() => tabela(`gorjetas-por-dia_${sufixo}`, ['Dia', 'Pagamentos', 'Gorjetas (MT)'], r.porDia.map((d) => [d.dia, d.pedidos, d.total]))}>
          <TabelaValores coluna="Dia" linhas={r.porDia.map((d) => ({ rotulo: d.dia, valor: d.total, quantidade: d.pedidos }))} total={r.total} />
        </Seccao>
      )}

      <Seccao titulo="Gorjeta a gorjeta"
        exportar={() => tabela(`gorjetas_${sufixo}`, ['Pedido', 'Data/hora', 'Mesa', 'Empregado', 'Método', 'Conta (MT)', 'Gorjeta (MT)', 'Recebido por', 'Posto'],
          r.lista.map((g) => [g.pedido, formatarDataHora(g.dataUtc), g.mesa, g.empregado, g.metodo, g.valorConta, g.gorjeta, g.recebidoPor, g.posto]))}>
        {r.lista.length === 0 ? <p className="text-sm text-slate-500">Nenhuma gorjeta no período.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2 pr-3">Pedido</th>
                  <th scope="col" className="py-2 pr-3">Data/hora</th>
                  <th scope="col" className="py-2 pr-3">Empregado</th>
                  <th scope="col" className="py-2 pr-3">Método</th>
                  <th scope="col" className="py-2 pr-3 text-right">Conta</th>
                  <th scope="col" className="py-2 pr-3 text-right">Gorjeta</th>
                  <th scope="col" className="py-2">Recebido por</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 tabular-nums">
                {r.lista.map((g, n) => (
                  <tr key={`${g.pedidoId}-${n}`}>
                    <td className="py-1.5 pr-3 font-medium">{g.pedido}{g.mesa && <span className="text-xs text-slate-500"> · Mesa {g.mesa}</span>}</td>
                    <td className="py-1.5 pr-3">{formatarDataHora(g.dataUtc)}</td>
                    <td className="py-1.5 pr-3">{g.empregado}</td>
                    <td className="py-1.5 pr-3">{g.metodo}</td>
                    <td className="py-1.5 pr-3 text-right text-slate-600">{formatarMoeda(g.valorConta)}</td>
                    <td className="py-1.5 pr-3 text-right font-semibold">{formatarMoeda(g.gorjeta)}</td>
                    <td className="py-1.5 text-slate-600">{g.recebidoPor ?? '—'}{g.posto && <span className="text-xs"> · {g.posto}</span>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Seccao>

      <Metodologia>
        Pela data do pagamento. Gorjeta = parte do valor recebido que o cliente deixou (o troco que não quis, todo ou parte, ou o valor a mais no
        M-Pesa/cartão). Não entra nas vendas, no IVA nem nas facturas; conta no esperado do fecho de caixa. Empregado = garçom do pedido, ou o
        responsável da conta, ou quem recebeu. Pagamentos anulados e pedidos estornados não contam.
      </Metodologia>
    </div>
  )
}
