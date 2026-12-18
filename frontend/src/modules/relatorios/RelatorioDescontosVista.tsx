import { api } from '../../api/cliente'
import { Alerta, Carregando } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { RelatorioDescontos } from '../../types/api'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { percentagem, tabela } from './formato'

const nomeTipo = (tipo: string) => (tipo === 'TakeAway' ? 'Take Away' : tipo === 'Balcao' ? 'Balcão' : tipo)

/** Descontos dados no POS nos pedidos pagos: por quem os deu e pedido a pedido; o das promoções à parte. */
export function RelatorioDescontosVista({ desde, ate }: { desde: string; ate: string }) {
  const rel = useDados(() => api.get<RelatorioDescontos>(`/api/relatorios/descontos?desde=${desde}&ate=${ate}`), [desde, ate])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r) return <Carregando />
  const sufixo = `${desde}_${ate}`
  const maior = r.porOperador[0]

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <Indicadores itens={[
        ['Descontos dados', formatarMoeda(r.total), `${r.pedidos} pedidos`],
        ['Peso nas vendas', percentagem(r.total, r.vendasAntes), `Sobre ${formatarMoeda(r.vendasAntes)} antes do desconto`],
        ['Quem deu mais', maior ? maior.rotulo : '—', maior ? `${formatarMoeda(maior.valor)} em ${maior.quantidade} pedidos` : 'Sem descontos'],
        ['Promoções', formatarMoeda(r.promocoes), `${r.linhasPromocao} linhas (automático)`],
      ]} />

      <Seccao titulo="Por quem deu o desconto"
        exportar={() => tabela(`descontos-por-utilizador_${sufixo}`, ['Utilizador', 'Pedidos', 'Descontos (MT)'], r.porOperador.map((l) => [l.rotulo, l.quantidade, l.valor]))}>
        {r.porOperador.length === 0 ? <p className="text-sm text-slate-500">Nenhum desconto no período.</p> : (
          <table className="w-full text-left text-sm">
            <thead className="text-slate-600">
              <tr className="border-b border-slate-200">
                <th scope="col" className="py-2 pr-3">Utilizador</th>
                <th scope="col" className="py-2 pr-3 text-right">Pedidos</th>
                <th scope="col" className="py-2 pr-3 text-right">Descontos</th>
                <th scope="col" className="py-2 text-right">%</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 tabular-nums">
              {r.porOperador.map((l) => (
                <tr key={l.rotulo}>
                  <td className="py-1.5 pr-3 font-medium">{l.rotulo}</td>
                  <td className="py-1.5 pr-3 text-right">{l.quantidade}</td>
                  <td className="py-1.5 pr-3 text-right">{formatarMoeda(l.valor)}</td>
                  <td className="py-1.5 text-right text-slate-600">{percentagem(l.valor, r.total)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Seccao>

      <Seccao titulo="Pedido a pedido"
        exportar={() => tabela(`descontos_${sufixo}`, ['Pedido', 'Data/hora', 'Tipo', 'Mesa', 'Cliente', 'Antes (MT)', 'Desconto (MT)', '%', 'Total (MT)', 'Dado por'],
          r.lista.map((d) => [d.pedido, formatarDataHora(d.dataUtc), nomeTipo(d.tipo), d.mesa, d.cliente, d.subtotal, d.desconto, d.percentagem, d.total, d.dadoPor]))}>
        {r.lista.length === 0 ? <p className="text-sm text-slate-500">Nenhum desconto no período.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-2 pr-3">Pedido</th>
                  <th scope="col" className="py-2 pr-3">Data/hora</th>
                  <th scope="col" className="py-2 pr-3">Cliente</th>
                  <th scope="col" className="py-2 pr-3 text-right">Antes</th>
                  <th scope="col" className="py-2 pr-3 text-right">Desconto</th>
                  <th scope="col" className="py-2 pr-3 text-right">%</th>
                  <th scope="col" className="py-2 pr-3 text-right">Total</th>
                  <th scope="col" className="py-2">Dado por</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 tabular-nums">
                {r.lista.map((d) => (
                  <tr key={d.pedidoId}>
                    <td className="py-1.5 pr-3 font-medium">{d.pedido}<span className="text-xs text-slate-500"> · {d.mesa ? `Mesa ${d.mesa}` : nomeTipo(d.tipo)}</span></td>
                    <td className="py-1.5 pr-3">{formatarDataHora(d.dataUtc)}</td>
                    <td className="py-1.5 pr-3">{d.cliente ?? '—'}</td>
                    <td className="py-1.5 pr-3 text-right text-slate-600">{formatarMoeda(d.subtotal)}</td>
                    <td className="py-1.5 pr-3 text-right font-semibold">{formatarMoeda(d.desconto)}</td>
                    <td className="py-1.5 pr-3 text-right" title={d.percentagemEscrita ? `Escrito no POS: ${d.percentagemEscrita}` : 'Escrito em valor'}>
                      {d.percentagem.toLocaleString('pt-MZ')}%
                    </td>
                    <td className="py-1.5 pr-3 text-right text-slate-600">{formatarMoeda(d.total)}</td>
                    <td className="py-1.5">{d.dadoPor ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Seccao>

      <Metodologia>
        Pedidos pagos pela data do fecho. Desconto = o dado à mão no POS (permissão «Aplicar descontos»), em valor ou percentagem; «Dado por» é
        quem o aplicou pela última vez nesse pedido. O desconto das promoções é automático (regras dos produtos) e aparece só no total à parte.
        Pedidos cancelados ou estornados não contam (ver Anulações).
      </Metodologia>
    </div>
  )
}
