import type { ReactNode } from 'react'
import { api, query } from '../../api/cliente'
import { BarrasHorizontais } from '../../components/Graficos'
import { Alerta, Carregando, Vazio } from '../../components/ui'
import { useDados } from '../../hooks/useDados'
import type { AgrupamentoVendas, GrupoVendas, RelatorioVendasGrupo } from '../../types/api'
import { dataCurta } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'
import { Indicadores, Metodologia, Seccao } from './comum'
import { n3, percentagem, tabela } from './formato'

const PRODUTOS_NO_ECRA = 10

function Produtos({ g }: { g: GrupoVendas }) {
  return (
    <table className="w-full text-left text-sm">
      <tbody className="divide-y divide-slate-100 tabular-nums">
        {g.produtos.slice(0, PRODUTOS_NO_ECRA).map((p) => (
          <tr key={`${p.codigo}-${p.unidade}`}>
            <td className="py-1 pr-2" translate="no">{p.produto}</td>
            <td className="py-1 pr-2 text-right text-slate-500">{n3.format(p.quantidade)}{p.unidade === 'un' ? '' : ` ${p.unidade}`}</td>
            <td className="py-1 text-right">{formatarMoeda(p.total)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

/** Vendas por posto (o do caixa onde a conta foi paga) ou por zona da mesa: comparação, dias e o detalhe de cada um. */
export function VendasGrupoVista({ desde, ate, agrupamento, escolhidos, aoEscolher }: {
  desde: string; ate: string; agrupamento: AgrupamentoVendas
  /** Ids separados por vírgulas; null = todos. */
  escolhidos: string | null
  aoEscolher: (ids: string | null) => void
}) {
  const rel = useDados(() => api.get<RelatorioVendasGrupo>('/api/relatorios/vendas-grupo' + query({ desde, ate, agrupamento, grupos: escolhidos })), [desde, ate, agrupamento, escolhidos])
  const r = rel.dados
  if (rel.erro) return <Alerta tipo="erro">{rel.erro}</Alerta>
  if (!r || r.agrupamento !== agrupamento) return <Carregando />
  const zona = agrupamento === 'Zona'
  const um = zona ? 'Zona' : 'Posto'
  const outro = zona ? 'Posto' : 'Zona'
  const nome = zona ? 'zona' : 'posto'
  const sufixo = `${desde}_${ate}`
  const t = r.totais
  // Os botões seguem logo o toque, sem esperar pela resposta.
  const pedidos = new Set((escolhidos ?? '').split(','))
  const marcados = r.opcoes.filter((o) => pedidos.has(String(o.id))).map((o) => o.id)
  const alternar = (id: number) => {
    const novos = r.opcoes.filter((o) => (o.id === id ? !marcados.includes(id) : marcados.includes(o.id))).map((o) => o.id)
    aoEscolher(novos.length === 0 || novos.length === r.opcoes.length ? null : novos.join(','))
  }
  const totalDe = !r.filtrado ? 'Total' : zona ? 'Total das escolhidas' : 'Total dos escolhidos'
  const quantos = r.filtrado ? ` (${r.grupos.length} de ${r.opcoes.length})` : ''
  const comVendas = r.grupos.filter((g) => g.totais.vendas > 0)
  const dias = r.grupos.flatMap((g) => g.dias.map((d) => ({ ...d, nome: g.nome }))).sort((a, b) => a.dia.localeCompare(b.dia))
  const barras = (linhas: GrupoVendas['metodos'], total: number) =>
    <BarrasHorizontais linhas={linhas.map((m) => ({ rotulo: m.rotulo, valor: m.valor, extra: `(${m.quantidade}) · ${percentagem(m.valor, total)}` }))} />

  return (
    <div className={`space-y-4 ${rel.aCarregar ? 'opacity-60' : ''}`}>
      {r.opcoes.length > 1 && (
        <div role="group" aria-label={zona ? 'Zonas a ver' : 'Postos a ver'} className="flex flex-wrap items-center gap-2 print:hidden">
          <span className="text-sm text-slate-600">{zona ? 'Zonas' : 'Postos'}</span>
          <Escolha activo={marcados.length === 0} aoTocar={() => aoEscolher(null)}>{zona ? 'Todas' : 'Todos'}</Escolha>
          {r.opcoes.map((o) => (
            <Escolha key={o.id} activo={marcados.includes(o.id)} aoTocar={() => alternar(o.id)}>
              {o.id === 0 ? o.nome : <span translate="no">{o.nome}</span>}
            </Escolha>
          ))}
        </div>
      )}
      {r.filtrado && <p className="hidden text-sm font-medium print:block">{r.opcoes.filter((o) => o.escolhido).map((o) => o.nome).join(', ')}</p>}
      <Indicadores itens={[
        ['Total de vendas', formatarMoeda(t.total), 'Contas pagas no período'],
        ['Vendas', String(t.vendas), 'Contas pagas'],
        ['Média por venda', formatarMoeda(t.media), 'Total a dividir pelas vendas'],
        ['IVA incluído', formatarMoeda(t.iva), 'Já dentro do total'],
      ]} />
      {r.grupos.length === 0 ? <Vazio texto="Sem vendas no período." /> : (
        <>
          <Seccao titulo={(zona ? 'Vendas por zona' : 'Vendas por posto') + quantos}
            exportar={() => tabela(`vendas-por-${nome}_${sufixo}`, [um, 'Vendas', 'Média (MT)', 'Descontos (MT)', 'Sem IVA (MT)', 'IVA (MT)', 'Total (MT)', '%'],
              [...r.grupos.map((g) => [g.nome, g.totais.vendas, g.totais.media, g.totais.descontos, g.totais.semIva, g.totais.iva, g.totais.total, percentagem(g.totais.total, t.total)]),
                [totalDe, t.vendas, t.media, t.descontos, t.semIva, t.iva, t.total, percentagem(t.total, t.total)]])}>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[44rem] text-left text-sm">
                <thead className="text-slate-600">
                  <tr className="border-b border-slate-200">
                    <th scope="col" className="py-2 pr-2">{um}</th>
                    {['Vendas', 'Média', 'Descontos', 'Sem IVA', 'IVA', 'Total', '%'].map((c) => <th key={c} scope="col" className="py-2 pr-2 text-right last:pr-0">{c}</th>)}
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 tabular-nums">
                  {r.grupos.map((g) => <LinhaTotais key={g.id} nome={g.nome} t={g.totais} total={t.total} />)}
                </tbody>
                <tfoot className="border-t-2 border-slate-300 font-semibold tabular-nums"><LinhaTotais nome={totalDe} t={t} total={t.total} /></tfoot>
              </table>
            </div>
            {r.filtrado && r.totalGeral > 0 && (
              <p className="mt-3 text-sm text-slate-600">{zona
                ? `As zonas escolhidas são ${percentagem(t.total, r.totalGeral)} das vendas do restaurante (${formatarMoeda(r.totalGeral)}).`
                : `Os postos escolhidos são ${percentagem(t.total, r.totalGeral)} das vendas do restaurante (${formatarMoeda(r.totalGeral)}).`}</p>
            )}
          </Seccao>

          {comVendas.map((g) => (
            <Seccao key={g.id} titulo={`${g.nome} · ${formatarMoeda(g.totais.total)}`}
              exportar={() => tabela(`produtos-${nome}_${sufixo}`, [um, 'Código', 'Produto', 'Quantidade', 'Unidade', 'Total (MT)'],
                g.produtos.map((p) => [g.nome, p.codigo, p.produto, p.quantidade, p.unidade, p.total]))}>
              <div className="grid gap-6 lg:grid-cols-3">
                <div><h3 className="mb-2 text-sm font-medium text-slate-600">Formas de pagamento</h3>{barras(g.metodos, g.totais.total)}</div>
                <div><h3 className="mb-2 text-sm font-medium text-slate-600">{outro}</h3>{barras(g.cruzado, g.totais.total)}</div>
                <div><h3 className="mb-2 text-sm font-medium text-slate-600">Produtos mais vendidos</h3><Produtos g={g} /></div>
              </div>
            </Seccao>
          ))}

          {desde !== ate && dias.length > 0 && (
            <Seccao titulo="Por dia" exportar={() => tabela(`vendas-por-dia-e-${nome}_${sufixo}`, ['Dia', um, 'Vendas', 'Total (MT)'], dias.map((d) => [d.dia, d.nome, d.pedidos, d.total]))}>
              <div className="max-h-96 overflow-auto print:max-h-none">
                <table className="w-full text-left text-sm">
                  <thead className="sticky top-0 bg-superficie text-slate-600">
                    <tr className="border-b border-slate-200">
                      <th scope="col" className="py-2 pr-2">Dia</th><th scope="col" className="py-2 pr-2">{um}</th>
                      <th scope="col" className="py-2 pr-2 text-right">Vendas</th><th scope="col" className="py-2 text-right">Total</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100 tabular-nums">
                    {dias.map((d) => (
                      <tr key={`${d.dia}-${d.nome}`}>
                        <td className="py-1.5 pr-2">{dataCurta(d.dia)}</td><td className="py-1.5 pr-2 font-medium">{d.nome}</td>
                        <td className="py-1.5 pr-2 text-right">{d.pedidos}</td><td className="py-1.5 text-right">{formatarMoeda(d.total)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Seccao>
          )}
        </>
      )}
      <Metodologia>
        {zona ? <>Zona da mesa onde se fez o pedido; balcão, take away e delivery ficam em «Sem mesa».</> : <>Posto do caixa onde a conta foi paga.</>}{' '}
        <span>Os valores dos produtos são antes do desconto dado à conta. A exportação de cada quadro traz todos os produtos.</span>
      </Metodologia>
    </div>
  )
}

function Escolha({ activo, aoTocar, children }: { activo: boolean; aoTocar: () => void; children: ReactNode }) {
  return (
    <button type="button" aria-pressed={activo} onClick={aoTocar}
      className={`min-h-11 rounded-full px-4 text-sm font-medium ${activo ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>{children}</button>
  )
}

function LinhaTotais({ nome, t, total }: { nome: string; t: RelatorioVendasGrupo['totais']; total: number }) {
  return (
    <tr>
      <td className="py-1.5 pr-2 font-medium">{nome}</td>
      <td className="py-1.5 pr-2 text-right">{t.vendas}</td>
      {[t.media, t.descontos, t.semIva, t.iva, t.total].map((v, i) => <td key={i} className="py-1.5 pr-2 text-right">{formatarMoeda(v)}</td>)}
      <td className="py-1.5 text-right">{percentagem(t.total, total)}</td>
    </tr>
  )
}
