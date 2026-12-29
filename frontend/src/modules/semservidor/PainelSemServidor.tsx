import { useState } from 'react'
import { ArrowLeft, Loader2, Minus, Pencil, Plus, Send, Trash2 } from 'lucide-react'
import { Alerta, Etiqueta, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import type { Mesa, Produto } from '../../types/api'
import { precoNaTabela } from '../../types/catalogo'
import type { ContaCopia } from '../../types/vendas'
import { formatarHora, formatarMoeda } from '../../utils/formatar'
import { avisoMesaDeOutro, mesaDeOutro } from '../../utils/mesas'
import { apagarEspera, guardarEspera, juntarProduto, novaEspera, totalEspera, type ItemEspera, type PedidoEspera } from '../../utils/pedidosEspera'
import { DialogoAcompanhamentos } from '../pos/DialogoAcompanhamentos'
import { GrelhaProdutos } from '../pos/GrelhaProdutos'
import { enviarEspera, nomeContaCopia, situacaoEspera, type DestinoEspera } from './destinosEspera'
import type { CopiaMenu, CopiaMesas } from './useCopiaMesas'

type Vista = { tipo: 'lista' } | { tipo: 'mesa'; mesaId: number } | { tipo: 'anotar'; pedido: PedidoEspera; voltarA: number | null }

interface Props {
  ligado: boolean
  mesas: CopiaMesas | null
  menu: CopiaMenu | null
  /** A cópia já é a de depois de o servidor voltar. */
  actual: boolean
  /** Pedidos em espera que este utilizador pode ver e enviar. */
  espera: PedidoEspera[]
  utilizador: { id: number; nomeCompleto: string }
  veOutros: boolean
  aoActualizar: () => Promise<void>
  aoFechar: () => void
}

const quantidadeTexto = (q: number) => q.toLocaleString('pt-PT', { maximumFractionDigits: 3 })

/** Tablet sem servidor: consultar as mesas da última cópia e anotar pedidos; com servidor, rever e enviar os que ficaram em espera. */
export function PainelSemServidor({ ligado, mesas, menu, actual, espera, utilizador, veOutros, aoActualizar, aoFechar }: Props) {
  const avisos = useAvisos()
  const [vista, setVista] = useState<Vista>({ tipo: 'lista' })
  const [aEnviar, setAEnviar] = useState<string | null>(null)
  const naoGravou = () => avisos.erro('O tablet não conseguiu gravar. Escreva este pedido em papel.')

  const anotar = (mesa: Mesa, conta: ContaCopia | null) => {
    const aberto = espera.find((p) => p.mesaId === mesa.id && p.pedidoId === (conta?.id ?? null) && !p.semResposta && p.utilizadorId === utilizador.id)
    setVista({ tipo: 'anotar', voltarA: mesa.id, pedido: aberto ?? novaEspera({
      mesaId: mesa.id, mesaNome: mesa.nome, pedidoId: conta?.id ?? null, conta: conta ? nomeContaCopia(conta) : null,
      utilizadorId: utilizador.id, utilizador: utilizador.nomeCompleto,
    }) })
  }
  const enviar = async (p: PedidoEspera, destino: DestinoEspera, reservada: boolean) => {
    setAEnviar(p.chave)
    const r = await enviarEspera(p, destino, reservada)
    if (r.ok) avisos.sucesso(r.mensagem)
    else avisos.erro(r.mensagem)
    // As mesas mudaram: relê-as antes de deixar enviar o seguinte (sem ficar preso se a rede voltou a cair).
    await Promise.race([aoActualizar(), new Promise((r) => setTimeout(r, 5_000))])
    setAEnviar(null)
  }
  const apagar = (p: PedidoEspera) => {
    const pergunta = p.semResposta
      ? `O pedido da mesa ${p.mesaNome} pode já ter entrado no servidor. Apagar do tablet?`
      : `Apagar o pedido em espera da mesa ${p.mesaNome}? Não será enviado.`
    if (window.confirm(pergunta) && !apagarEspera(p.chave)) naoGravou()
  }

  const mesa = vista.tipo === 'mesa' ? mesas?.mesas.find((m) => m.id === vista.mesaId) : undefined
  const titulo = vista.tipo === 'anotar' ? `Mesa ${vista.pedido.mesaNome}${vista.pedido.conta ? ` · ${vista.pedido.conta}` : ''}`
    : mesa ? `Mesa ${mesa.nome}` : ligado ? 'Pedidos em espera' : 'Mesas sem servidor'
  const voltar = () => {
    if (vista.tipo === 'lista') return aoFechar()
    setVista(vista.tipo === 'anotar' && vista.voltarA !== null && !ligado ? { tipo: 'mesa', mesaId: vista.voltarA } : { tipo: 'lista' })
  }

  return (
    <section aria-label={ligado ? 'Pedidos em espera' : 'Mesas sem servidor'} className="flex min-h-0 flex-1 flex-col gap-3 p-3 lg:p-4">
      <div className="flex flex-wrap items-center gap-3">
        <button type="button" className="btn-secundario min-h-11" onClick={voltar}><ArrowLeft className="h-5 w-5" aria-hidden /> Voltar</button>
        <h1 className="text-lg font-semibold">{titulo}</h1>
        {!ligado && mesas && <Etiqueta cor="amarelo">{`Dados das ${formatarHora(mesas.geradaEmUtc)}`}</Etiqueta>}
      </div>

      {vista.tipo === 'anotar' && menu
        ? <Anotar inicial={vista.pedido} menu={menu} aoConcluir={voltar} aoFalhar={naoGravou}
            tabelaPrecoId={mesas?.zonas.find((z) => z.id === mesas.mesas.find((m) => m.id === vista.pedido.mesaId)?.zonaId)?.tabelaPrecoId ?? null} />
        : (
          <div className="min-h-0 flex-1 space-y-4 overflow-y-auto">
            {!ligado && vista.tipo === 'lista' && (
              <Alerta tipo="aviso">
                Só consulta: as alterações feitas depois desta hora, neste ou noutro aparelho, não aparecem. Os pedidos em espera não saem na cozinha até o servidor voltar: avise-a de viva voz ou em papel.
              </Alerta>
            )}
            {vista.tipo === 'lista' && (espera.length > 0 || ligado) && (
              <Lista ligado={ligado} actual={actual} mesas={mesas} espera={espera} aEnviar={aEnviar} utilizadorId={utilizador.id} veOutros={veOutros}
                podeAlterar={!!menu} aoAlterar={(p) => setVista({ tipo: 'anotar', pedido: p, voltarA: null })} aoApagar={apagar} aoEnviar={(p, d, r) => void enviar(p, d, r)} />
            )}
            {vista.tipo === 'lista' && !ligado && (mesas
              ? <Mapa mesas={mesas} espera={espera} aoEscolher={(m) => {
                  if (mesaDeOutro(m, utilizador.id, veOutros)) avisos.erro(avisoMesaDeOutro(m))
                  else setVista({ tipo: 'mesa', mesaId: m.id })
                }} />
              : <Vazio texto="Este tablet ainda não tinha copiado as mesas quando o servidor deixou de responder." />)}
            {mesa && mesas && (
              <Contas mesa={mesa} contas={mesas.contas.filter((c) => c.mesaId === mesa.id)} podeAnotar={!!menu} aoAnotar={(c) => anotar(mesa, c)} />
            )}
          </div>
        )}
    </section>
  )
}

function Lista({ ligado, actual, mesas, espera, aEnviar, utilizadorId, veOutros, podeAlterar, aoAlterar, aoApagar, aoEnviar }: {
  ligado: boolean
  actual: boolean
  mesas: CopiaMesas | null
  espera: PedidoEspera[]
  aEnviar: string | null
  utilizadorId: number
  veOutros: boolean
  podeAlterar: boolean
  aoAlterar: (p: PedidoEspera) => void
  aoApagar: (p: PedidoEspera) => void
  aoEnviar: (p: PedidoEspera, destino: DestinoEspera, reservada: boolean) => void
}) {
  if (espera.length === 0) return <Vazio texto="Não há pedidos em espera." />
  return (
    <div className="space-y-2">
      <h2 className="font-semibold">{`Em espera (${espera.length})`}</h2>
      <ul className="grid gap-3 md:grid-cols-2">
        {espera.map((p) => {
          // Sem resposta: repete-se tal como foi, mesmo que a mesa já tenha mudado (pode ter sido este pedido a mudá-la).
          const s = p.semResposta ? { previsto: { pedidoId: p.pedidoId, rotulo: 'Enviar de novo' }, aviso: null, escolhas: [], reservada: false }
            : ligado && actual && mesas ? situacaoEspera(p, mesas, utilizadorId, veOutros) : null
          return (
            <li key={p.chave} className="cartao space-y-3 p-4" aria-label={`Pedido em espera da mesa ${p.mesaNome}`}>
              <div className="flex items-start justify-between gap-2">
                <div>
                  <p className="font-semibold">Mesa <span translate="no">{p.mesaNome}{p.conta ? ` · ${p.conta}` : ''}</span></p>
                  <p className="text-sm text-slate-600">{`Anotado às ${formatarHora(p.anotadoEmUtc)}`} · <span translate="no">{p.utilizador}</span></p>
                </div>
                <span className="font-semibold tabular-nums">{formatarMoeda(totalEspera(p))}</span>
              </div>
              <ItensEspera itens={p.itens} />
              {p.erro && <Alerta tipo="erro">{p.erro}</Alerta>}
              {ligado && s?.aviso && <Alerta tipo="aviso">{s.aviso}</Alerta>}
              {ligado && s?.reservada && !p.semResposta && <Alerta tipo="aviso">Esta mesa está reservada. Ao enviar, confirma que a ocupa.</Alerta>}
              <div className="flex flex-wrap gap-2">
                {ligado && !s && <span className="flex items-center gap-2 text-sm text-slate-600"><Loader2 className="h-4 w-4 animate-spin" aria-hidden /> A ver como estão as mesas…</span>}
                {ligado && s && (s.previsto ? [s.previsto] : s.escolhas).map((d) => (
                  <button key={d.pedidoId ?? 'nova'} type="button" className="btn-primario min-h-11" disabled={aEnviar !== null} onClick={() => aoEnviar(p, d, s.reservada)}>
                    {aEnviar === p.chave ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Send className="h-4 w-4" aria-hidden />} <span>{d.rotulo}</span>
                  </button>
                ))}
                {!p.semResposta && (
                  <button type="button" className="btn-secundario min-h-11" disabled={!podeAlterar || aEnviar !== null} onClick={() => aoAlterar(p)}><Pencil className="h-4 w-4" aria-hidden /> Alterar</button>
                )}
                <button type="button" className="btn-secundario min-h-11" disabled={aEnviar !== null} onClick={() => aoApagar(p)}><Trash2 className="h-4 w-4" aria-hidden /> Apagar</button>
              </div>
            </li>
          )
        })}
      </ul>
    </div>
  )
}

function ItensEspera({ itens }: { itens: ItemEspera[] }) {
  return (
    <ul className="space-y-1 text-sm">
      {itens.map((i, n) => (
        <li key={n} translate="no">
          {quantidadeTexto(i.quantidade)} × {i.nome}
          {(i.acompanhamentosTexto || i.observacoes) && <span className="block text-slate-600">{[i.acompanhamentosTexto, i.observacoes].filter(Boolean).join(' · ')}</span>}
        </li>
      ))}
    </ul>
  )
}

function Mapa({ mesas, espera, aoEscolher }: { mesas: CopiaMesas; espera: PedidoEspera[]; aoEscolher: (m: Mesa) => void }) {
  const zonas = [...new Map(mesas.mesas.filter((m) => m.activo).map((m) => [m.zonaId, m.zonaNome]))]
  return (
    <>
      {zonas.map(([id, nome]) => (
        <div key={id}>
          <h2 className="mb-2 font-semibold" translate="no">{nome}</h2>
          <div className="grid grid-cols-[repeat(auto-fill,minmax(8.5rem,1fr))] gap-2">
            {mesas.mesas.filter((m) => m.zonaId === id && m.activo).map((m) => {
              const ocupada = m.pedidosAbertos > 0
              return (
                <button key={m.id} type="button" onClick={() => aoEscolher(m)} disabled={m.estado === 'Indisponivel'}
                  className={`min-h-20 rounded-xl border-2 p-3 text-left disabled:opacity-50 ${ocupada ? 'border-amber-400 bg-amber-50 text-amber-900' : 'border-slate-200 bg-superficie'}`}>
                  <span className="block font-semibold" translate="no">{m.nome}</span>
                  <span className="block text-sm">{ocupada ? formatarMoeda(m.totalAberto) : m.estado === 'Reservada' ? 'Reservada' : 'Livre'}</span>
                  {espera.some((p) => p.mesaId === m.id) && <span className="text-xs font-semibold text-primaria-700">Em espera</span>}
                </button>
              )
            })}
          </div>
        </div>
      ))}
    </>
  )
}

function Contas({ mesa, contas, podeAnotar, aoAnotar }: { mesa: Mesa; contas: ContaCopia[]; podeAnotar: boolean; aoAnotar: (c: ContaCopia | null) => void }) {
  if (contas.length === 0) return (
    <Vazio texto="Mesa livre na última cópia.">
      <button type="button" className="btn-primario min-h-12" disabled={!podeAnotar} onClick={() => aoAnotar(null)}><Plus className="h-5 w-5" aria-hidden /> Anotar pedido</button>
    </Vazio>
  )
  return (
    <div className="grid gap-3 md:grid-cols-2">
      {contas.map((c) => (
        <article key={c.id} className="cartao space-y-3 p-4" aria-label={`Conta ${c.numero}`}>
          <div className="flex justify-between gap-2">
            <p className="font-semibold" translate="no">{nomeContaCopia(c)}</p>
            <p className="text-lg font-semibold tabular-nums">{formatarMoeda(c.total)}</p>
          </div>
          {mesa.responsavel && <p className="text-sm text-slate-600" translate="no">{mesa.responsavel}</p>}
          <ul className="space-y-1 text-sm">
            {c.itens.map((i, n) => (
              <li key={n} className="flex justify-between gap-3">
                <span>
                  <span translate="no">{quantidadeTexto(i.quantidade)} × {i.nomeProduto}</span> {!i.enviado && <Etiqueta cor="amarelo">Por enviar</Etiqueta>}
                  {(i.acompanhamentos || i.observacoes) && <span className="block text-slate-600" translate="no">{[i.acompanhamentos, i.observacoes].filter(Boolean).join(' · ')}</span>}
                </span>
                <span className="shrink-0 tabular-nums">{formatarMoeda(i.total)}</span>
              </li>
            ))}
          </ul>
          {c.emDivida !== c.total && <p className="text-right text-sm">Por pagar: <strong className="tabular-nums">{formatarMoeda(c.emDivida)}</strong></p>}
          <button type="button" className="btn-primario min-h-12 w-full justify-center" disabled={!podeAnotar} onClick={() => aoAnotar(c)}><Plus className="h-5 w-5" aria-hidden /> Anotar pedido</button>
        </article>
      ))}
    </div>
  )
}

/** Escolha dos produtos. Cada toque fica logo gravado no tablet: desligar-se a meio não perde nada. */
function Anotar({ inicial, menu, tabelaPrecoId, aoConcluir, aoFalhar }: {
  inicial: PedidoEspera
  menu: CopiaMenu
  tabelaPrecoId: number | null
  aoConcluir: () => void
  aoFalhar: () => void
}) {
  const avisos = useAvisos()
  const [pedido, setPedido] = useState(inicial)
  const [categoriaId, setCategoriaId] = useState<number | null | undefined>(undefined)
  const [pesquisa, setPesquisa] = useState('')
  const [comAcompanhamentos, setComAcompanhamentos] = useState<Produto | null>(null)

  const mudar = (m: Partial<PedidoEspera>) => {
    const novo = { ...pedido, ...m, erro: null }
    if (guardarEspera(novo)) setPedido(novo)
    else aoFalhar()
  }
  const mudarItem = (n: number, m: Partial<ItemEspera> | null) =>
    mudar({ itens: m ? pedido.itens.map((i, x) => (x === n ? { ...i, ...m } : i)) : pedido.itens.filter((_, x) => x !== n) })
  const lancar = (produto: Produto, opcoes: number[] = []) => {
    const nomes = (menu.acompanhamentos[produto.id] ?? []).flatMap((g) => g.opcoes).filter((o) => opcoes.includes(o.id)).map((o) => o.nome)
    mudar({ itens: juntarProduto(pedido.itens, { produtoId: produto.id, nome: produto.nome, quantidade: 1, preco: precoNaTabela(produto, tabelaPrecoId),
      observacoes: '', acompanhamentos: opcoes, acompanhamentosTexto: nomes.join(', ') }) })
  }
  const escolher = (produto: Produto) => {
    if (produto.pedePreco) return avisos.erro(`${produto.nome} tem preço livre: só se lança com o servidor ligado.`)
    if (menu.acompanhamentos[produto.id]?.length) return setComAcompanhamentos(produto)
    lancar(produto)
  }

  const texto = pesquisa.trim().toLocaleLowerCase('pt')
  const semEscolha = categoriaId === undefined && !texto
  const principal = new Map(menu.categorias.map((c) => [c.id, c.categoriaPaiId]))
  const produtos = semEscolha ? [] : menu.produtos.filter((p) =>
    (categoriaId == null || p.categoriaId === categoriaId || principal.get(p.categoriaId) === categoriaId)
    && (!texto || p.nome.toLocaleLowerCase('pt').includes(texto) || p.codigo.toLocaleLowerCase('pt').includes(texto)))

  return (
    // Num PDA desliza-se o ecrã todo (produtos em cima, pedido por baixo); num tablet deitado ficam lado a lado.
    <div className="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto lg:flex-row lg:overflow-visible">
      <div className="flex h-60 min-w-0 shrink-0 flex-col gap-2 lg:h-auto lg:min-h-0 lg:flex-[3]">
        <input type="search" className="campo" placeholder="Pesquisar produto" aria-label="Pesquisar produto" value={pesquisa} onChange={(e) => setPesquisa(e.target.value)} />
        <GrelhaProdutos categorias={menu.categorias} categoriaId={categoriaId} aoMudarCategoria={setCategoriaId} produtos={produtos} aCarregar={false} erro={null}
          semEscolha={semEscolha} desactivada={false} stock={null} promocaoDe={() => undefined} precoDe={(p) => precoNaTabela(p, tabelaPrecoId)} aoEscolher={escolher} />
      </div>
      <div className="cartao flex shrink-0 flex-col gap-2 p-3 lg:min-h-0 lg:max-w-sm lg:flex-[2]" aria-label="Pedido a anotar" role="group">
        {pedido.pedidoId === null && menu.nomeCliente !== 'nao' && (
          <input className="campo" maxLength={150} aria-label="Nome do cliente" value={pedido.nomeEntrega}
            placeholder={menu.nomeCliente === 'obrigatorio' ? 'Nome do cliente (obrigatório)' : 'Nome do cliente'} onChange={(e) => {
              // Sem produtos ainda não há pedido em espera: o nome grava-se com o primeiro.
              if (pedido.itens.length === 0) setPedido({ ...pedido, nomeEntrega: e.target.value })
              else mudar({ nomeEntrega: e.target.value })
            }} />
        )}
        <ul className="space-y-2 lg:min-h-0 lg:flex-1 lg:overflow-y-auto">
          {pedido.itens.length === 0 && <li className="py-4 text-center text-sm text-slate-500">Toque nos produtos para os anotar.</li>}
          {pedido.itens.map((i, n) => (
            <li key={`${i.produtoId}-${n}`} className="space-y-1 border-b border-slate-200 pb-2">
              <div className="flex items-center justify-between gap-2">
                <span className="font-medium" translate="no">{i.nome}</span>
                <span className="tabular-nums">{formatarMoeda(i.preco * i.quantidade)}</span>
              </div>
              {i.acompanhamentosTexto && <p className="text-sm text-slate-600" translate="no">{i.acompanhamentosTexto}</p>}
              <div className="flex items-center gap-2">
                <button type="button" className="btn-icone ring-1 ring-slate-300" aria-label={`Menos ${i.nome}`} onClick={() => mudarItem(n, i.quantidade > 1 ? { quantidade: i.quantidade - 1 } : null)}><Minus className="h-5 w-5" /></button>
                <Quantidade valor={i.quantidade} nome={i.nome} aoMudar={(quantidade) => mudarItem(n, { quantidade })} />
                <button type="button" className="btn-icone ring-1 ring-slate-300" aria-label={`Mais ${i.nome}`} disabled={i.quantidade + 1 > 999} onClick={() => mudarItem(n, { quantidade: i.quantidade + 1 })}><Plus className="h-5 w-5" /></button>
                <input className="campo min-w-0 flex-1" maxLength={300} placeholder="Observações" aria-label={`Observações de ${i.nome}`} value={i.observacoes} onChange={(e) => mudarItem(n, { observacoes: e.target.value })} />
              </div>
            </li>
          ))}
        </ul>
        <p className="flex justify-between font-semibold"><span>Total aproximado</span><span className="tabular-nums">{formatarMoeda(totalEspera(pedido))}</span></p>
        <p className="text-xs text-slate-500">Fica guardado neste tablet. O servidor confirma os preços e as promoções ao enviar.</p>
        <button type="button" className="btn-primario sticky bottom-0 min-h-12 justify-center" onClick={aoConcluir}>Concluir</button>
      </div>
      {comAcompanhamentos && (
        <DialogoAcompanhamentos produtoId={comAcompanhamentos.id} produto={comAcompanhamentos.nome} guardados={menu.acompanhamentos[comAcompanhamentos.id]}
          aoFechar={() => setComAcompanhamentos(null)} aoConfirmar={(opcoes) => { setComAcompanhamentos(null); lancar(comAcompanhamentos, opcoes) }} />
      )}
    </div>
  )
}

/** Quantidade escrita à mão (ex.: 0,350 kg); só conta quando é válida, e ao sair volta ao valor guardado. */
function Quantidade({ valor, nome, aoMudar }: { valor: number; nome: string; aoMudar: (q: number) => void }) {
  const [escrito, setEscrito] = useState<string | null>(null)
  return (
    <input className="campo w-16 shrink-0 text-center tabular-nums" inputMode="decimal" aria-label={`Quantidade de ${nome}`}
      value={escrito ?? String(valor).replace('.', ',')} onBlur={() => setEscrito(null)} onChange={(e) => {
        setEscrito(e.target.value)
        const q = /^\d{1,3}([.,]\d{1,3})?$/.test(e.target.value.trim()) ? Number(e.target.value.trim().replace(',', '.')) : 0
        if (q > 0) aoMudar(q)
      }} />
  )
}
