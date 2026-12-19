import { useEffect, useRef, useState, type ReactNode } from 'react'
import { ArrowRightLeft, ChefHat, Ban, Coffee, Ellipsis, MessageSquare, Minus, Percent, Plus, Printer, ReceiptText, Scissors, Trash2, Undo2, UserCheck, UserRound, Wallet, X, XCircle } from 'lucide-react'
import { Etiqueta } from '../../components/ui'
import type { EstadoItemCozinha, Pedido, PedidoItem, PedidoResumo } from '../../types/api'
import { documentoVenda, formatarMoeda } from '../../utils/formatar'
import { nomeConta } from './contasMesa'
import { agruparLinhas, somaQuantidades } from './linhasPedido'
import { nomeConsumo } from './tiposPos'

/** Quantidade com vírgula decimal (ex.: 0,485 kg). */
const quantidade = (q: number) => q.toLocaleString('pt-PT', { maximumFractionDigits: 3 })

const ESTADO_ITEM: Record<EstadoItemCozinha, { texto: string; cor: 'cinza' | 'amarelo' | 'azul' | 'verde' }> = {
  NaoEnviado: { texto: 'Por enviar', cor: 'cinza' },
  Pendente: { texto: 'Pendente', cor: 'amarelo' },
  EmPreparacao: { texto: 'Em preparação', cor: 'azul' },
  Pronto: { texto: 'Pronto', cor: 'verde' },
  Entregue: { texto: 'Entregue', cor: 'verde' },
}

/** Etiquetas de um produto: uma por estado, com a soma das linhas nesse estado. O que não vai à cozinha só mostra «Por enviar». */
function estadosDoGrupo(linhas: PedidoItem[]) {
  const estados: { texto: string; cor: 'cinza' | 'amarelo' | 'azul' | 'verde'; quantidade: number }[] = []
  for (const i of linhas) {
    const e = i.enviaCozinha || i.estadoCozinha === 'NaoEnviado' ? ESTADO_ITEM[i.estadoCozinha] : linhas.length > 1 ? { texto: 'Enviado', cor: 'verde' as const } : null
    if (!e) continue
    const igual = estados.find((x) => x.texto === e.texto)
    if (igual) igual.quantidade = Number((igual.quantidade + i.quantidade).toFixed(3))
    else estados.push({ ...e, quantidade: i.quantidade })
  }
  return estados
}

export interface AccoesPedido {
  alterarQuantidade: (item: PedidoItem, quantidade: number) => void
  /** «+» num produto já enviado: mais uma unidade, por enviar. */
  maisUm: (item: PedidoItem) => void
  remover: (item: PedidoItem) => void
  observacoes: (item: PedidoItem) => void
  comentarioPedido: () => void
  nomeCliente: () => void
  /** Anular unidades já enviadas (as linhas do mesmo produto); `inicial` = quantidade com que a janela abre. */
  anularItem: (enviadas: PedidoItem[], inicial: number) => void
  enviarCozinha: () => void
  desconto: () => void
  transferir: () => void
  /** «Separar a conta»: parte dos produtos para uma conta separada, para outra conta ou para outra mesa. */
  separar: () => void
  /** «Mover» um produto para outra conta ou mesa. */
  mover: (linhas: PedidoItem[]) => void
  /** Abrir outra conta da mesma mesa. */
  abrirConta: (id: number) => void
  /** Imprimir todas as contas da mesa, uma a uma. */
  imprimirContas: () => void
  passarMesa: () => void
  pagar: () => void
  cancelarPedido: () => void
  /** «Fechar sem pedido»: conta sem nada enviado nem pago (sem motivo nem anulação). */
  descartar: () => void
  consumoInterno: () => void
  anularConsumo: () => void
  imprimirRecibo: () => void
  reimprimirTaloes: () => void
  pedirConta: () => void
  estornar: () => void
  cliente: () => void
  fechar: () => void
}

function BotaoMover({ linhas, bloqueado, aoMover }: { linhas: PedidoItem[]; bloqueado: boolean; aoMover: (linhas: PedidoItem[]) => void }) {
  return (
    <button type="button" className="inline-flex min-h-9 items-center gap-1 rounded-lg px-2 text-xs font-medium text-primaria-700 hover:bg-primaria-50"
      disabled={bloqueado} aria-label={`Mover ${linhas[0].nomeProduto}`} title="Passar para outra conta ou outra mesa" onClick={() => aoMover(linhas)}>
      <ArrowRightLeft className="h-4 w-4" aria-hidden /> Mover
    </button>
  )
}

export function PainelPedido({ pedido, cabecalho, aGravar, podeGravar, permissoes, accoes, contasMesa = [] }: {
  pedido: Pedido | null
  /** Contas abertas da mesa deste pedido (a da mesa e as separadas). */
  contasMesa?: PedidoResumo[]
  cabecalho: string
  aGravar: boolean
  podeGravar: boolean
  permissoes: { desconto: boolean; cancelarItem: boolean; cancelarPedido: boolean; transferir: boolean; passarMesa: boolean; pagar: boolean; estornar: boolean
    consumoInterno?: boolean }
  accoes: AccoesPedido
}) {
  // Itens retirados antes do envio não interessam ao operador; os cancelados depois do envio mostram-se riscados.
  const itens = pedido?.itens.filter((i) => !(i.cancelado && i.estadoCozinha === 'NaoEnviado')) ?? []
  const porEnviar = itens.filter((i) => !i.cancelado && i.estadoCozinha === 'NaoEnviado').length
  const enviados = itens.filter((i) => !i.cancelado && i.estadoCozinha !== 'NaoEnviado').length
  const aberto = pedido?.estado === 'Aberto'
  const bloqueado = aGravar || !podeGravar
  const mesa = pedido?.tipo === 'Mesa'
  // Nada enviado nem pago: a conta fecha-se sem pedido (sem anulação); depois de enviar, só «Cancelar pedido».
  // Separar só faz sentido com mais de uma unidade na conta (ou uma linha de peso, que se divide).
  const activosConta = pedido?.itens.filter((i) => !i.cancelado) ?? []
  const podeSeparar = activosConta.length > 1 || activosConta.some((i) => i.quantidade > 1)
  const outrasContas = contasMesa.some((c) => c.id !== pedido?.id)
  const semEnvios = !!pedido && pedido.totalPago === 0 && pedido.itens.every((i) => i.estadoCozinha === 'NaoEnviado')

  // Opções menos usadas: no menu «⋯» do topo, para a lista do pedido ter mais espaço (ecrãs de 1024x768).
  const opcoesMenu: (OpcaoMenu | null)[] = pedido && aberto ? [
    { texto: pedido.clienteNome ? 'Mudar o cliente' : 'Associar cliente (fidelização)', icone: <UserRound className="h-4 w-4" />, accao: accoes.cliente, desactivada: bloqueado },
    { texto: pedido.nomeEntrega ? 'Corrigir o nome do cliente' : 'Escrever o nome do cliente', icone: <UserRound className="h-4 w-4" />, accao: accoes.nomeCliente, desactivada: bloqueado },
    { texto: 'Comentário do pedido', icone: <MessageSquare className="h-4 w-4" />, accao: accoes.comentarioPedido, desactivada: bloqueado },
    null,
    enviados > 0 ? { texto: 'Reimprimir talões', icone: <Printer className="h-4 w-4" />, accao: accoes.reimprimirTaloes, desactivada: bloqueado,
      dica: 'Volta a imprimir nos centros de produção o que já foi enviado' } : null,
    permissoes.desconto ? { texto: 'Desconto', icone: <Percent className="h-4 w-4" />, accao: accoes.desconto, desactivada: bloqueado || pedido.subtotal === 0 } : null,
    mesa && (permissoes.transferir || outrasContas) ? { texto: 'Transferir', icone: <ArrowRightLeft className="h-4 w-4" />, accao: accoes.transferir, desactivada: bloqueado,
      dica: 'Esta conta ou a mesa inteira para outra mesa, livre ou com consumo' } : null,
    mesa && podeSeparar ? { texto: 'Separar a conta', icone: <Scissors className="h-4 w-4" />, accao: accoes.separar, desactivada: bloqueado,
      dica: 'Parte dos produtos para uma conta separada, para outra conta ou para outra mesa' } : null,
    mesa && outrasContas ? { texto: 'Imprimir todas as contas', icone: <Printer className="h-4 w-4" />, accao: accoes.imprimirContas, desactivada: aGravar,
      dica: 'Imprime a conta da mesa e cada conta separada' } : null,
    permissoes.passarMesa && mesa ? { texto: 'Passar mesa', icone: <UserCheck className="h-4 w-4" />, accao: accoes.passarMesa, desactivada: bloqueado,
      dica: 'Passar a mesa a outro responsável (ex.: mudança de turno)' } : null,
    null,
    permissoes.consumoInterno ? { texto: 'Consumo interno', icone: <Coffee className="h-4 w-4" />, accao: accoes.consumoInterno,
      desactivada: bloqueado || pedido.total <= 0 || pedido.totalPago > 0, dica: 'Refeição do pessoal, oferta, gerência: fecha sem pagamento (não é venda)' } : null,
    semEnvios ? { texto: 'Fechar sem pedido', icone: <XCircle className="h-4 w-4" />, accao: accoes.descartar, desactivada: bloqueado, perigo: true,
      dica: 'Nada foi enviado para a cozinha/bar: fecha a conta sem anulação e liberta a mesa' } : null,
    permissoes.cancelarPedido && !semEnvios ? { texto: 'Cancelar pedido', icone: <Ban className="h-4 w-4" />, accao: accoes.cancelarPedido, desactivada: bloqueado, perigo: true } : null,
  ] : []

  return (
    <aside className="cartao flex h-full min-h-0 flex-col" aria-label="Pedido actual">
      <div className="flex items-start justify-between gap-2 border-b border-slate-200 p-3">
        <div className="min-w-0">
          <p className="text-lg font-semibold">{cabecalho}</p>
          {pedido && (
            <p className="text-xs text-slate-500">
              {pedido.numero}
              {pedido.estado !== 'Aberto' && <> · <strong className={pedido.estado === 'Pago' ? 'text-green-700' : pedido.estado === 'ConsumoInterno' ? 'text-amber-700' : 'text-red-700'}>
                {pedido.estado === 'ConsumoInterno' ? 'Consumo interno' : pedido.estado === 'Descartado' ? 'Fechada sem pedido' : pedido.estado === 'Junto' ? 'Junta a outra mesa' : pedido.estado}</strong></>}
              {pedido.estadoEntrega && pedido.estado === 'Aberto' && ` · ${pedido.estadoEntrega}`}
            </p>
          )}
          {/* Responsável da mesa junto do número da mesa (quem a abriu ou a quem foi passada). */}
          {mesa && pedido?.responsavel && (
            <p className="mt-0.5 flex items-center gap-1.5 text-sm text-slate-700" data-testid="responsavel-pedido" title="Responsável da mesa">
              <UserCheck className="h-4 w-4 shrink-0 text-slate-500" aria-hidden />
              <span className="sr-only">Responsável da mesa: </span><strong className="truncate">{pedido.responsavel}</strong>
            </p>
          )}
          {pedido?.clienteNome && (
            <p className="mt-0.5 flex items-center gap-1.5 text-sm text-slate-700" data-testid="cliente-pedido">
              <UserRound className="h-4 w-4 shrink-0 text-slate-500" aria-hidden /><span className="truncate">Cliente: <strong>{pedido.clienteNome}</strong></span>
            </p>
          )}
          {pedido?.garcomNome && <p className="mt-0.5 text-xs text-slate-500">Garçom: {pedido.garcomNome}</p>}
          {pedido?.observacoes && (
            <p className="mt-0.5 flex items-start gap-1.5 text-sm">
              <MessageSquare className="mt-0.5 h-4 w-4 shrink-0 text-slate-500" aria-hidden />
              <span className="italic text-amber-700" data-testid="comentario-pedido">{pedido.observacoes}</span>
            </p>
          )}
        </div>
        <div className="flex shrink-0 gap-1">
          <MenuPedido opcoes={opcoesMenu} />
          <button type="button" className="btn-icone" onClick={accoes.fechar} aria-label="Fechar pedido no ecrã" title="Fechar (o pedido continua aberto)">
            <X className="h-5 w-5" />
          </button>
        </div>
      </div>

      {/* Mesa com várias contas: tocar muda de conta (cada uma paga-se e imprime-se sozinha). */}
      {mesa && outrasContas && (
        <div className="flex shrink-0 gap-2 overflow-x-auto border-b border-slate-200 p-2" role="group" aria-label="Contas da mesa">
          {contasMesa.map((c) => {
            const esta = c.id === pedido.id
            return (
              <button key={c.id} type="button" aria-pressed={esta} disabled={aGravar} onClick={() => { if (!esta) accoes.abrirConta(c.id) }}
                className={`min-h-11 min-w-28 shrink-0 rounded-lg border-2 px-2 py-1 text-left text-xs ${esta ? 'border-primaria-600 bg-primaria-50' : 'border-slate-200 bg-superficie'}`}>
                <span className="block max-w-36 truncate font-semibold">{nomeConta(esta ? pedido : c)}</span>
                <span className="block tabular-nums">{formatarMoeda(esta ? pedido.total : c.total)}</span>
              </button>
            )
          })}
        </div>
      )}

      <ul className="min-h-0 flex-1 divide-y divide-slate-100 overflow-y-auto">
        {itens.length === 0 && <li className="p-6 text-center text-sm text-slate-500">Toque nos produtos para adicionar.</li>}
        {agruparLinhas(itens).map((g) => {
          const { porEnviar, enviadas, linhas } = g
          const i = linhas[0]
          const juntas = linhas.length > 1
          // Comentário: na parte por enviar, se houver; senão na última enviada (sai um talão de alteração só dessa quantidade).
          const ultima = porEnviar ?? linhas[linhas.length - 1]
          const diminuir = () => {
            if (!porEnviar) return accoes.anularItem(enviadas, 1)
            return porEnviar.quantidade > 1 ? accoes.alterarQuantidade(porEnviar, porEnviar.quantidade - 1) : accoes.remover(porEnviar)
          }
          const semPermissao = !porEnviar && !permissoes.cancelarItem
          return (
            <li key={g.chave} className={`px-3 py-2 ${i.cancelado ? 'opacity-50' : ''}`}>
              <div className="flex items-start gap-2">
                <div className="min-w-0 flex-1">
                  <p className={`font-medium ${i.cancelado ? 'line-through' : ''}`}>{i.nomeProduto}</p>
                  <p className="text-xs text-slate-500">{i.cancelado && `${quantidade(g.quantidade)} × `}{formatarMoeda(i.precoUnitario)} / {i.unidade}</p>
                  {i.acompanhamentos && <p className="text-sm text-slate-700" data-testid="acompanhamentos-item">+ {i.acompanhamentos}</p>}
                  {i.promocao && <p className="text-xs font-medium text-amber-700" data-testid="promocao-item">Promo: {i.promocao}{g.desconto > 0 && ` (−${formatarMoeda(g.desconto)})`}</p>}
                  {i.observacoes && <p className="text-sm italic text-amber-700" data-testid="comentario-item">— {i.observacoes}</p>}
                  {i.cancelado && <p className="text-xs text-red-600">Cancelado: {i.motivoCancelamento}</p>}
                </div>
                <div className="flex flex-col items-end gap-0.5 text-right">
                  <p className="font-semibold tabular-nums">{formatarMoeda(g.total)}</p>
                  {!i.cancelado && estadosDoGrupo(linhas).map((e) => <Etiqueta key={e.texto} cor={e.cor}>{juntas && `${quantidade(e.quantidade)} · `}{e.texto}</Etiqueta>)}
                </div>
              </div>
              {aberto && !i.cancelado && (
                <div className="mt-1 flex flex-wrap items-center gap-1">
                  <button type="button" className="btn-icone h-9 w-9 disabled:opacity-40" disabled={bloqueado || semPermissao} aria-label={`Diminuir ${i.nomeProduto}`} onClick={diminuir}
                    title={semPermissao ? 'Já foi enviado: precisa da permissão «Cancelar itens já enviados»' : porEnviar ? undefined : 'Já foi enviado: pede o motivo e avisa a cozinha/bar'}>
                    {porEnviar && g.quantidade <= 1 ? <Trash2 className="h-4 w-4 text-red-600" /> : <Minus className="h-4 w-4" />}
                  </button>
                  <span className="min-w-10 text-center font-semibold tabular-nums" data-testid="quantidade-item">{quantidade(g.quantidade)}</span>
                  <button type="button" className="btn-icone h-9 w-9" disabled={bloqueado} aria-label={`Aumentar ${i.nomeProduto}`}
                    title={porEnviar ? undefined : 'Mais uma unidade: fica por enviar, e a cozinha/bar recebe só a diferença'}
                    onClick={() => (porEnviar ? accoes.alterarQuantidade(porEnviar, porEnviar.quantidade + 1) : accoes.maisUm(enviadas[enviadas.length - 1]))}>
                    <Plus className="h-4 w-4" />
                  </button>
                  <button type="button" className="ml-auto inline-flex min-h-9 items-center gap-1 rounded-lg px-2 text-xs font-medium text-primaria-700 hover:bg-primaria-50"
                    disabled={bloqueado} aria-label={`Comentário de ${i.nomeProduto}`} title={porEnviar ? undefined : 'Depois do envio, sai um talão de alteração'}
                    onClick={() => accoes.observacoes(juntas ? { ...ultima, nomeProduto: `${quantidade(ultima.quantidade)} × ${ultima.nomeProduto}` } : ultima)}>
                    <MessageSquare className="h-4 w-4" aria-hidden /> <span className="lg:max-xl:sr-only">Comentário</span>
                  </button>
                  {mesa && <BotaoMover linhas={linhas} bloqueado={bloqueado} aoMover={accoes.mover} />}
                  {enviadas.length > 0 && permissoes.cancelarItem && (
                    <button type="button" className="btn-icone h-9 w-9 text-red-700" aria-label={`Cancelar item ${i.nomeProduto}`} title="Cancelar item"
                      disabled={bloqueado} onClick={() => accoes.anularItem(enviadas, somaQuantidades(enviadas))}>
                      <Ban className="h-4 w-4" aria-hidden />
                    </button>
                  )}
                </div>
              )}
            </li>
          )
        })}
      </ul>

      {pedido && (
        <div className="space-y-1 border-t border-slate-200 p-3 text-sm tabular-nums">
          <div className="flex justify-between"><span>Subtotal</span><span>{formatarMoeda(pedido.subtotal)}</span></div>
          {pedido.desconto > 0 && <div className="flex justify-between text-red-700"><span>Desconto</span><span>−{formatarMoeda(pedido.desconto)}</span></div>}
          {pedido.taxaEntrega > 0 && <div className="flex justify-between"><span>Taxa de entrega</span><span>{formatarMoeda(pedido.taxaEntrega)}</span></div>}
          <div className="flex justify-between text-xs text-slate-500"><span>Impostos incluídos</span><span>{formatarMoeda(pedido.impostos)}</span></div>
          <div className="flex justify-between pt-1 text-xl font-bold"><span>Total</span><span>{formatarMoeda(pedido.total)}</span></div>
          {pedido.totalPago > 0 && (
            <>
              <div className="flex justify-between text-green-700"><span>Pago</span><span>{formatarMoeda(pedido.totalPago)}</span></div>
              <div className="flex justify-between font-semibold"><span>Em dívida</span><span>{formatarMoeda(pedido.emDivida)}</span></div>
            </>
          )}
        </div>
      )}

      {pedido && aberto && (
        <div className="grid grid-cols-2 gap-2 border-t border-slate-200 p-3">
          {/* Balcão: os talões saem ao pagar. */}
          {pedido.tipo !== 'Balcao' && (
            <button type="button" className="btn-secundario" disabled={bloqueado || porEnviar === 0} onClick={accoes.enviarCozinha}>
              <ChefHat className="h-4 w-4" aria-hidden /> Enviar {porEnviar > 0 ? `(${porEnviar})` : ''}
            </button>
          )}
          <button type="button" className={`btn-secundario ${pedido.tipo === 'Balcao' ? 'col-span-2' : ''}`} disabled={bloqueado || pedido.total <= 0} onClick={accoes.pedirConta}
            title="Imprime a conta (consulta do total antes de pagar; não é recibo)">
            <ReceiptText className="h-4 w-4" aria-hidden /> Pedir conta
          </button>
          {permissoes.pagar && (
            <button type="button" className="btn-primario col-span-2 min-h-14 text-base" disabled={bloqueado || pedido.emDivida <= 0} onClick={accoes.pagar}>
              <Wallet className="h-5 w-5" aria-hidden /> Pagar {formatarMoeda(pedido.emDivida)}
            </button>
          )}
        </div>
      )}
      {pedido?.pedidoOrigemNumero && <p className="border-t border-slate-200 px-3 py-2 text-sm text-slate-600">{`Devolução do pedido ${pedido.pedidoOrigemNumero}`}</p>}
      {pedido?.estado === 'Pago' && (
        <div className="grid gap-2 border-t border-slate-200 p-3">
          {!!pedido.devolvido && <p className="text-sm text-red-700">{`Já devolvido ao cliente: ${formatarMoeda(pedido.devolvido)}`}</p>}
          <button type="button" className="btn-secundario w-full" onClick={accoes.imprimirRecibo}>
            <Printer className="h-4 w-4" aria-hidden /> Imprimir {documentoVenda(pedido.reciboNumero)}
          </button>
          {permissoes.estornar && (
            <button type="button" className="btn-secundario w-full text-red-700" disabled={bloqueado} onClick={accoes.estornar}>
              <Undo2 className="h-4 w-4" aria-hidden /> Estornar pedido
            </button>
          )}
        </div>
      )}
      {pedido?.estado === 'ConsumoInterno' && pedido.consumo && (
        <div className="grid gap-2 border-t border-slate-200 p-3 text-sm">
          <p className="text-amber-800">
            <Coffee className="mr-1 inline h-4 w-4" aria-hidden />
            <strong>{nomeConsumo(pedido.consumo.tipo)}</strong>
            {(pedido.consumo.funcionario ?? pedido.consumo.beneficiario) && <>: {pedido.consumo.funcionario ?? pedido.consumo.beneficiario}</>}
            {pedido.consumo.motivo && <span className="block text-xs text-slate-600">{pedido.consumo.motivo}</span>}
          </p>
          {permissoes.consumoInterno && (
            <button type="button" className="btn-secundario w-full text-red-700" disabled={bloqueado} onClick={accoes.anularConsumo}>
              <Undo2 className="h-4 w-4" aria-hidden /> Anular consumo interno
            </button>
          )}
        </div>
      )}
      {(pedido?.estado === 'Cancelado' || pedido?.estado === 'Estornado') && pedido.motivoCancelamento && (
        <p className="border-t border-slate-200 p-3 text-sm text-red-700">
          {pedido.estado === 'Estornado' ? 'Estornado' : 'Cancelado'}: {pedido.motivoCancelamento}
        </p>
      )}
    </aside>
  )
}

interface OpcaoMenu {
  texto: string
  icone: ReactNode
  accao: () => void
  desactivada?: boolean
  perigo?: boolean
  dica?: string
}

/** Botão «⋯» com as opções do pedido; `null` separa grupos (sem separadores no início, no fim ou repetidos). */
function MenuPedido({ opcoes }: { opcoes: (OpcaoMenu | null)[] }) {
  const [aberto, setAberto] = useState(false)
  const raiz = useRef<HTMLDivElement>(null)
  const grupos: OpcaoMenu[][] = [[]]
  for (const o of opcoes) {
    if (o) grupos[grupos.length - 1].push(o)
    else grupos.push([])
  }
  const visiveis = grupos.filter((g) => g.length > 0)

  useEffect(() => {
    if (!aberto) return
    const fora = (e: PointerEvent) => { if (!raiz.current?.contains(e.target as Node)) setAberto(false) }
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') setAberto(false) }
    document.addEventListener('pointerdown', fora)
    document.addEventListener('keydown', tecla)
    return () => {
      document.removeEventListener('pointerdown', fora)
      document.removeEventListener('keydown', tecla)
    }
  }, [aberto])
  // Pedido fechado ou pago: o menu desaparece e não pode ficar aberto.
  useEffect(() => { if (visiveis.length === 0) setAberto(false) }, [visiveis.length])

  if (visiveis.length === 0) return null
  return (
    <div ref={raiz} className="relative">
      <button type="button" className={`btn-icone ${aberto ? 'bg-slate-100' : ''}`} aria-label="Mais opções do pedido" title="Mais opções do pedido"
        aria-haspopup="menu" aria-expanded={aberto} onClick={() => setAberto((x) => !x)}>
        <Ellipsis className="h-5 w-5" />
      </button>
      {aberto && (
        <div role="menu" aria-label="Opções do pedido"
          className="absolute right-0 top-full z-30 mt-1 w-64 rounded-xl border border-slate-200 bg-superficie p-1.5 shadow-lg">
          {visiveis.map((g, i) => (
            <div key={i} className={i > 0 ? 'mt-1 border-t border-slate-200 pt-1' : ''}>
              {g.map((o) => (
                <button key={o.texto} type="button" role="menuitem" disabled={o.desactivada} title={o.dica}
                  onClick={() => { setAberto(false); o.accao() }}
                  className={`flex min-h-11 w-full items-center gap-3 rounded-lg px-3 text-left text-sm font-medium hover:bg-slate-100 disabled:opacity-40 disabled:hover:bg-transparent tactil:min-h-12 tactil:text-base ${o.perigo ? 'text-red-700' : 'text-slate-800'}`}>
                  <span className={o.perigo ? 'text-red-600' : 'text-slate-500'} aria-hidden>{o.icone}</span>
                  {o.texto}
                </button>
              ))}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
