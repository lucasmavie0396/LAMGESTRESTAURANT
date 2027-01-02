import { useEffect, useState } from 'react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Paginacao, Vazio } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { RelatorioVendasPagamento } from '../../types/api'
import { dataCurta } from '../../utils/datas'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { EscolhaGrupos } from './EscolhaGrupos'
import { percentagem, tabela } from './formato'

const TAMANHO = 50

interface LinhaCruzada { chave: string; rotulo: string; valores: number[] }

/** Uma linha por dia (ou por posto) e uma coluna por tipo de pagamento. */
function QuadroCruzado({ titulo, coluna, nome, tipos, linhas, totalDe, nomesProprios }: {
  titulo: string; coluna: string; nome: string; tipos: RelatorioVendasPagamento['tipos']; linhas: LinhaCruzada[]; totalDe: string; nomesProprios?: boolean
}) {
  const soma = (v: number[]) => v.reduce((a, b) => a + b, 0)
  const totais = tipos.map((t) => t.total)
  return (
    <Seccao titulo={titulo} exportar={() => tabela(nome, [coluna, ...tipos.map((t) => `${t.nome} (MT)`), 'Total (MT)'],
      [...linhas.map((l) => [l.rotulo, ...l.valores, soma(l.valores)]), [totalDe, ...totais, soma(totais)]])}>
      <div className="max-h-96 overflow-auto print:max-h-none">
        <table className="w-full whitespace-nowrap text-left text-sm">
          <thead className="sticky top-0 bg-superficie text-slate-600">
            <tr className="border-b border-slate-200">
              <th scope="col" className="py-2 pr-3">{coluna}</th>
              {tipos.map((t) => <th key={t.id} scope="col" className="py-2 pr-3 text-right">{t.nome}</th>)}
              <th scope="col" className="py-2 text-right">Total</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100 tabular-nums">
            {linhas.map((l) => (
              <tr key={l.chave}>
                <td className="py-1.5 pr-3 font-medium" translate={nomesProprios ? 'no' : undefined}>{l.rotulo}</td>
                {l.valores.map((v, i) => <td key={tipos[i].id} className="py-1.5 pr-3 text-right">{v ? formatarMoeda(v) : '—'}</td>)}
                <td className="py-1.5 text-right font-medium">{formatarMoeda(soma(l.valores))}</td>
              </tr>
            ))}
          </tbody>
          <tfoot className="border-t-2 border-slate-300 font-semibold tabular-nums">
            <tr>
              <td className="py-1.5 pr-3">{totalDe}</td>
              {totais.map((v, i) => <td key={tipos[i].id} className="py-1.5 pr-3 text-right">{formatarMoeda(v)}</td>)}
              <td className="py-1.5 text-right">{formatarMoeda(soma(totais))}</td>
            </tr>
          </tfoot>
        </table>
      </div>
    </Seccao>
  )
}

/** Vendas por tipo de pagamento: comparação, por dia, por posto e os pagamentos um a um (para conferir com o extracto). */
export function VendasPagamentoVista({ desde, ate, escolhidos, aoEscolher }: {
  desde: string; ate: string
  /** Ids separados por vírgulas; null = todos. */
  escolhidos: string | null
  aoEscolher: (ids: string | null) => void
}) {
  const [pagina, setPagina] = useState(1)
  useEffect(() => setPagina(1), [desde, ate, escolhidos])
  const pedir = (extra: Record<string, string | number | boolean>) =>
    api.get<RelatorioVendasPagamento>('/api/relatorios/vendas-pagamento' + query({ desde, ate, tipos: escolhidos, ...extra }))
  const rel = useDados(() => pedir({ pagina, tamanho: TAMANHO }), [desde, ate, escolhidos, pagina])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r) return <Carregando />
  const sufixo = `${desde}_${ate}`
  const totalDe = r.filtrado ? 'Total dos escolhidos' : 'Total'
  const titulo = 'Vendas por tipo de pagamento' + (r.filtrado ? ` (${r.tipos.length} de ${r.opcoes.length})` : '')

  const dias = [...new Set(r.tipos.flatMap((t) => t.dias.map((d) => d.dia)))].sort()
    .map((dia) => ({ chave: dia, rotulo: dataCurta(dia), valores: r.tipos.map((t) => t.dias.find((d) => d.dia === dia)?.total ?? 0) }))
  const postos = [...new Set(r.tipos.flatMap((t) => t.postos.map((p) => p.rotulo)))].sort((a, b) => a.localeCompare(b))
    .map((posto) => ({ chave: posto, rotulo: posto, valores: r.tipos.map((t) => t.postos.find((p) => p.rotulo === posto)?.valor ?? 0) }))

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <EscolhaGrupos titulo="Tipos de pagamento a ver" rotulo="Tipos" todos="Todos" opcoes={r.opcoes} escolhidos={escolhidos} aoEscolher={aoEscolher} textoTraduzivel={() => true} />
      {r.filtrado && <p className="hidden text-sm font-medium print:block">{r.opcoes.filter((o) => o.escolhido).map((o) => o.nome).join(', ')}</p>}
      <Indicadores itens={[
        ['Total pago', formatarMoeda(r.total), 'Contas pagas no período'],
        ['Pagamentos', String(r.pagamentos), 'Uma conta pode ter vários'],
        ['Média por pagamento', formatarMoeda(r.media), 'Total a dividir pelos pagamentos'],
        ...(r.semEntrada > 0 ? [['Sem dinheiro novo', formatarMoeda(r.semEntrada), 'Crédito, sinais e Cartão Evento'] as [string, string, string]] : []),
      ]} />
      {r.tipos.length === 0 ? <Vazio texto="Sem vendas no período." /> : (
        <>
          <Seccao titulo={titulo}
            exportar={() => tabela(`vendas-por-pagamento_${sufixo}`, ['Tipo', 'Pagamentos', 'Média (MT)', 'Total (MT)', '%'],
              [...r.tipos.map((t) => [t.nome, t.pagamentos, t.media, t.total, percentagem(t.total, r.total)]), [totalDe, r.pagamentos, r.media, r.total, percentagem(r.total, r.total)]])}>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="text-slate-600">
                  <tr className="border-b border-slate-200">
                    <th scope="col" className="py-2 pr-2">Tipo</th>
                    {['Pagamentos', 'Média', 'Total', '%'].map((c) => <th key={c} scope="col" className="py-2 pr-2 text-right last:pr-0">{c}</th>)}
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 tabular-nums">
                  {r.tipos.map((t) => (
                    <tr key={t.id}>
                      <td className="py-1.5 pr-2 font-medium">{t.nome}{t.semEntrada && <span className="ml-2 text-xs font-normal text-slate-500">não é dinheiro novo</span>}</td>
                      <td className="py-1.5 pr-2 text-right">{t.pagamentos}</td>
                      <td className="py-1.5 pr-2 text-right">{formatarMoeda(t.media)}</td>
                      <td className="py-1.5 pr-2 text-right">{formatarMoeda(t.total)}</td>
                      <td className="py-1.5 text-right">{percentagem(t.total, r.total)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot className="border-t-2 border-slate-300 font-semibold tabular-nums">
                  <tr>
                    <td className="py-1.5 pr-2">{totalDe}</td>
                    <td className="py-1.5 pr-2 text-right">{r.pagamentos}</td>
                    <td className="py-1.5 pr-2 text-right">{formatarMoeda(r.media)}</td>
                    <td className="py-1.5 pr-2 text-right">{formatarMoeda(r.total)}</td>
                    <td className="py-1.5 text-right">{percentagem(r.total, r.total)}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
            {r.filtrado && r.totalGeral > 0 && (
              <p className="mt-3 text-sm text-slate-600">{`Os tipos escolhidos são ${percentagem(r.total, r.totalGeral)} de tudo o que foi pago (${formatarMoeda(r.totalGeral)}).`}</p>
            )}
          </Seccao>
          {r.pagamentos > 0 && (
            <>
              {desde !== ate && <QuadroCruzado titulo="Por dia" coluna="Dia" nome={`pagamentos-por-dia_${sufixo}`} tipos={r.tipos} linhas={dias} totalDe={totalDe} />}
              <QuadroCruzado titulo="Por posto" coluna="Posto" nome={`pagamentos-por-posto_${sufixo}`} tipos={r.tipos} linhas={postos} totalDe={totalDe} nomesProprios />
              <Seccao titulo="Pagamentos, um a um"
                exportar={async () => tabela(`pagamentos_${sufixo}`, ['Data/hora', 'Pedido', 'Posto', 'Tipo', 'Referência', 'Valor (MT)'],
                  (await pedir({ todas: true })).lista.itens.map((p) => [formatarDataHora(p.dataUtc), p.pedido, p.posto, p.tipo, p.referencia, p.valor]))}>
                <div className="overflow-x-auto">
                  <table className="w-full whitespace-nowrap text-left text-sm">
                    <thead className="text-slate-600">
                      <tr className="border-b border-slate-200">
                        {['Data/hora', 'Pedido', 'Posto', 'Tipo', 'Referência'].map((c) => <th key={c} scope="col" className="py-2 pr-3">{c}</th>)}
                        <th scope="col" className="py-2 text-right">Valor</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100 tabular-nums">
                      {r.lista.itens.map((p) => (
                        <tr key={p.id}>
                          <td className="py-1.5 pr-3">{formatarDataHora(p.dataUtc)}</td>
                          <td className="py-1.5 pr-3 font-medium">{p.pedido}</td>
                          <td className="py-1.5 pr-3" translate="no">{p.posto}</td>
                          <td className="py-1.5 pr-3">{p.tipo}</td>
                          <td className="py-1.5 pr-3 text-slate-600" translate="no">{p.referencia ?? '—'}</td>
                          <td className="py-1.5 text-right">{formatarMoeda(p.valor)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                {r.lista.total > TAMANHO && <div className="mt-2"><Paginacao pagina={pagina} tamanho={TAMANHO} total={r.lista.total} aoMudar={setPagina} /></div>}
              </Seccao>
            </>
          )}
        </>
      )}
      <Metodologia>
        Uma conta paga de duas formas conta em cada tipo só a parte que lhe cabe. Conta no dia em que a conta fechou e no posto que recebeu. Gorjetas, pagamentos anulados e contas estornadas ficam de fora. Factura a crédito, sinal de reserva e Cartão Evento pagam a conta, mas não são dinheiro novo.
      </Metodologia>
    </div>
  )
}
