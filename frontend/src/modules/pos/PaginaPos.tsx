import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Archive, ClipboardList, LayoutGrid, Loader2, Search, ShoppingBag, Store, Tags, Truck, ReceiptText } from 'lucide-react'
import { api, ErroApi, novaChaveIdempotencia, query } from '../../api/cliente'
import { Alerta, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { useEvento } from '../../contexts/TempoRealContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Categoria, ConfiguracoesPublicas, DocumentoImpressao, Mesa, EstadoVendaDia, OpcoesPos, Pagina, Pedido, PedidoResumo, Produto, StockPos, TipoPedido, Zona } from '../../types/api'
import { precoComPromocao, precoNaTabela, type PromocaoProdutoAgora } from '../../types/catalogo'
import { documentoVenda, formatarMoeda } from '../../utils/formatar'
import { DialogoAcompanhamentos } from './DialogoAcompanhamentos'
import { DialogoDesconto, DialogoEntrega, DialogoMesa, DialogoNomeCliente, DialogoMotivo, DialogoObservacoes, DialogoPassarMesa, DialogoPreco, DialogoQuantidade } from './Dialogos'
import { avisoMesaDeOutro, mesaDeOutro, mesasDoPosto } from '../../utils/mesas'
import { DialogoCliente } from './DialogoCliente'
import { BotaoCamara } from '../../components/BotaoCamara'
import { DialogoEstorno } from './DialogoEstorno'
import { ModalPagamento } from './ModalPagamento'
import { ModalConsumoInterno } from './ModalConsumoInterno'
import { FormRecibo } from '../facturacao/FormRecibo'
import { PainelPedido } from './PainelPedido'
import { InicioVenda } from './InicioVenda'
import { ListaPedidos } from './ListaPedidos'
import { DialogoSepararConta } from './DialogoSepararConta'
import { nomeConsumo, nomeTipo, type Dialogo, type Rascunho } from './tiposPos'
import { useLeitorCodigos } from './useLeitorCodigos'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { useVisorCliente } from '../../hooks/useVisorCliente'
import { imprimirNoNavegador, papelConfigurado } from '../../utils/impressaoDocumento'
import { emPda, imprimeNoPda, imprimirNoPda } from '../../utils/pda'
import { registarSaidaPedido } from '../../utils/saidaPedido'

export function PaginaPos() {
  const { tem, utilizador } = useSessao()
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const [parametros, setParametros] = useSearchParams()

  const [pedido, setPedido] = useState<Pedido | null>(null)
  const [rascunho, setRascunho] = useState<Rascunho | null>(null)
  const [aGravar, setAGravar] = useState(false)
  const [dialogo, setDialogo] = useState<Dialogo>(null)
  // Ecrãs pequenos (PDA, telemóvel): produtos e pedido em vistas alternadas.
  const [vistaMovel, setVistaMovel] = useState<'produtos' | 'pedido'>('produtos')
  // undefined = nenhuma categoria escolhida (a grelha abre vazia); null = «Todas».
  const [categoriaId, setCategoriaId] = useState<number | null | undefined>(undefined)
  // Zona escolhida em «Iniciar venda»: fica entre vendas (voltar ao início continua na mesma zona); ao entrar de novo no POS, começa nas zonas.
  const [zonaMesas, setZonaMesas] = useState<number | null>(null)
  const [pesquisa, setPesquisa] = useState('')
  // Visor do cliente do posto: o pedido no ecrã e, no pagamento, o valor recebido.
  const [recebidoVisor, setRecebidoVisor] = useState<number | null>(null)
  const [gorjetaVisor, setGorjetaVisor] = useState(0)
  // Produto na balança (diálogo do peso aberto): o visor do cliente mostra o peso e o valor.
  const [pesagem, setPesagem] = useState<{ produtoId: number; peso: number } | null>(null)
  const visorCliente = useVisorCliente(pedido, dialogo?.tipo === 'pagamento' ? recebidoVisor : null, dialogo?.tipo === 'quantidade' ? pesagem : null,
    dialogo?.tipo === 'pagamento' ? gorjetaVisor : 0)
  const pesquisaAtrasada = useAtraso(pesquisa, 250)

  // Só as categorias que aparecem neste posto (as escolhidas para outros postos não aparecem aqui).
  const categorias = useDados(() => api.get<Categoria[]>('/api/categorias' + query({ pos: true, terminalId: lerTerminalLocal() })), [])
  const publicas = useDados(() => api.get<ConfiguracoesPublicas>('/api/configuracoes/publicas'), [])
  // Sem categoria escolhida nem pesquisa, a grelha fica vazia (não carrega todos os produtos).
  const semEscolha = categoriaId === undefined && !pesquisaAtrasada.trim()
  const produtos = useDados(
    () => semEscolha
      ? Promise.resolve<Pagina<Produto>>({ itens: [], total: 0, numeroPagina: 1, tamanhoPagina: 200 })
      : api.get<Pagina<Produto>>('/api/produtos' + query({ activo: true, pos: true, terminalId: lerTerminalLocal(), categoriaId: categoriaId ?? null, pesquisa: pesquisaAtrasada, tamanho: 200 })),
    [categoriaId, pesquisaAtrasada],
  )
  const mesas = useDados(() => api.get<Mesa[]>('/api/mesas'), [])
  // Tabelas de preço: a da zona da mesa e o «Retalho» do balcão (Configurações → Documentos e POS).
  const zonas = useDados(() => api.get<Zona[]>('/api/zonas'), [])
  // Mesas para escolher neste posto: só as das zonas que aparecem aqui (Mesas → zona → Postos).
  const mesasPosto = mesas.dados ? mesasDoPosto(mesas.dados, zonas.dados, lerTerminalLocal()) : null
  const [retalho, setRetalho] = useState(false)
  // Relógio de minuto a minuto: as promoções começam e acabam a horas certas.
  const [minuto, setMinuto] = useState(() => Math.floor(Date.now() / 60_000))
  useEffect(() => { const t = setInterval(() => setMinuto(Math.floor(Date.now() / 60_000)), 30_000); return () => clearInterval(t) }, [])
  // Venda ao balcão aberta (ex.: recuperada da lista): o botão mostra o preço com que ela está.
  useEffect(() => {
    if (pedido?.tipo === 'Balcao' && pedido.estado === 'Aberto') setRetalho(pedido.tabelaPrecoId != null)
  }, [pedido?.id, pedido?.tipo, pedido?.estado, pedido?.tabelaPrecoId])
  const abertos = useDados(() => api.get<Pagina<PedidoResumo>>('/api/pedidos?estado=Aberto&tamanho=100'), [])
  // Enquanto as opções carregam, tudo aparece activo (o servidor recusa o que estiver desligado).
  const opcoes: OpcoesPos = publicas.dados?.pos ?? { mesa: true, takeAway: true, delivery: true, balcao: true, codigoBarras: true }
  // Stock nos botões dos produtos (Configurações → Documentos e POS); actualiza-se a cada pedido alterado (vendas pagas).
  const mostrarStock = !!opcoes.mostrarStock
  const stock = useDados(() => (mostrarStock ? api.get<StockPos[]>('/api/pos/stock') : Promise.resolve<StockPos[]>([])), [mostrarStock])
  const stockPorProduto = new Map((stock.dados ?? []).map((s) => [s.produtoId, s]))
  // Dia comercial: com o dia de operação (ou o caixa) de outro dia, o servidor recusa abrir contas e juntar produtos.
  const diaVenda = useDados(() => api.get<EstadoVendaDia>('/api/caixa/dias/venda' + query({ terminalId: lerTerminalLocal() })), [Math.floor(minuto / 5)])
  const bloqueioDia = diaVenda.dados?.bloqueio ?? null

  // Sair do pedido (outra mesa, outra venda, fechar, outro menu, terminar sessão): o que está por enviar segue para a cozinha/bar.
  const pedidoActual = useRef<Pedido | null>(null)
  /** Conta de mesa de onde saiu a conta à parte que se está a pagar: depois de paga, o ecrã volta a ela. */
  const contaDeOrigem = useRef<number | null>(null)
  pedidoActual.current = pedido
  const enviarAoSair = useRef(true)
  enviarAoSair.current = opcoes.enviarAoSair !== false
  /** false = não foi possível enviar (fica no pedido). `destinoId`: o pedido para onde se vai (o mesmo = não sai). */
  const sairDoPedido = useCallback(async (destinoId?: number) => {
    const actual = pedidoActual.current
    if (!actual || actual.estado !== 'Aberto' || actual.id === destinoId) return true
    const n = actual.itens.filter((i) => !i.cancelado && i.estadoCozinha === 'NaoEnviado').length
    if (n === 0) return true
    const nome = nomeTipo(actual.tipo, actual.mesaNome)
    if (!enviarAoSair.current && !window.confirm(`${nome}: há ${n} ${n === 1 ? 'produto' : 'produtos'} por enviar. Enviar agora para a cozinha/bar?`)) return true
    try {
      const enviado = await api.post<Pedido>(`/api/pedidos/${actual.id}/enviar-cozinha`, { rowVersion: actual.rowVersion })
      pedidoActual.current = enviado
      setPedido((p) => (p?.id === enviado.id ? enviado : p))
      avisos.sucesso(`${nome}: pedido enviado (${n} ${n === 1 ? 'produto' : 'produtos'}).`)
      return true
    } catch (e) {
      avisos.erro(`${nome}: o pedido não foi enviado. ${mensagemErro(e)}`)
      return false
    }
  }, [avisos])
  const sairRef = useRef(sairDoPedido)
  sairRef.current = sairDoPedido
  // Terminar sessão espera pelo envio; mudar de menu (sair deste ecrã) envia sem esperar.
  useEffect(() => {
    registarSaidaPedido(() => sairRef.current())
    return () => {
      registarSaidaPedido(null)
      void sairRef.current()
    }
  }, [])

  const abrirPedido = useCallback(async (id: number) => {
    if (!(await sairDoPedido(id))) return
    try {
      setPedido(await api.get<Pedido>(`/api/pedidos/${id}`))
      setRascunho(null)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }, [avisos, sairDoPedido])

  /** Abre o pedido da mesa, ou prepara um pedido novo para ela. */
  const escolherMesa = useCallback(async (mesa: Mesa, confirmarReservada = false) => {
    setDialogo(null)
    if (mesaDeOutro(mesa, utilizador?.id, tem('pos.mesas-outros'))) return void avisos.erro(avisoMesaDeOutro(mesa))
    if (pedidoActual.current?.mesaId !== mesa.id) {
      if (!(await sairDoPedido())) return
      // A actualização em tempo real da conta anterior (pelo envio) já não a pode trazer de volta ao ecrã.
      pedidoNoEcra.current = null
    }
    if (mesa.estado === 'Ocupada' || mesa.pedidosAbertos > 0) {
      const r = await api.get<Pagina<PedidoResumo>>(`/api/pedidos?estado=Aberto&mesaId=${mesa.id}&tamanho=1`).catch(() => null)
      if (r?.itens[0]) return void abrirPedido(r.itens[0].id)
    }
    if (mesa.estado === 'Reservada' && !confirmarReservada) return setDialogo({ tipo: 'reservada', mesa })
    setPedido(null)
    // Configuração «Nome do cliente ao abrir a mesa»: pede o nome antes do primeiro produto.
    if ((opcoes.nomeClienteMesa ?? 'nao') !== 'nao') return setDialogo({ tipo: 'nome-mesa', mesa, confirmarReservada })
    setRascunho({ tipo: 'Mesa', mesa, confirmarReservada, chave: novaChaveIdempotencia() })
  }, [abrirPedido, avisos, opcoes.nomeClienteMesa, sairDoPedido, tem, utilizador?.id])

  // Entrada por URL: /pos?mesa=ID (a partir do mapa de mesas), /pos?pedido=ID ou /pos?tipo=TakeAway|Delivery.
  useEffect(() => {
    const idMesa = Number(parametros.get('mesa'))
    const idPedido = Number(parametros.get('pedido'))
    const tipo = parametros.get('tipo')
    if (idPedido) void abrirPedido(idPedido)
    else if (idMesa) api.get<Mesa>(`/api/mesas/${idMesa}`).then((m) => void escolherMesa(m)).catch((e) => avisos.erro(mensagemErro(e)))
    else if (tipo === 'TakeAway' || tipo === 'Delivery') setDialogo({ tipo: 'entrega', pedido: tipo })
    if (idMesa || idPedido || tipo) setParametros({}, { replace: true })
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // Actualização em segundo plano: só se aplica se o pedido ainda for o que está no ecrã
  // (entretanto o operador pode ter começado outra venda, e esta resposta não a pode substituir).
  const pedidoNoEcra = useRef<number | null>(null)
  pedidoNoEcra.current = pedido?.id ?? null
  const actualizarNoEcra = useCallback(async (id: number) => {
    const actual = await api.get<Pedido>(`/api/pedidos/${id}`).catch(() => null)
    if (actual && pedidoNoEcra.current === id) setPedido(actual)
  }, [])

  // Tempo real: outro terminal (ou a cozinha) alterou o pedido aberto neste ecrã.
  useEvento('pedidoAlterado', (d) => {
    void abertos.recarregar()
    if (mostrarStock) void stock.recarregar()
    if (pedido && d.pedidoId === pedido.id && !aGravar) void actualizarNoEcra(pedido.id)
  })
  useEvento('mesasAlteradas', () => void mesas.recarregar())
  useEvento('itensProntos', (d) => avisos.sucesso(`Pronto${d.mesa ? ` — mesa ${d.mesa}` : ` — ${d.pedidoNumero}`}: ${d.produtos.join(', ')}`))
  useEvento('religado', () => {
    void abertos.recarregar()
    void mesas.recarregar()
    if (pedido && !aGravar) void actualizarNoEcra(pedido.id)
  })

  /** Executa uma alteração ao pedido; em conflito (409) recarrega a versão actual. */
  const executar = async (accao: () => Promise<Pedido>, sucesso?: string) => {
    setAGravar(true)
    try {
      const actualizado = await accao()
      setRascunho(null)
      // Conta fechada sem pedido (botão, ou último produto retirado): a mesa fica livre e o ecrã volta ao início.
      if (actualizado.estado === 'Descartado') {
        setPedido(null)
        avisos.sucesso(actualizado.mesaNome ? `Conta fechada sem pedido: mesa ${actualizado.mesaNome} livre.` : 'Conta fechada sem pedido.')
        return true
      }
      pedidoActual.current = actualizado
      setPedido(actualizado)
      if (sucesso) avisos.sucesso(sucesso)
      return true
    } catch (e) {
      avisos.erro(mensagemErro(e))
      if (e instanceof ErroApi && e.estado === 409 && pedido) await abrirPedido(pedido.id)
      return false
    } finally {
      setAGravar(false)
      void abertos.recarregar()
    }
  }

  const novaVendaBalcao = (): Rascunho => ({ tipo: 'Balcao', chave: novaChaveIdempotencia() })
  // Tabela de preço activa: a do pedido; antes de o criar, a do retalho (balcão) ou a da zona da mesa escolhida.
  const tabelaRetalhoId = publicas.dados?.tabelaRetalhoId ?? null
  const podeRetalho = tabelaRetalhoId !== null && tem('pos.tabela-precos')
  // Com a permissão mas sem tabela escolhida: o botão aparece desligado, a dizer onde se configura.
  const retalhoPorConfigurar = tabelaRetalhoId === null && tem('pos.tabela-precos') && !!publicas.dados
  const tabelaActiva = pedido?.estado === 'Aberto'
    ? pedido.tabelaPrecoId ?? null
    : rascunho?.tipo === 'Balcao' ? (retalho && podeRetalho ? tabelaRetalhoId : null)
      : rascunho?.mesa ? zonas.dados?.find((z) => z.id === rascunho.mesa?.zonaId)?.tabelaPrecoId ?? null : null
  // Promoções em vigor para o tipo de venda (e a zona da mesa): o servidor volta a decidir ao lançar.
  const modoVenda: TipoPedido | null = pedido?.estado === 'Aberto' ? pedido.tipo : rascunho?.tipo ?? null
  const zonaVenda = pedido?.estado === 'Aberto' ? mesas.dados?.find((m) => m.id === pedido.mesaId)?.zonaId : rascunho?.mesa?.zonaId
  const promocoes = useDados(() => (modoVenda ? api.get<PromocaoProdutoAgora[]>('/api/promocoes/agora' + query({ tipo: modoVenda, zonaId: zonaVenda })) : Promise.resolve([])),
    [modoVenda, zonaVenda, minuto])
  const promocaoDe = (produto: Produto) => promocoes.dados?.find((x) => x.produtoId === produto.id)
  const precoDe = (produto: Produto) => precoComPromocao(precoNaTabela(produto, tabelaActiva), promocaoDe(produto))

  /** Balcão: Normal ↔ Retalho. Com a venda já criada, o servidor recalcula os itens (só sem pagamentos). */
  const alternarRetalho = () => {
    const novo = !retalho
    if (pedido?.estado === 'Aberto' && pedido.tipo === 'Balcao') {
      void executar(() => api.post<Pedido>(`/api/pedidos/${pedido.id}/tabela-precos`, { retalho: novo, rowVersion: pedido.rowVersion }),
        novo ? 'Preços de retalho.' : 'Preços normais.')
    }
    setRetalho(novo)
  }
  const iniciarBalcao = async () => {
    if (!(await sairDoPedido())) return
    pedidoNoEcra.current = null
    setPedido(null)
    setRascunho(novaVendaBalcao())
  }

  /** Sem quantidade: produtos marcados «pede a quantidade» abrem o diálogo; os restantes lançam 1. */
  const adicionarProduto = (produto: Produto, indicada?: number, acompanhamentos?: number[], preco?: number) => {
    if (aGravar) return
    if (bloqueioDia) return avisos.erro(bloqueioDia)
    if (!produto.disponivel) return avisos.erro(`${produto.nome} está esgotado.`)
    const semVenda = !(pedido?.estado === 'Aberto') && !rascunho && !opcoes.balcao
    if (indicada === undefined && produto.pedeQuantidade) {
      if (semVenda) return avisos.erro('Escolha primeiro o tipo de venda.')
      return setDialogo({ tipo: 'quantidade', produto: { ...produto, precoVenda: precoDe(produto) } })
    }
    const quantidade = indicada ?? 1
    // Preço livre: pede o preço (com a permissão); o servidor volta a verificar a permissão e o produto.
    if (preco === undefined && produto.pedePreco) {
      if (!tem('pos.preco-livre')) return avisos.erro(`Não tem permissão para indicar o preço de ${produto.nome}.`)
      if (semVenda) return avisos.erro('Escolha primeiro o tipo de venda.')
      return setDialogo({ tipo: 'preco', produto: { ...produto, precoVenda: precoDe(produto) }, quantidade })
    }
    // Pratos com acompanhamentos (ex.: arroz, batata, salada): o empregado escolhe-os antes de lançar.
    if (acompanhamentos === undefined && produto.temAcompanhamentos) {
      if (semVenda) return avisos.erro('Escolha primeiro o tipo de venda.')
      return setDialogo({ tipo: 'acompanhamentos', produto, quantidade, preco })
    }
    const item = { produtoId: produto.id, quantidade, acompanhamentos: acompanhamentos?.length ? acompanhamentos : undefined, preco }
    if (pedido && pedido.estado === 'Aberto') {
      // Mesmo produto ainda por enviar, sem observações nem acompanhamentos: soma à linha existente em vez de criar outra.
      const linha = produto.temAcompanhamentos || preco !== undefined ? undefined
        : pedido.itens.find((i) => i.produtoId === produto.id && !i.cancelado && i.estadoCozinha === 'NaoEnviado' && !i.observacoes && !i.acompanhamentos)
      if (linha && linha.quantidade + quantidade <= 999)
        return void executar(() => api.put<Pedido>(`/api/pedidos/${pedido.id}/itens/${linha.id}`, { quantidade: linha.quantidade + quantidade, observacoes: null, rowVersion: pedido.rowVersion }))
      return void executar(() => api.post<Pedido>(`/api/pedidos/${pedido.id}/itens`, { itens: [item], rowVersion: pedido.rowVersion, terminalId: lerTerminalLocal() }))
    }
    // Passar um produto no leitor sem venda iniciada começa uma venda ao balcão.
    const novo = rascunho ?? (opcoes.balcao ? novaVendaBalcao() : null)
    if (!novo) return avisos.erro('Escolha primeiro o tipo de venda.')
    void executar(() =>
      api.post<Pedido>('/api/pedidos', {
        tipo: novo.tipo,
        mesaId: novo.mesa?.id ?? null,
        numeroPessoas: 0,
        nomeEntrega: novo.nome || null,
        contactoEntrega: novo.contacto || null,
        enderecoEntrega: novo.endereco || null,
        confirmarMesaReservada: novo.confirmarReservada ?? false,
        retalho: novo.tipo === 'Balcao' && retalho && podeRetalho,
        terminalId: lerTerminalLocal(),
        itens: [item],
      }, { 'Idempotency-Key': novo.chave }),
    )
  }

  // Leitor de código de barras (fila de códigos e etiquetas da balança).
  const receberCodigo = useLeitorCodigos({
    activo: !!opcoes.codigoBarras && podeGravar,
    ocupado: aGravar || dialogo !== null,
    comDialogo: dialogo !== null,
    aoEncontrar: (produto, quantidade) => adicionarProduto(produto, quantidade),
    aoLimparPesquisa: () => setPesquisa(''),
    aoErro: (m) => avisos.erro(m),
  })

  const p = pedido
  const comPedido = <T,>(fn: (pedido: Pedido) => Promise<T>) => (p ? fn(p) : Promise.reject(new Error('Sem pedido')))

  // Nome do cliente junto da mesa (ex.: «Mesa 4 · Sr. João»), se foi escrito.
  const cabecalho = p
    ? nomeTipo(p.tipo, p.mesaNome) + (p.tipo === 'Mesa' && p.nomeEntrega ? ` · ${p.nomeEntrega}` : '')
    : rascunho
      ? `${nomeTipo(rascunho.tipo, rascunho.mesa?.nome)}${rascunho.tipo === 'Mesa' && rascunho.nome ? ` · ${rascunho.nome}` : ''} (novo)`
      : 'Sem pedido'

  /**
   * Recibo automático feito por este posto quando o servidor não tem impressora de caixa para o terminal
   * (ex.: impressora de talão USB ligada ao próprio posto). Com impressora no servidor, é ele que imprime.
   */
  const imprimirReciboNoPosto = async (pago: Pedido) => {
    try {
      const destino = await api.get<{ impressoraServidor: string | null; automatico: boolean }>('/api/pedidos/recibo/destino' + query({ terminalId: lerTerminalLocal() }))
      if (imprimeNoPda()) {
        if (destino.automatico) reciboNoPda(await api.get<DocumentoImpressao>(`/api/pedidos/${pago.id}/recibo/documento`))
        return
      }
      if (!destino.automatico || destino.impressoraServidor) return
      imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/pedidos/${pago.id}/recibo/documento`), 'venda-dinheiro')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'O pagamento ficou registado, mas não foi possível imprimir o recibo neste posto.'))
    }
  }

  /** Sem impressora no servidor: janela de impressão do posto (a app do PDA não a tem). */
  const imprimirNesteAparelho = (documento: DocumentoImpressao, chave: string) => {
    if (emPda()) avisos.erro('O posto não tem impressora de caixa. Escolha «Este PDA» no menu, em Recibos e contas.')
    else imprimirNoNavegador(documento, papelConfigurado(publicas.dados, chave, 80), publicas.dados, chave)
  }

  /** Recibo na impressora do próprio PDA (com as cópias configuradas). */
  const reciboNoPda = (documento: DocumentoImpressao) => {
    imprimirNoPda(documento, publicas.dados?.copias?.['venda-dinheiro'] ?? 1)
    avisos.sucesso('Recibo impresso neste PDA.')
  }

  const imprimir = async () => {
    if (!p) return
    if (imprimeNoPda()) {
      try {
        reciboNoPda(await api.get<DocumentoImpressao>(`/api/pedidos/${p.id}/recibo/documento`))
      } catch (e) {
        avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
      }
      return
    }
    try {
      // Impressora de caixa configurada no servidor (deste terminal ou a geral): imprime sem diálogo.
      const r = await api.post<{ impressora: string; pdf: boolean }>(`/api/pedidos/${p.id}/recibo/imprimir`, { terminalId: lerTerminalLocal() })
      avisos.sucesso(r.pdf ? 'O recibo abre em PDF dentro de momentos.' : `Recibo enviado para a impressora ${r.impressora}.`)
      return
    } catch (e) {
      if (!(e instanceof ErroApi && e.estado === 422)) {
        avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
        return
      }
    }
    // Sem impressora de caixa: janela de impressão do navegador neste posto (talão de 80 mm, com o logótipo).
    try {
      imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/pedidos/${p.id}/recibo/documento`), 'venda-dinheiro')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
    }
  }

  /** Botão «Abrir gaveta»: na impressora de pagamentos deste terminal (fica na auditoria). */
  const abrirGaveta = async () => {
    try {
      const r = await api.post<{ impressora: string }>('/api/caixa/gaveta', { terminalId: lerTerminalLocal() })
      avisos.sucesso(`Gaveta aberta (${r.impressora}).`)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível abrir a gaveta.'))
    }
  }

  /** Recibo do «Pagamento de Fatura»: no PDA, na impressora de caixa do terminal ou, sem ela, pela janela de impressão do posto. */
  const imprimirReciboFatura = async (documentoId: number) => {
    avisos.sucesso('Recibo emitido.')
    try {
      if (imprimeNoPda()) {
        imprimirNoPda(await api.get<DocumentoImpressao>(`/api/documentos/${documentoId}/impressao`), publicas.dados?.copias?.recibo ?? 1)
        return
      }
      try {
        await api.post(`/api/documentos/${documentoId}/imprimir`, { impressoraId: null, terminalId: lerTerminalLocal() })
      } catch (e) {
        if (!(e instanceof ErroApi && e.estado === 422)) throw e
        imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/documentos/${documentoId}/impressao`), 'recibo')
      }
    } catch (e) {
      avisos.erro(mensagemErro(e, 'O recibo foi emitido, mas não foi possível imprimi-lo.'))
    }
  }

  /** Conta para o cliente: na impressora de caixa do terminal (directa ou PDF) ou, sem ela, pela janela de impressão deste posto. */
  const pedirConta = async () => {
    if (!p) return
    try {
      // No PDA com impressora própria o servidor só compõe a conta (semImpressora).
      const r = await api.post<{ impressora: string | null; pdf: boolean; documento: DocumentoImpressao }>(`/api/pedidos/${p.id}/conta`, { terminalId: lerTerminalLocal(), semImpressora: imprimeNoPda() })
      if (imprimeNoPda()) {
        imprimirNoPda(r.documento, publicas.dados?.copias?.conta ?? 1)
        avisos.sucesso('Conta impressa neste PDA.')
      } else if (r.impressora) avisos.sucesso(r.pdf ? 'A conta abre em PDF dentro de momentos.' : `Conta enviada para a impressora ${r.impressora}.`)
      else imprimirNesteAparelho(r.documento, 'conta')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível imprimir a conta.'))
    }
  }

  const reimprimirTaloes = async () => {
    if (!p) return
    try {
      const r = await api.post<{ itens: number }>(`/api/pedidos/${p.id}/taloes/reimprimir`)
      avisos.sucesso(`Talões reenviados para a produção (${r.itens} ${r.itens === 1 ? 'item' : 'itens'}).`)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível reimprimir os talões.'))
    }
  }

  const listaProdutos = produtos.dados?.itens ?? []
  // Categorias principais nos separadores; as subcategorias da escolhida aparecem por baixo.
  // Categorias só de stock (matérias-primas) e as subcategorias delas não aparecem no POS.
  const ocultas = new Set(categorias.dados?.filter((c) => c.ocultaNoPos).map((c) => c.id) ?? [])
  const categoriasPos = categorias.dados?.filter((c) => !ocultas.has(c.id) && !(c.categoriaPaiId && ocultas.has(c.categoriaPaiId))) ?? []
  const principaisPos = categoriasPos.filter((c) => !c.categoriaPaiId)
  const seleccionada = categorias.dados?.find((c) => c.id === categoriaId)
  const principalSeleccionada = seleccionada ? seleccionada.categoriaPaiId ?? seleccionada.id : null
  const subcategoriasPos = categoriasPos.filter((c) => c.categoriaPaiId === principalSeleccionada)
  const corCategoria = (id: number) => categorias.dados?.find((c) => c.id === id)?.cor ?? '#2563EB'
  // A venda só começa depois de escolhido o tipo (mesa, Take Away, Delivery ou Balcão).
  const modo: TipoPedido | null = p?.tipo ?? rascunho?.tipo ?? null
  const classeModo = (t: TipoPedido) => (modo === t ? 'btn-primario' : 'btn-secundario')

  return (
    // Ocupa a área de conteúdo inteira (descontando as margens do main), mesmo com as faixas de aviso por cima: o botão Pagar fica sempre à vista.
    <div className="-m-4 flex h-[calc(100%+2rem)] flex-col gap-3 p-3 lg:-m-6 lg:h-[calc(100%+3rem)] lg:flex-row">
      {/* Área de produtos */}
      {/* min-w-0: com muitas categorias, a barra de categorias desliza em vez de alargar a página. */}
      <section className={`min-h-0 min-w-0 flex-1 flex-col gap-3 lg:flex ${vistaMovel === 'produtos' ? 'flex' : 'hidden'}`} aria-label="Produtos">
        {bloqueioDia && (
          <Alerta tipo="erro">
            {bloqueioDia}
            {['caixa.operar', 'caixa.ver-todas', 'caixa.dia'].some((p) => tem(p)) && <> <Link to="/caixa" className="font-medium underline">Ir para o Caixa</Link></>}
          </Alerta>
        )}
        <div className="flex flex-wrap items-center gap-2">
          {opcoes.balcao && (
            <button type="button" className={classeModo('Balcao')} aria-pressed={modo === 'Balcao'} onClick={() => void iniciarBalcao()} disabled={!podeGravar}>
              <Store className="h-4 w-4" aria-hidden /> Balcão
            </button>
          )}
          {modo === 'Balcao' && retalhoPorConfigurar && (
            <button type="button" role="switch" aria-checked={false}
              onClick={() => avisos.erro('O preço de retalho ainda não está configurado: escolha a tabela em Configurações → Documentos e POS.')}
              className="min-h-11 rounded-lg bg-superficie px-3 text-sm font-semibold text-slate-400 ring-1 ring-slate-300"
              title="Escolha a tabela de retalho em Configurações → Documentos e POS">
              <Tags className="mr-1 inline h-4 w-4" aria-hidden /> Normal
            </button>
          )}
          {modo === 'Balcao' && podeRetalho && (
            <button type="button" role="switch" aria-checked={retalho} onClick={alternarRetalho} disabled={!podeGravar || aGravar || (p?.totalPago ?? 0) > 0}
              className={`min-h-11 rounded-lg px-3 text-sm font-semibold ring-1 ${retalho ? 'bg-amber-500 text-white ring-amber-600' : 'bg-superficie text-slate-700 ring-slate-300'}`}
              title="Muda os preços desta venda para a tabela de retalho">
              <Tags className="mr-1 inline h-4 w-4" aria-hidden /> {retalho ? 'Retalho' : 'Normal'}
            </button>
          )}
          {opcoes.mesa && (
            <button type="button" className={classeModo('Mesa')} aria-pressed={modo === 'Mesa'} onClick={() => setDialogo({ tipo: 'mesa' })} disabled={!podeGravar}>
              <LayoutGrid className="h-4 w-4" aria-hidden /> Mesa
            </button>
          )}
          {opcoes.takeAway && (
            <button type="button" className={classeModo('TakeAway')} aria-pressed={modo === 'TakeAway'} onClick={() => setDialogo({ tipo: 'entrega', pedido: 'TakeAway' })} disabled={!podeGravar}>
              <ShoppingBag className="h-4 w-4" aria-hidden /> Take Away
            </button>
          )}
          {opcoes.delivery && (
            <button type="button" className={classeModo('Delivery')} aria-pressed={modo === 'Delivery'} onClick={() => setDialogo({ tipo: 'entrega', pedido: 'Delivery' })} disabled={!podeGravar}>
              <Truck className="h-4 w-4" aria-hidden /> Delivery
            </button>
          )}
          <button type="button" className="btn-secundario" onClick={() => setDialogo({ tipo: 'abertos' })}>
            <ClipboardList className="h-4 w-4" aria-hidden /> Abertos ({abertos.dados?.total ?? 0})
          </button>
          {tem('pagamentos.registar') && (
            <button type="button" className="btn-secundario" onClick={() => setDialogo({ tipo: 'pagamento-fatura' })} disabled={!podeGravar}>
              <ReceiptText className="h-4 w-4" aria-hidden /> Pagamento de Fatura
            </button>
          )}
          {(tem('caixa.operar') || tem('pagamentos.registar')) && (
            <button type="button" className="btn-secundario" onClick={() => void abrirGaveta()} disabled={!podeGravar} title="Abre a gaveta do dinheiro da impressora de pagamentos deste terminal">
              <Archive className="h-4 w-4" aria-hidden /> Abrir gaveta
            </button>
          )}
          {modo && (
            <div className="relative ml-auto min-w-48 flex-1 sm:max-w-xs">
              <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" aria-hidden />
              <input type="search" className="campo pl-9" placeholder="Pesquisar produto ou código…" value={pesquisa} onChange={(e) => setPesquisa(e.target.value)} aria-label="Pesquisar produto"
                onKeyDown={(e) => {
                  if (e.key === 'Enter' && opcoes.codigoBarras && pesquisa.trim() && !pesquisa.includes(' ')) receberCodigo(pesquisa.trim(), true)
                }} />
            </div>
          )}
          {modo && <BotaoCamara compacto rotulo="Lançar produto pelo código de barras (câmara)" aoLer={(c) => c && receberCodigo(c)} />}
        </div>

        {!modo ? (
          <InicioVenda mesas={mesasPosto} erroMesas={mesas.erro} podeGravar={podeGravar} opcoes={opcoes}
            aoBalcao={() => void iniciarBalcao()}
            aoEscolherMesa={(m) => void escolherMesa(m)}
            zonaId={zonaMesas} aoMudarZona={setZonaMesas}
            aoEscolherEntrega={(t) => setDialogo({ tipo: 'entrega', pedido: t })} />
        ) : (<>
        <div className="flex gap-2 overflow-x-auto pb-1" role="tablist" aria-label="Categorias">
          <button type="button" role="tab" aria-selected={categoriaId === null} onClick={() => setCategoriaId(null)}
            className={`min-h-11 shrink-0 rounded-full px-4 text-sm font-medium ${categoriaId === null ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>
            Todas
          </button>
          {principaisPos.map((c) => (
            <button key={c.id} type="button" role="tab" aria-selected={principalSeleccionada === c.id} onClick={() => setCategoriaId(c.id)}
              className={`min-h-11 shrink-0 rounded-full px-4 text-sm font-medium ${principalSeleccionada === c.id ? 'text-white' : 'bg-superficie ring-1 ring-slate-300'}`}
              style={principalSeleccionada === c.id ? { backgroundColor: c.cor ?? '#2563EB' } : undefined}>
              {c.nome}
            </button>
          ))}
        </div>
        {subcategoriasPos.length > 0 && principalSeleccionada !== null && (
          <div className="-mt-1 flex gap-2 overflow-x-auto pb-1" role="tablist" aria-label="Subcategorias">
            <button type="button" role="tab" aria-selected={categoriaId === principalSeleccionada} onClick={() => setCategoriaId(principalSeleccionada)}
              className={`min-h-9 shrink-0 rounded-full px-3 text-xs font-medium ${categoriaId === principalSeleccionada ? 'bg-slate-800 text-superficie' : 'bg-superficie ring-1 ring-slate-300'}`}>
              Todas
            </button>
            {subcategoriasPos.map((c) => (
              <button key={c.id} type="button" role="tab" aria-selected={categoriaId === c.id} onClick={() => setCategoriaId(c.id)}
                className={`min-h-9 shrink-0 rounded-full px-3 text-xs font-medium ${categoriaId === c.id ? 'text-white' : 'bg-superficie ring-1 ring-slate-300'}`}
                style={categoriaId === c.id ? { backgroundColor: c.cor ?? '#2563EB' } : undefined}>
                {c.nome}
              </button>
            ))}
          </div>
        )}

        {produtos.erro && <Alerta tipo="erro">{produtos.erro}</Alerta>}
        {/* Colunas pelo espaço realmente disponível (menu recolhido, painel do pedido), não pela largura do ecrã. */}
        <div className="grid min-h-0 flex-1 auto-rows-min grid-cols-[repeat(auto-fill,minmax(8.5rem,1fr))] gap-2 overflow-y-auto tactil:grid-cols-[repeat(auto-fill,minmax(9.5rem,1fr))] tactil:gap-3">
          {listaProdutos.length === 0 && !produtos.aCarregar && (
            <div className="col-span-full"><Vazio texto={semEscolha ? 'Escolha uma categoria (ou pesquise) para ver os produtos.' : 'Sem produtos activos nesta categoria.'} /></div>
          )}
          {listaProdutos.map((pr) => (
            <button key={pr.id} type="button" onClick={() => adicionarProduto(pr)} disabled={aGravar || !podeGravar || !pr.disponivel}
              className="relative flex min-h-24 flex-col justify-between rounded-xl border-l-8 bg-superficie p-3 text-left shadow-sm ring-1 ring-slate-200 transition hover:shadow active:scale-[0.98] disabled:opacity-50 tactil:min-h-28 tactil:text-lg"
              style={{ borderLeftColor: corCategoria(pr.categoriaId) }}>
              {pr.imagemUrl && <img src={pr.imagemUrl} alt="" loading="lazy" className="mb-2 h-20 w-full rounded-md object-cover" />}
              {promocaoDe(pr) && <span className="absolute right-1 top-1 rounded bg-amber-500 px-1.5 py-0.5 text-xs font-bold text-white" title={promocaoDe(pr)!.nome}>Promo</span>}
              <span className="font-medium leading-tight">{pr.nome}</span>
              <span className="mt-2 font-semibold text-primaria-700 tabular-nums">{formatarMoeda(precoDe(pr))}</span>
              {mostrarStock && stockPorProduto.get(pr.id) && (() => {
                const s = stockPorProduto.get(pr.id)!
                const cor = s.quantidade <= 0 ? 'bg-red-100 text-red-800' : s.baixo ? 'bg-amber-100 text-amber-800' : 'bg-slate-100 text-slate-700'
                return (
                  <span className={`mt-1 self-start rounded px-1.5 py-0.5 text-xs font-medium tabular-nums ${cor}`} data-testid="stock-produto">
                    Stock: {s.quantidade.toLocaleString('pt-PT', { maximumFractionDigits: 3 })}
                  </span>
                )
              })()}
              {!pr.disponivel && <span className="absolute right-2 top-2"><Etiqueta cor="amarelo">Esgotado</Etiqueta></span>}
            </button>
          ))}
        </div>
        </>)}
      </section>

      {/* Alternar entre produtos e pedido nos ecrãs pequenos */}
      <div role="tablist" aria-label="Vista da venda" className="order-last grid shrink-0 grid-cols-2 gap-2 lg:hidden">
        <button type="button" role="tab" aria-selected={vistaMovel === 'produtos'} onClick={() => setVistaMovel('produtos')}
          className={`min-h-12 rounded-lg font-semibold ${vistaMovel === 'produtos' ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>Produtos</button>
        <button type="button" role="tab" aria-selected={vistaMovel === 'pedido'} onClick={() => setVistaMovel('pedido')}
          className={`min-h-12 rounded-lg font-semibold ${vistaMovel === 'pedido' ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>
          Pedido{p ? ` · ${formatarMoeda(p.total)}` : ''}
        </button>
      </div>

      {/* Pedido actual */}
      <div className={`relative min-h-0 w-full flex-1 lg:block lg:w-80 lg:flex-none xl:w-96 ${vistaMovel === 'pedido' ? 'block' : 'hidden'}`}>
        {aGravar && <Loader2 className="absolute right-14 top-4 h-5 w-5 animate-spin text-primaria-600" aria-label="A gravar" />}
        <PainelPedido
          pedido={p}
          cabecalho={cabecalho}
          aGravar={aGravar}
          podeGravar={podeGravar}
          permissoes={{
            desconto: tem('pos.desconto'),
            cancelarItem: tem('pos.cancelar-item'),
            cancelarPedido: tem('pos.cancelar-pedido'),
            transferir: tem('pos.transferir-mesa'),
            passarMesa: tem('pos.mesas-outros'),
            pagar: tem('pagamentos.registar'),
            estornar: tem('pagamentos.anular'),
            consumoInterno: tem('pos.consumo-interno'),
          }}
          accoes={{
            alterarQuantidade: (item, quantidade) => void executar(() => comPedido((x) =>
              api.put<Pedido>(`/api/pedidos/${x.id}/itens/${item.id}`, { quantidade, observacoes: item.observacoes, rowVersion: x.rowVersion }))),
            remover: (item) => void executar(() => comPedido((x) => api.post<Pedido>(`/api/pedidos/${x.id}/itens/${item.id}/remover`, { rowVersion: x.rowVersion }))),
            observacoes: (item) => setDialogo({ tipo: 'observacoes', item }),
            comentarioPedido: () => setDialogo({ tipo: 'comentario-pedido' }),
            nomeCliente: () => setDialogo({ tipo: 'nome-cliente' }),
            cancelarItem: (item) => setDialogo({ tipo: 'cancelar-item', item }),
            enviarCozinha: () => void executar(() => comPedido((x) => api.post<Pedido>(`/api/pedidos/${x.id}/enviar-cozinha`, { rowVersion: x.rowVersion })), 'Pedido enviado.'),
            desconto: () => setDialogo({ tipo: 'desconto' }),
            transferir: () => setDialogo({ tipo: 'transferir' }),
            separar: () => setDialogo({ tipo: 'separar' }),
            passarMesa: () => setDialogo({ tipo: 'passar-mesa' }),
            pagar: () => setDialogo({ tipo: 'pagamento' }),
            cancelarPedido: () => setDialogo({ tipo: 'cancelar-pedido' }),
            descartar: () => {
              if (window.confirm('Fechar esta conta sem pedido? Nada foi enviado para a cozinha/bar: não fica anulação e a mesa fica livre.'))
                void executar(() => comPedido((x) => api.post<Pedido>(`/api/pedidos/${x.id}/descartar`, { rowVersion: x.rowVersion })))
            },
            consumoInterno: () => setDialogo({ tipo: 'consumo-interno' }),
            anularConsumo: () => setDialogo({ tipo: 'anular-consumo' }),
            imprimirRecibo: () => void imprimir(),
            reimprimirTaloes: () => void reimprimirTaloes(),
            pedirConta: () => void pedirConta(),
            estornar: () => setDialogo({ tipo: 'estorno' }),
            cliente: () => setDialogo({ tipo: 'cliente' }),
            fechar: () => void sairDoPedido().then((ok) => { if (ok) { setPedido(null); setRascunho(null) } }),
          }}
        />
      </div>

      {dialogo?.tipo === 'mesa' && mesasPosto && (
        <DialogoMesa titulo="Escolher mesa" mesas={mesasPosto} aoFechar={() => setDialogo(null)} aoEscolher={(m) => void escolherMesa(m)} />
      )}
      {dialogo?.tipo === 'reservada' && (
        <Modal titulo={`Mesa ${dialogo.mesa.nome} reservada`} aoFechar={() => setDialogo(null)}
          rodape={<><button type="button" className="btn-secundario" onClick={() => setDialogo(null)}>Cancelar</button>
            <button type="button" className="btn-primario" onClick={() => void escolherMesa(dialogo.mesa, true)}>Ocupar mesmo assim</button></>}>
          <p className="text-sm">Esta mesa está reservada. Confirme que pretende ocupá-la com um novo pedido.</p>
        </Modal>
      )}
      {dialogo?.tipo === 'nome-mesa' && (
        <DialogoNomeCliente titulo={`Abrir a mesa ${dialogo.mesa.nome}`} obrigatorio={opcoes.nomeClienteMesa === 'obrigatorio'}
          inicial={dialogo.mesa.nomeReserva ?? ''} aviso={dialogo.mesa.nomeReserva ? 'Nome da reserva desta mesa; pode alterá-lo.' : 'Sai no mapa das mesas, nos talões da cozinha e na conta.'}
          aoFechar={() => setDialogo(null)}
          aoSaltar={opcoes.nomeClienteMesa === 'obrigatorio' ? undefined : () => {
            setDialogo(null)
            setRascunho({ tipo: 'Mesa', mesa: dialogo.mesa, confirmarReservada: dialogo.confirmarReservada, chave: novaChaveIdempotencia() })
          }}
          aoConfirmar={(nome) => {
            setDialogo(null)
            setRascunho({ tipo: 'Mesa', mesa: dialogo.mesa, nome: nome || undefined, confirmarReservada: dialogo.confirmarReservada, chave: novaChaveIdempotencia() })
          }} />
      )}
      {dialogo?.tipo === 'nome-cliente' && p && (
        <DialogoNomeCliente titulo={`Nome do cliente — ${nomeTipo(p.tipo, p.mesaNome)}`} inicial={p.nomeEntrega ?? ''}
          obrigatorio={!p.clienteId && (p.tipo === 'Delivery' || (p.tipo === 'Mesa' && opcoes.nomeClienteMesa === 'obrigatorio'))}
          aviso="Sai no mapa das mesas, nos talões da cozinha e na conta."
          aoFechar={() => setDialogo(null)}
          aoConfirmar={async (nome) => {
            if (nome === (p.nomeEntrega ?? '')) return setDialogo(null)
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/nome-cliente`, { nome: nome || null, rowVersion: p.rowVersion }), 'Nome do cliente guardado.'))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'transferir' && mesasPosto && p && (
        <DialogoMesa titulo="Transferir para a mesa…" apenasLivres mesas={mesasPosto.filter((m) => m.id !== p.mesaId)} aoFechar={() => setDialogo(null)}
          aoEscolher={(m) => { setDialogo(null); void executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/transferir`, { mesaDestinoId: m.id, motivo: null, rowVersion: p.rowVersion }), `Pedido transferido para a mesa ${m.nome}.`) }} />
      )}
      {dialogo?.tipo === 'separar' && p && (
        <DialogoSepararConta pedido={p} mesas={mesasPosto} podeOutraMesa={tem('pos.transferir-mesa')} aoFechar={() => setDialogo(null)}
          aoSeparar={(r, mesa) => {
            void abertos.recarregar()
            if (mesa) {
              pedidoActual.current = r.origem
              setPedido(r.origem)
              setDialogo(null)
              avisos.sucesso(`Produtos passados para a mesa ${mesa.nome}.`)
              return
            }
            // Conta à parte: abre-se logo o pagamento; depois de paga, o ecrã volta à mesa de origem.
            // Já no ecrã: o aviso em tempo real da conta de origem (chega durante a separação) não a pode trazer de volta.
            contaDeOrigem.current = r.origem.id
            pedidoNoEcra.current = r.destino.id
            pedidoActual.current = r.destino
            setPedido(r.destino)
            setDialogo({ tipo: 'pagamento' })
            avisos.sucesso(`Conta à parte ${r.destino.numero}: ${formatarMoeda(r.destino.total)}. Fica na mesa ${r.origem.mesaNome}: ${formatarMoeda(r.origem.total)}.`)
          }} />
      )}
      {dialogo?.tipo === 'passar-mesa' && p && (
        <DialogoPassarMesa pedido={p} aoFechar={() => setDialogo(null)}
          aoConfirmar={async (id, nome) => { setDialogo(null); await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/responsavel`, { utilizadorId: id, rowVersion: p.rowVersion }), `A mesa ${p.mesaNome} passou para ${nome}.`) }} />
      )}
      {dialogo?.tipo === 'entrega' && (
        <DialogoEntrega tipo={dialogo.pedido} aoFechar={() => setDialogo(null)}
          aoConfirmar={(d) => void sairDoPedido().then((ok) => {
            setDialogo(null)
            if (!ok) return
            // Como na troca de mesa: a actualização em tempo real do pedido anterior não o traz de volta ao ecrã.
            pedidoNoEcra.current = null
            setPedido(null)
            setRascunho({ tipo: dialogo.pedido, nome: d.nome, contacto: d.contacto, endereco: d.endereco, chave: novaChaveIdempotencia() })
          })} />
      )}
      {dialogo?.tipo === 'quantidade' && (
        <DialogoQuantidade produto={dialogo.produto.nome} unidade={dialogo.produto.unidade} aoFechar={() => setDialogo(null)}
          aoPesar={(peso) => setPesagem(peso === null ? null : { produtoId: dialogo.produto.id, peso })}
          aoConfirmar={(q) => { setDialogo(null); adicionarProduto(dialogo.produto, q) }} />
      )}
      {dialogo?.tipo === 'acompanhamentos' && (
        <DialogoAcompanhamentos produtoId={dialogo.produto.id} produto={dialogo.produto.nome} aoFechar={() => setDialogo(null)}
          aoConfirmar={(escolhidas) => { setDialogo(null); adicionarProduto(dialogo.produto, dialogo.quantidade, escolhidas, dialogo.preco) }} />
      )}
      {dialogo?.tipo === 'preco' && (
        <DialogoPreco produto={dialogo.produto.nome} sugerido={dialogo.produto.precoVenda} quantidade={dialogo.quantidade} unidade={dialogo.produto.unidade}
          aoFechar={() => setDialogo(null)}
          aoConfirmar={(preco) => { setDialogo(null); adicionarProduto(dialogo.produto, dialogo.quantidade, undefined, preco) }} />
      )}
      {dialogo?.tipo === 'observacoes' && p && (
        <DialogoObservacoes produto={dialogo.item.nomeProduto} inicial={dialogo.item.observacoes ?? ''} aoFechar={() => setDialogo(null)}
          sugestoes={opcoes.sugestoes ?? []}
          aviso={dialogo.item.estadoCozinha !== 'NaoEnviado' ? 'Este produto já foi enviado: ao guardar, sai um talão de ALTERAÇÃO na cozinha/bar com o comentário novo.' : undefined}
          aoConfirmar={async (texto) => {
            if (texto === (dialogo.item.observacoes ?? '')) return setDialogo(null)
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/itens/${dialogo.item.id}/comentario`, { texto: texto || null, rowVersion: p.rowVersion })))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'comentario-pedido' && p && (
        <DialogoObservacoes produto={`pedido ${p.numero}`} inicial={p.observacoes ?? ''} aoFechar={() => setDialogo(null)}
          aviso="Sai no fim dos talões da cozinha/bar enviados a seguir."
          aoConfirmar={async (texto) => {
            if (texto === (p.observacoes ?? '')) return setDialogo(null)
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/comentario`, { texto: texto || null, rowVersion: p.rowVersion })))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'cancelar-item' && p && (
        <DialogoMotivo titulo={`Cancelar ${dialogo.item.nomeProduto}`} texto="Cancelar item" aoFechar={() => setDialogo(null)}
          descricao="O item já foi enviado. O cancelamento fica registado com o seu nome e o motivo, e a cozinha é avisada."
          aoConfirmar={async (motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/itens/${dialogo.item.id}/cancelar`, { motivo, rowVersion: p.rowVersion }), 'Item cancelado.'))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'cancelar-pedido' && p && (
        <DialogoMotivo titulo={`Cancelar o pedido ${p.numero}`} texto="Cancelar pedido" aoFechar={() => setDialogo(null)}
          descricao="Todos os itens são cancelados e a mesa é libertada. Se houver pagamentos, terão de ser anulados primeiro."
          aoConfirmar={async (motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/cancelar`, { motivo, rowVersion: p.rowVersion }), 'Pedido cancelado.'))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'consumo-interno' && p && (
        <ModalConsumoInterno pedido={p} aoFechar={() => setDialogo(null)}
          aoRegistar={(actualizado) => {
            pedidoActual.current = actualizado // já fechado: sair dele não envia nada
            setPedido(actualizado)
            setDialogo(null)
            void abertos.recarregar()
            avisos.sucesso(`Pedido ${actualizado.numero} fechado como consumo interno (${actualizado.consumo ? nomeConsumo(actualizado.consumo.tipo) : ''}).`)
            if (actualizado.tipo === 'Balcao') void iniciarBalcao()
          }} />
      )}
      {dialogo?.tipo === 'anular-consumo' && p && (
        <DialogoMotivo titulo={`Anular o consumo interno ${p.numero}`} texto="Anular consumo interno" aoFechar={() => setDialogo(null)}
          descricao="O stock gasto é reposto e o pedido fica cancelado (com o registo do consumo). Só se anula no próprio dia."
          aoConfirmar={async (motivo) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/consumo-interno/anular`, { motivo, rowVersion: p.rowVersion }), 'Consumo interno anulado.'))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'desconto' && p && (
        <DialogoDesconto pedido={p} aoFechar={() => setDialogo(null)}
          aoConfirmar={async (d) => {
            if (await executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/desconto`, { ...d, rowVersion: p.rowVersion }), 'Desconto aplicado.'))
              setDialogo(null)
          }} />
      )}
      {dialogo?.tipo === 'pagamento-fatura' && (
        <FormRecibo titulo="Pagamento de Fatura" aoFechar={() => setDialogo(null)} aoEmitir={(id) => { setDialogo(null); void imprimirReciboFatura(id) }} />
      )}
      {dialogo?.tipo === 'pagamento' && p && (
        <ModalPagamento pedido={p} aoFechar={() => { contaDeOrigem.current = null; setDialogo(null) }} gorjetas={publicas.dados?.gorjetas ?? false}
          aoMudarRecebido={(recebido, gorjeta) => { setRecebidoVisor(recebido); setGorjetaVisor(gorjeta ?? 0) }}
          aoPagar={(actualizado) => {
            pedidoActual.current = actualizado // já fechado: sair dele não envia nada
            setPedido(actualizado)
            setDialogo(null)
            void abertos.recarregar()
            if (actualizado.estado === 'Pago') {
              visorCliente.pago(actualizado)
              avisos.sucesso(`Pedido ${actualizado.numero} pago. ${documentoVenda(actualizado.reciboNumero)}.`)
              void imprimirReciboNoPosto(actualizado)
              // Balcão: o ecrã fica logo pronto para a venda seguinte.
              if (contaDeOrigem.current) {
                const origem = contaDeOrigem.current
                contaDeOrigem.current = null
                void abrirPedido(origem)
              }
              else if (actualizado.tipo === 'Balcao') void iniciarBalcao()
            }
            else avisos.sucesso(`Pagamento registado. Em dívida: ${formatarMoeda(actualizado.emDivida)}.`)
          }} />
      )}
      {dialogo?.tipo === 'cliente' && p && (
        <DialogoCliente pedido={p} aoFechar={() => setDialogo(null)}
          aoEscolher={(clienteId) => {
            setDialogo(null)
            void executar(() => api.post<Pedido>(`/api/pedidos/${p.id}/cliente`, { clienteId, rowVersion: p.rowVersion }), clienteId ? 'Cliente associado.' : 'Cliente retirado.')
          }} />
      )}
      {dialogo?.tipo === 'estorno' && p && (
        <DialogoEstorno pedido={p} aoFechar={() => setDialogo(null)}
          aoEstornar={(actualizado) => { setPedido(actualizado); setDialogo(null); avisos.sucesso(`Pedido ${actualizado.numero} estornado.`) }} />
      )}
      {dialogo?.tipo === 'abertos' && (
        <ListaPedidos abertos={abertos.dados?.itens ?? []} aoFechar={() => setDialogo(null)} aoAbrir={(id) => { setDialogo(null); void abrirPedido(id) }} />
      )}
    </div>
  )
}
