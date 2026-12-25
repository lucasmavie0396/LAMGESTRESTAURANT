import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Vazio } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { DiaPeriodico, DocumentoPeriodico, RelatorioPeriodico, SeriePeriodica, TotalPeriodico } from '../../types/api'
import { dataCurta, horaLocal } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { BotoesExportar, Indicadores, Metodologia, Seccao } from './comum'
import { corSinal, numeracao, tabela } from './formato'

const NOME_SERIE: Record<SeriePeriodica, string> = {
  VD: 'Vendas a dinheiro', FT: 'Facturas', NC: 'Notas de crédito', RC: 'Recibos', CT: 'Cotações', RR: 'Recibos de reserva',
}
const DIAS = ['Domingo', 'Segunda-feira', 'Terça-feira', 'Quarta-feira', 'Quinta-feira', 'Sexta-feira', 'Sábado']
const nomeDia = (iso: string) => DIAS[new Date(`${iso}T00:00:00Z`).getUTCDay()]

function Valores({ valor, soma = true }: { valor: Omit<TotalPeriodico, 'documentos'>; soma?: boolean }) {
  return (
    <>
      <td className="py-1.5 pr-2 text-right">{soma ? formatarMoeda(valor.semIva) : '—'}</td>
      <td className="py-1.5 pr-2 text-right">{soma ? formatarMoeda(valor.iva) : '—'}</td>
      <td className="py-1.5 text-right">{formatarMoeda(valor.total)}</td>
    </>
  )
}

function Cabecalho({ colunas }: { colunas: string[] }) {
  return (
    <thead className="text-slate-600">
      <tr className="border-b border-slate-200">
        {colunas.map((c) => <th key={c} scope="col" className="py-2 pr-2">{c}</th>)}
        {['Sem IVA', 'IVA', 'Total'].map((c) => <th key={c} scope="col" className="w-32 py-2 pr-2 text-right last:pr-0">{c}</th>)}
      </tr>
    </thead>
  )
}

function Referencia({ d }: { d: DocumentoPeriodico }) {
  if (!d.referencia) return null
  return (
    <span className="text-slate-500">
      {' · '}{d.serie === 'NC' ? <>corrige</> : d.serie === 'RC' ? <>paga</> : <>reserva n.º</>}{' '}<span translate="no">{d.referencia}</span>
    </span>
  )
}

function Dia({ dia, detalhado }: { dia: DiaPeriodico; detalhado: boolean }) {
  return (
    <section className="cartao break-inside-avoid overflow-x-auto p-4" aria-label={dataCurta(dia.dia)}>
      <div className="mb-2 flex flex-wrap items-center justify-between gap-2">
        <h2 className="font-semibold"><span>{nomeDia(dia.dia)}</span>, <span>{dataCurta(dia.dia)}</span></h2>
        <p className="font-semibold tabular-nums">{formatarMoeda(dia.total.total)}</p>
      </div>
      <table className="w-full min-w-[40rem] text-left text-sm">
        <Cabecalho colunas={detalhado ? ['Hora', 'Número', 'Cliente'] : ['Documento', 'Qtd.', 'Numeração']} />
        <tbody className="divide-y divide-slate-100 tabular-nums">
          {detalhado
            ? dia.documentos.map((d) => (
              <tr key={d.numero} className={d.soma ? corSinal(d.total) : 'text-slate-500'}>
                <td className="py-1.5 pr-2">{horaLocal(d.dataUtc)}</td>
                <td className="py-1.5 pr-2" translate="no">{d.numero}{d.soma ? '' : ' *'}</td>
                <td className="py-1.5 pr-2">
                  <span translate="no">{d.cliente}</span><Referencia d={d} />
                  {d.anulado && <span className="ml-2 rounded bg-slate-200 px-1.5 text-xs font-medium text-slate-700">Anulado</span>}
                </td>
                <Valores valor={d.anulado ? { semIva: 0, iva: 0, total: 0 } : d} soma={d.soma} />
              </tr>
            ))
            : dia.linhas.map((l) => (
              <tr key={l.serie} className={l.soma ? corSinal(l.total) : 'text-slate-500'}>
                <td className="py-1.5 pr-2"><span>{NOME_SERIE[l.serie]}</span>{l.soma ? '' : ' *'}</td>
                <td className="py-1.5 pr-2">{l.quantidade}{l.anulados > 0 && <span className="text-xs">{' + '}{l.anulados}{' '}<span>anulados</span></span>}</td>
                <td className="py-1.5 pr-2" translate="no">{numeracao(l.primeiro, l.ultimo)}</td>
                <Valores valor={l} soma={l.soma} />
              </tr>
            ))}
        </tbody>
        <tfoot className="border-t-2 border-slate-300 font-semibold tabular-nums">
          <tr><td colSpan={3} className="py-2">Total facturado do dia</td><Valores valor={dia.total} /></tr>
        </tfoot>
      </table>
    </section>
  )
}

/** Relatório Periódico: documentos emitidos em cada dia (por tipo ou um a um), o IVA do dia e a soma de todos os dias. */
export function RelatorioPeriodicoVista({ desde, ate, detalhado, aoMudarDetalhado }: { desde: string; ate: string; detalhado: boolean; aoMudarDetalhado: (sim: boolean) => void }) {
  const rel = useDados(() => api.get<RelatorioPeriodico>('/api/relatorios/periodico' + query({ desde, ate, detalhado: String(detalhado) })), [desde, ate, detalhado])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r) return <Carregando />
  const sufixo = `${desde}_${ate}`
  const valores = (v: Omit<TotalPeriodico, 'documentos'>, soma = true) => [soma ? v.semIva : null, soma ? v.iva : null, v.total]
  const exportar = () => r.detalhado
    ? tabela(`relatorio-periodico-detalhado_${sufixo}`, ['Dia', 'Hora', 'Documento', 'Número', 'Cliente', 'Referência', 'Estado', 'Sem IVA (MT)', 'IVA (MT)', 'Total (MT)'],
      r.dias.flatMap((d) => d.documentos.map((x) => [d.dia, horaLocal(x.dataUtc), NOME_SERIE[x.serie], x.numero, x.cliente, x.referencia, x.anulado ? 'Anulado' : 'Emitido',
        ...(x.anulado ? [null, null, null] : valores(x, x.soma))])))
    : tabela(`relatorio-periodico_${sufixo}`, ['Dia', 'Documento', 'Quantidade', 'Anulados', 'Primeiro', 'Último', 'Sem IVA (MT)', 'IVA (MT)', 'Total (MT)'],
      r.dias.flatMap((d) => [...d.linhas.map((x) => [d.dia, NOME_SERIE[x.serie], x.quantidade, x.anulados, x.primeiro, x.ultimo, ...valores(x, x.soma)]),
        [d.dia, 'Total facturado do dia', d.total.documentos, null, null, null, ...valores(d.total)]]))

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      <div className="flex flex-wrap items-center justify-between gap-2 print:hidden">
        <div role="radiogroup" aria-label="Tipo de folha" className="flex flex-wrap gap-1 rounded-lg bg-slate-100 p-1">
          {([[false, 'Resumido'], [true, 'Detalhado']] as const).map(([v, t]) => (
            <button key={t} type="button" role="radio" aria-checked={v === detalhado} onClick={() => aoMudarDetalhado(v)}
              className={`min-h-10 rounded-md px-3 text-sm font-medium ${v === detalhado ? 'bg-superficie text-primaria-700 shadow' : 'text-slate-600'}`}>{t}</button>
          ))}
        </div>
        <BotoesExportar titulo="Relatório Periódico" exportar={exportar} />
      </div>
      <Indicadores itens={[
        ['Total facturado', formatarMoeda(r.total.total), 'Vendas a dinheiro e facturas, menos notas de crédito'],
        ['Total do IVA', formatarMoeda(r.total.iva), 'Soma do IVA de todos os dias'],
        ['Total sem IVA', formatarMoeda(r.total.semIva), 'Base sem imposto'],
        ['Documentos', String(r.total.documentos), 'Os que contam na facturação'],
      ]} />
      {r.cortado && <Alerta tipo="aviso">Mostram-se só os primeiros 5000 documentos: escolha um período mais curto. Os totais contam todos.</Alerta>}
      {r.dias.length === 0 ? <Vazio texto="Sem documentos emitidos neste período." /> : (
        <>
          {r.dias.map((d) => <Dia key={d.dia} dia={d} detalhado={r.detalhado} />)}
          <Seccao titulo="Soma de todos os dias" exportar={() => tabela(`relatorio-periodico-dias_${sufixo}`, ['Dia', 'Documentos', 'Sem IVA (MT)', 'IVA (MT)', 'Total (MT)'],
            [...r.dias.map((d) => [d.dia, d.total.documentos, ...valores(d.total)]), ['TOTAL', r.total.documentos, ...valores(r.total)]])}>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[32rem] text-left text-sm">
                <Cabecalho colunas={['Dia', 'Documentos']} />
                <tbody className="divide-y divide-slate-100 tabular-nums">
                  {r.dias.map((d) => (
                    <tr key={d.dia}><td className="py-1.5 pr-2 font-medium">{dataCurta(d.dia)}</td><td className="py-1.5 pr-2">{d.total.documentos}</td><Valores valor={d.total} /></tr>
                  ))}
                </tbody>
                <tfoot className="border-t-2 border-slate-300 font-semibold tabular-nums">
                  <tr><td className="py-2 pr-2">Total do período</td><td className="py-2 pr-2">{r.total.documentos}</td><Valores valor={r.total} /></tr>
                </tfoot>
              </table>
            </div>
          </Seccao>
        </>
      )}
      <Metodologia>
        * Não somam na facturação: o recibo paga uma factura já contada, a cotação é uma proposta e o recibo de reserva é um sinal. As notas de crédito descontam
        no dia em que são emitidas, por isso os totais podem ser diferentes dos de «IVA e descontos». Os dias sem documentos não aparecem.
      </Metodologia>
    </div>
  )
}
