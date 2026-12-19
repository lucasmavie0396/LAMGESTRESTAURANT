import { Archive, ClipboardList, LayoutGrid, ReceiptText, Search, ShoppingBag, Store, Tags, Truck } from 'lucide-react'
import { BotaoCamara } from '../../components/BotaoCamara'
import { useAvisos } from '../../contexts/AvisosContext'
import { useSessao } from '../../contexts/SessaoContext'
import type { OpcoesPos, TipoPedido } from '../../types/api'
import type { Dialogo } from './tiposPos'

/** Barra do topo do POS: tipo de venda, preço de retalho, pedidos abertos, gaveta e pesquisa de produtos. */
export function BarraVenda({ modo, opcoes, podeGravar, totalAbertos, retalho, retalhoBloqueado, aoAlternarRetalho, pesquisa, aoPesquisar, aoLerCodigo, aoBalcao, aoAbrirDialogo, aoAbrirGaveta }: {
  /** Tipo da venda em curso; null = ainda por escolher. */
  modo: TipoPedido | null
  opcoes: OpcoesPos
  podeGravar: boolean
  totalAbertos: number
  /** null = sem botão; «por-configurar» = falta escolher a tabela nas Configurações. */
  retalho: boolean | 'por-configurar' | null
  retalhoBloqueado: boolean
  aoAlternarRetalho: () => void
  pesquisa: string
  aoPesquisar: (texto: string) => void
  aoLerCodigo: (codigo: string, daPesquisa?: boolean) => void
  aoBalcao: () => void
  aoAbrirDialogo: (d: Dialogo) => void
  aoAbrirGaveta: () => void
}) {
  const { tem } = useSessao()
  const avisos = useAvisos()
  const classeModo = (t: TipoPedido) => (modo === t ? 'btn-primario' : 'btn-secundario')

  return (
    <div className="flex flex-wrap items-center gap-2">
      {opcoes.balcao && (
        <button type="button" className={classeModo('Balcao')} aria-pressed={modo === 'Balcao'} onClick={aoBalcao} disabled={!podeGravar}>
          <Store className="h-4 w-4" aria-hidden /> Balcão
        </button>
      )}
      {modo === 'Balcao' && retalho === 'por-configurar' && (
        <button type="button" role="switch" aria-checked={false}
          onClick={() => avisos.erro('O preço de retalho ainda não está configurado: escolha a tabela em Configurações → Documentos e POS.')}
          className="min-h-11 rounded-lg bg-superficie px-3 text-sm font-semibold text-slate-400 ring-1 ring-slate-300"
          title="Escolha a tabela de retalho em Configurações → Documentos e POS">
          <Tags className="mr-1 inline h-4 w-4" aria-hidden /> Normal
        </button>
      )}
      {modo === 'Balcao' && typeof retalho === 'boolean' && (
        <button type="button" role="switch" aria-checked={retalho} onClick={aoAlternarRetalho} disabled={!podeGravar || retalhoBloqueado}
          className={`min-h-11 rounded-lg px-3 text-sm font-semibold ring-1 ${retalho ? 'bg-amber-500 text-white ring-amber-600' : 'bg-superficie text-slate-700 ring-slate-300'}`}
          title="Muda os preços desta venda para a tabela de retalho">
          <Tags className="mr-1 inline h-4 w-4" aria-hidden /> {retalho ? 'Retalho' : 'Normal'}
        </button>
      )}
      {opcoes.mesa && (
        <button type="button" className={classeModo('Mesa')} aria-pressed={modo === 'Mesa'} onClick={() => aoAbrirDialogo({ tipo: 'mesa' })} disabled={!podeGravar}>
          <LayoutGrid className="h-4 w-4" aria-hidden /> Mesa
        </button>
      )}
      {opcoes.takeAway && (
        <button type="button" className={classeModo('TakeAway')} aria-pressed={modo === 'TakeAway'} onClick={() => aoAbrirDialogo({ tipo: 'entrega', pedido: 'TakeAway' })} disabled={!podeGravar}>
          <ShoppingBag className="h-4 w-4" aria-hidden /> Take Away
        </button>
      )}
      {opcoes.delivery && (
        <button type="button" className={classeModo('Delivery')} aria-pressed={modo === 'Delivery'} onClick={() => aoAbrirDialogo({ tipo: 'entrega', pedido: 'Delivery' })} disabled={!podeGravar}>
          <Truck className="h-4 w-4" aria-hidden /> Delivery
        </button>
      )}
      <button type="button" className="btn-secundario" onClick={() => aoAbrirDialogo({ tipo: 'abertos' })}>
        <ClipboardList className="h-4 w-4" aria-hidden /> Abertos ({totalAbertos})
      </button>
      {tem('pagamentos.registar') && (
        <button type="button" className="btn-secundario" onClick={() => aoAbrirDialogo({ tipo: 'pagamento-fatura' })} disabled={!podeGravar}>
          <ReceiptText className="h-4 w-4" aria-hidden /> Pagamento de Fatura
        </button>
      )}
      {(tem('caixa.operar') || tem('pagamentos.registar')) && (
        <button type="button" className="btn-secundario" onClick={aoAbrirGaveta} disabled={!podeGravar} title="Abre a gaveta do dinheiro da impressora de pagamentos deste terminal">
          <Archive className="h-4 w-4" aria-hidden /> Abrir gaveta
        </button>
      )}
      {modo && (
        <div className="relative ml-auto min-w-48 flex-1 sm:max-w-xs">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" aria-hidden />
          <input type="search" className="campo pl-9" placeholder="Pesquisar produto ou código…" value={pesquisa} onChange={(e) => aoPesquisar(e.target.value)} aria-label="Pesquisar produto"
            onKeyDown={(e) => {
              if (e.key === 'Enter' && opcoes.codigoBarras && pesquisa.trim() && !pesquisa.includes(' ')) aoLerCodigo(pesquisa.trim(), true)
            }} />
        </div>
      )}
      {modo && <BotaoCamara compacto rotulo="Lançar produto pelo código de barras (câmara)" aoLer={(c) => c && aoLerCodigo(c)} />}
    </div>
  )
}
