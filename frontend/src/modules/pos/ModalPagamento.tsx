import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { Loader2, Minus, Plus, Trash2, Users } from 'lucide-react'
import { LeituraCartaoTelemovel } from '../../components/LeituraCartaoTelemovel'
import { api, ErroApi, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Carregando, Modal } from '../../components/ui'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { CartaoEvento, Cliente, MetodoPagamento, Pedido, ReservaComSinal, SessaoCaixa } from '../../types/api'
import { FATURA_A_CREDITO, SINAL_RESERVA } from '../../utils/metodos'
import { SeletorCliente } from '../facturacao/FormDocumento'
import { imprimeNoPda, lerComCamara, temCamara } from '../../utils/pda'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { guardarPartes, partesGuardadas, valorParte, valorUltimaParte } from './divisao'

interface Linha {
  chave: number
  metodoId: number | null
  valor: string
  recebido: string
  referencia: string
  /** Cartão Evento lido (saldo no momento da leitura). */
  cartao?: CartaoEvento | null
  /** Sinal de reserva: a reserva onde se desconta. */
  reserva?: ReservaComSinal | null
  /** Gorjeta escrita (MT): a parte do troco («Só uma parte») ou o valor a mais nos métodos sem troco. */
  gorjeta: string
  /** Resposta a «O troco é gorjeta?» (numerário com troco e gorjetas ligadas); null = ainda sem resposta. */
  respostaGorjeta: 'nao' | 'todo' | 'parte' | null
}

/** Métodos que não aceitam gorjeta (o servidor recusa). */
const SEM_GORJETA = ['CARTAO_EVENTO', FATURA_A_CREDITO, SINAL_RESERVA]

const MAXIMO_LINHAS = 10
const centavos = (v: number) => Math.round(v * 100) / 100

/**
 * Pagamento total ou parcial, com um ou vários métodos de uma vez (ex.: parte em numerário, parte por M-Pesa).
 * Os valores são validados no servidor, que regista tudo ou nada; aqui só se ajuda o operador.
 * A chave de idempotência é criada uma vez por tentativa: se a resposta se perder e o operador
 * carregar de novo, o servidor reconhece a chave e não duplica os pagamentos.
 */
export function ModalPagamento({ pedido, aoPagar, aoFechar, aoMudarRecebido, gorjetas = false }: {
  pedido: Pedido; aoPagar: (p: Pedido) => void; aoFechar: () => void
  /** Valor recebido escrito e a gorjeta (para o visor do cliente mostrar o troco); null sem valor escrito. */
  aoMudarRecebido?: (recebido: number | null, gorjeta?: number) => void
  /** Gorjetas ligadas (Configurações → Modos de pagamento): pergunta se o troco é gorjeta e aceita gorjeta nos outros métodos. */
  gorjetas?: boolean
}) {
  const { podeGravar } = useLigacao()
  const terminalId = lerTerminalLocal()
  const sessao = useDados(
    () => (terminalId ? api.get<SessaoCaixa | undefined>(`/api/caixa/terminais/${terminalId}/sessao-aberta`) : Promise.resolve(undefined)),
    [terminalId],
  )
  const { dados: metodos } = useDados(() => api.get<MetodoPagamento[]>('/api/caixa/metodos-pagamento'), [])
  const [linhas, setLinhas] = useState<Linha[]>([{ chave: 1, metodoId: null, valor: pedido.emDivida.toFixed(2), recebido: '', referencia: '', gorjeta: '', respostaGorjeta: null }])
  const [erro, setErro] = useState<string | null>(null)
  const [aPagar, setAPagar] = useState(false)
  const [clienteCredito, setClienteCredito] = useState<Pick<Cliente, 'id' | 'nome' | 'nuit'> | null>(
    pedido.clienteId ? { id: pedido.clienteId, nome: pedido.clienteNome ?? '', nuit: null } : null)

  // O «Sinal de reserva» só aparece quando há alguma reserva com sinal por usar.
  const { dados: sinais } = useDados(() => api.get<ReservaComSinal[]>('/api/sinais-reservas'), [])
  const comSinais = !!sinais?.length
  const activos = useMemo(() => metodos?.filter((m) => m.activo && (m.codigo !== SINAL_RESERVA || comSinais)) ?? [], [metodos, comSinais])
  useEffect(() => {
    // Só muda as linhas sem método (se nada mudar, mantém-nas: a chave do pagamento não deve mudar por recarregar os métodos).
    if (activos.length > 0) setLinhas((ls) => (ls.some((l) => l.metodoId === null) ? ls.map((l) => (l.metodoId === null ? { ...l, metodoId: activos[0].id } : l)) : ls))
  }, [activos])

  // Ao mudar os dados do pagamento é uma nova operação: nova chave. Calculada no mesmo desenho que as linhas (num efeito,
  // o botão «Confirmar» ficava activo um desenho antes da chave nova, e uma repetição podia sair com outra chave).
  // eslint-disable-next-line react-hooks/exhaustive-deps -- a chave depende de as linhas mudarem, não do seu conteúdo
  const chave = useMemo(() => novaChaveIdempotencia(), [linhas])

  // «Dividir em partes iguais»: quantas partes faltam pagar (as que ficaram guardadas neste posto, ou as pessoas da mesa).
  const [partes, setPartes] = useState(() => partesGuardadas(pedido.id) ?? Math.max(2, pedido.numeroPessoas || 0))
  const [aDividir, setADividir] = useState(false)
  const parte = valorParte(pedido.emDivida, partes)
  const ultima = valorUltimaParte(pedido.emDivida, partes)
  const pagarParte = () => {
    setADividir(true)
    setLinhas((ls) => [{ ...ls[0], valor: parte.toFixed(2), recebido: '', gorjeta: '', respostaGorjeta: null }])
  }

  /** Ao tocar em «Sinal de reserva»: a reserva desta mesa ou a única que houver fica logo escolhida. */
  const escolhaReserva = (m: MetodoPagamento, valor: string): Partial<Linha> => {
    if (m.codigo !== SINAL_RESERVA || !sinais) return { reserva: null }
    const reserva = sinais.find((x) => x.mesaId !== null && x.mesaId === pedido.mesaId) ?? (sinais.length === 1 ? sinais[0] : null)
    return { reserva, ...(reserva ? { valor: Math.min(Number(valor) || 0, reserva.saldo).toFixed(2) } : {}) }
  }

  const alterar = (chaveLinha: number, dados: Partial<Linha>) => setLinhas((ls) => ls.map((l) => (l.chave === chaveLinha ? { ...l, ...dados } : l)))

  const calculadas = linhas.map((l) => {
    const metodo = activos.find((m) => m.id === l.metodoId) ?? null
    const v = Number(l.valor)
    const aceitaGorjeta = gorjetas && !!metodo && !SEM_GORJETA.includes(metodo.codigo)
    const escrita = l.gorjeta === '' ? 0 : Number(l.gorjeta)
    // Numerário: o que sobra do recebido (o troco «bruto»); com gorjetas, pergunta-se se é gorjeta (toda, parte ou nada).
    const rTroco = l.recebido === '' || !metodo?.permiteTroco ? v : Number(l.recebido)
    const sobra = metodo?.permiteTroco && Number.isFinite(rTroco) && Number.isFinite(v) ? centavos(rTroco - v) : 0
    const pergunta = aceitaGorjeta && !!metodo?.permiteTroco && sobra > 0
    const g = !aceitaGorjeta ? 0
      : metodo?.permiteTroco ? (!pergunta ? 0 : l.respostaGorjeta === 'todo' ? sobra : l.respostaGorjeta === 'parte' ? escrita : 0)
        : escrita
    // Métodos sem troco: o cliente paga a conta mais a gorjeta.
    const r = metodo?.permiteTroco ? rTroco : centavos(v + (Number.isFinite(g) ? g : 0))
    const troco = Number.isFinite(r) && Number.isFinite(v) ? centavos(r - v - (Number.isFinite(g) ? g : 0)) : 0
    const cartaoEvento = metodo?.codigo === 'CARTAO_EVENTO'
    const deReserva = metodo?.codigo === SINAL_RESERVA
    const erroLinha =
      !metodo ? 'Escolha o método.'
        : deReserva && !l.reserva ? 'Escolha a reserva do sinal.'
        : cartaoEvento && !l.cartao ? 'Passe o Cartão Evento (ou escreva o número).'
        : cartaoEvento && !l.cartao!.activo ? `O cartão ${l.cartao!.numero} está bloqueado.`
        : !Number.isFinite(v) || v <= 0 ? 'Indique o valor.'
        : deReserva && v > l.reserva!.saldo ? `O sinal desta reserva só tem ${formatarMoeda(l.reserva!.saldo)}.`
        : cartaoEvento && v > l.cartao!.saldo ? `Saldo insuficiente no cartão: ${formatarMoeda(l.cartao!.saldo)}.`
          : !Number.isFinite(r) || r < v ? 'O valor recebido é inferior ao valor a pagar.'
            : metodo.exigeReferencia && !l.referencia.trim() ? `Indique a referência ${metodo.nome}.`
              : pergunta && l.respostaGorjeta === null ? `O troco de ${formatarMoeda(sobra)} é gorjeta? Responda antes de confirmar.`
                : !Number.isFinite(g) || g < 0 ? 'A gorjeta não pode ser negativa.'
                  : pergunta && l.respostaGorjeta === 'parte' && (g <= 0 || g > sobra) ? `Escreva a gorjeta: mais de 0 e até ${formatarMoeda(sobra)}.`
                    : null
    return { ...l, metodo, v, r, g: Number.isFinite(g) ? g : 0, troco, sobra, pergunta, aceitaGorjeta, erroLinha, cartaoEvento, deReserva }
  })
  // Fatura a Crédito: cobre o pedido todo, sozinha, e precisa do cliente (da lista ou criado aqui).
  const aCredito = calculadas.some((l) => l.metodo?.codigo === FATURA_A_CREDITO)
  const erroCredito = !aCredito ? null
    : linhas.length > 1 ? 'A Fatura a Crédito não se junta a outros pagamentos.'
      : pedido.totalPago > 0 ? 'Este pedido já tem pagamentos: pague o resto com outro método.'
        : !clienteCredito ? 'Escolha ou crie o cliente da factura.'
          : null
  const soma = centavos(calculadas.reduce((s, l) => s + (Number.isFinite(l.v) ? l.v : 0), 0))
  const resta = centavos(pedido.emDivida - soma)
  const trocoTotal = centavos(calculadas.reduce((s, l) => s + Math.max(l.troco, 0), 0))
  const gorjetaTotal = centavos(calculadas.reduce((s, l) => s + l.g, 0))
  const recebidoEscrito = calculadas.some((l) => l.recebido !== '' && l.metodo?.permiteTroco)
    ? centavos(calculadas.reduce((s, l) => s + (Number.isFinite(l.r) ? l.r : 0), 0)) : null
  useEffect(() => aoMudarRecebido?.(recebidoEscrito, gorjetaTotal), [recebidoEscrito, gorjetaTotal, aoMudarRecebido])
  const erroLocal = calculadas.find((l) => l.erroLinha)?.erroLinha ?? erroCredito
    ?? (soma > pedido.emDivida ? `A soma (${formatarMoeda(soma)}) excede o saldo em dívida (${formatarMoeda(pedido.emDivida)}).` : null)

  const adicionarLinha = () => {
    const usados = new Set(linhas.map((l) => l.metodoId))
    const proximo = activos.find((m) => !usados.has(m.id)) ?? activos[0]
    setLinhas((ls) => [...ls, { chave: Math.max(...ls.map((l) => l.chave)) + 1, metodoId: proximo?.id ?? null, valor: resta > 0 ? resta.toFixed(2) : '', recebido: '', referencia: '', gorjeta: '', respostaGorjeta: null }])
  }

  const pagar = async () => {
    if (!sessao.dados || erroLocal) return
    setErro(null)
    setAPagar(true)
    try {
      const actualizado = await api.post<Pedido>(
        `/api/pedidos/${pedido.id}/pagamentos/multiplos`,
        {
          sessaoCaixaId: sessao.dados.id,
          linhas: calculadas.map((l) => ({ metodoPagamentoId: l.metodo!.id, valor: l.v, valorRecebido: l.r, referencia: (l.cartaoEvento ? l.cartao?.numero : l.deReserva ? String(l.reserva?.id) : l.referencia.trim()) || null, gorjeta: l.g })),
          reciboNoDispositivo: imprimeNoPda(),
          clienteId: aCredito ? clienteCredito?.id ?? null : null,
        },
        { 'Idempotency-Key': chave },
      )
      // Uma parte paga: na próxima vez faltam menos partes (conta paga, esquece-se).
      if (actualizado.estado !== 'Aberto') guardarPartes(pedido.id, null)
      else if (aDividir && soma === parte) guardarPartes(pedido.id, partes > 1 ? partes - 1 : null)
      aoPagar(actualizado)
    } catch (e) {
      // Erro de rede: a chave mantém-se, para que repetir não duplique os pagamentos.
      setErro(e instanceof ErroApi && e.semLigacao ? `${e.message} Pode tentar de novo sem risco de pagar duas vezes.` : mensagemErro(e))
    } finally {
      setAPagar(false)
    }
  }

  const semCaixa = !terminalId || (!sessao.aCarregar && !sessao.dados)

  return (
    <Modal titulo={`Pagamento · ${pedido.numero}`} aoFechar={aoFechar} largura="max-w-2xl"
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario min-w-40" onClick={() => void pagar()} disabled={aPagar || !podeGravar || !!erroLocal || semCaixa || !sessao.dados}>
          {aPagar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Confirmar {formatarMoeda(soma)}
        </button>
      </>}>
      {sessao.aCarregar ? <Carregando /> : semCaixa ? (
        <Alerta tipo="aviso" titulo="Caixa não aberto">
          {terminalId ? 'Ainda não abriu a sua sessão de caixa neste terminal (cada operador recebe na sua).' : 'Este computador ainda não está associado a um terminal de caixa.'}{' '}
          <Link to="/caixa" className="font-medium underline">Ir para o Caixa</Link>
        </Alerta>
      ) : (
        <div className="space-y-4">
          {sessao.erro && <Alerta tipo="erro">{sessao.erro}</Alerta>}
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          <div className="grid grid-cols-3 gap-2 rounded-lg bg-slate-50 p-3 text-center text-sm">
            <div><p className="text-slate-500">Total</p><p className="font-semibold">{formatarMoeda(pedido.total)}</p></div>
            <div><p className="text-slate-500">Pago</p><p className="font-semibold">{formatarMoeda(pedido.totalPago)}</p></div>
            <div><p className="text-slate-500">Em dívida</p><p className="text-lg font-bold text-primaria-700">{formatarMoeda(pedido.emDivida)}</p></div>
          </div>

          {!aCredito && pedido.emDivida > 0.01 && (
            <div className="flex flex-wrap items-center gap-2 rounded-lg border border-slate-200 p-3 text-sm" aria-label="Dividir em partes iguais">
              <Users className="h-4 w-4 text-slate-500" aria-hidden />
              <span className="font-medium">Dividir em partes iguais</span>
              <div className="flex items-center gap-1">
                <button type="button" className="btn-secundario h-9 w-9 p-0" aria-label="Menos uma parte" disabled={partes <= 1} onClick={() => setPartes((n) => n - 1)}>
                  <Minus className="h-4 w-4" aria-hidden />
                </button>
                <span className="w-8 text-center font-semibold tabular-nums" data-testid="partes">{partes}</span>
                <button type="button" className="btn-secundario h-9 w-9 p-0" aria-label="Mais uma parte" disabled={partes >= 50} onClick={() => setPartes((n) => n + 1)}>
                  <Plus className="h-4 w-4" aria-hidden />
                </button>
              </div>
              <span className="flex-1 text-slate-600" data-testid="valor-parte">
                {partes === 1 ? formatarMoeda(parte) : `${partes} × ${formatarMoeda(parte)}${ultima !== parte ? ` (a última ${formatarMoeda(ultima)})` : ''}`}
              </span>
              <button type="button" className="btn-secundario" onClick={pagarParte}>Pagar uma parte</button>
            </div>
          )}

          <ol className="space-y-3">
            {calculadas.map((l, n) => (
              <li key={l.chave} className="rounded-lg border border-slate-200 p-3" aria-label={`Pagamento ${n + 1}`}>
                <div className="mb-2 flex items-center justify-between">
                  <span className="text-sm font-semibold">{linhas.length > 1 ? `Pagamento ${n + 1}` : 'Método de pagamento'}</span>
                  {linhas.length > 1 && (
                    <button type="button" className="btn-icone h-9 w-9" aria-label={`Retirar pagamento ${n + 1}`} onClick={() => setLinhas((ls) => ls.filter((x) => x.chave !== l.chave))}>
                      <Trash2 className="h-4 w-4 text-red-600" />
                    </button>
                  )}
                </div>
                <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                  {activos.map((m) => (
                    <button key={m.id} type="button"
                      onClick={() => alterar(l.chave, { metodoId: m.id, recebido: '', referencia: '', cartao: null, gorjeta: '', respostaGorjeta: null, ...escolhaReserva(m, l.valor), ...(m.codigo === FATURA_A_CREDITO ? { valor: pedido.emDivida.toFixed(2) } : {}) })}
                      className={`${l.metodoId === m.id ? 'btn-primario' : 'btn-secundario'} min-h-12`} aria-pressed={l.metodoId === m.id}>
                      {m.nome}
                    </button>
                  ))}
                </div>
                <div className="mt-3 grid gap-3 sm:grid-cols-2">
                  <div>
                    <label htmlFor={`valor${l.chave}`} className="rotulo">Valor (MT)</label>
                    <input id={`valor${l.chave}`} type="number" inputMode="decimal" min={0} step="0.01" className="campo text-lg" value={l.valor}
                      disabled={l.metodo?.codigo === FATURA_A_CREDITO} onChange={(e) => alterar(l.chave, { valor: e.target.value })} />
                  </div>
                  {l.metodo?.permiteTroco && (
                    <div>
                      <label htmlFor={`recebido${l.chave}`} className="rotulo">Valor recebido (MT)</label>
                      <input id={`recebido${l.chave}`} type="number" inputMode="decimal" min={0} step="0.01" className="campo text-lg" value={l.recebido}
                        onChange={(e) => alterar(l.chave, { recebido: e.target.value })} placeholder={l.valor} />
                      <div className="mt-2 flex flex-wrap gap-1">
                        {[100, 200, 500, 1000, 2000].filter((x) => x >= l.v).slice(0, 4).map((x) => (
                          <button key={x} type="button" className="btn-secundario min-h-9 px-3 text-xs" onClick={() => alterar(l.chave, { recebido: String(x) })}>{x}</button>
                        ))}
                      </div>
                    </div>
                  )}
                  {l.cartaoEvento && (
                    <LerCartao cartao={l.cartao ?? null} aoLer={(c) => alterar(l.chave, { cartao: c, valor: c ? Math.min(Number(l.valor) || 0, c.saldo).toFixed(2) : l.valor })} />
                  )}
                  {l.deReserva && (
                    <div>
                      <label htmlFor={`reserva${l.chave}`} className="rotulo">Reserva</label>
                      <select id={`reserva${l.chave}`} className="campo" value={l.reserva?.id ?? ''} onChange={(e) => {
                        const r = sinais?.find((x) => x.id === Number(e.target.value)) ?? null
                        alterar(l.chave, { reserva: r, valor: r ? Math.min(pedido.emDivida, r.saldo).toFixed(2) : l.valor })
                      }}>
                        <option value="">Escolha a reserva</option>
                        {sinais?.map((x) => (
                          <option key={x.id} value={x.id}>{`${x.nomeCliente}${x.evento ? ` (${x.evento})` : ''} · ${formatarDataHora(x.inicioUtc)} · ${formatarMoeda(x.saldo)}`}</option>
                        ))}
                      </select>
                      <p className="mt-1 text-xs text-slate-500">O sinal já entrou no caixa quando foi recebido: aqui só se desconta na conta.</p>
                    </div>
                  )}
                  {l.metodo?.exigeReferencia && !l.cartaoEvento && !l.deReserva && (
                    <div>
                      <label htmlFor={`referencia${l.chave}`} className="rotulo">Referência da transacção</label>
                      <input id={`referencia${l.chave}`} className="campo" maxLength={100} value={l.referencia} onChange={(e) => alterar(l.chave, { referencia: e.target.value })} />
                    </div>
                  )}
                  {l.aceitaGorjeta && !l.metodo?.permiteTroco && (
                    <div>
                      <label htmlFor={`gorjeta${l.chave}`} className="rotulo">Gorjeta (MT, opcional)</label>
                      <input id={`gorjeta${l.chave}`} type="number" inputMode="decimal" min={0} step="0.01" className="campo" value={l.gorjeta} placeholder="0,00"
                        onChange={(e) => alterar(l.chave, { gorjeta: e.target.value })} />
                      {l.g > 0 && <p className="mt-1 text-sm font-medium">A cobrar: {formatarMoeda(l.r)} (conta {formatarMoeda(l.v)} + gorjeta {formatarMoeda(l.g)})</p>}
                    </div>
                  )}
                </div>
                {l.pergunta && (
                  <div className="mt-3 rounded-lg border border-amber-300 bg-amber-50 p-3" role="group" aria-label={`Gorjeta do pagamento ${n + 1}`}>
                    <p className="text-sm font-semibold">O troco de {formatarMoeda(l.sobra)} é gorjeta?</p>
                    <div className="mt-2 grid grid-cols-3 gap-2">
                      {([['nao', 'Não'], ['todo', 'Sim, todo'], ['parte', 'Só uma parte']] as const).map(([valor, texto]) => (
                        <button key={valor} type="button" className={`${l.respostaGorjeta === valor ? 'btn-primario' : 'btn-secundario'} min-h-11`} aria-pressed={l.respostaGorjeta === valor}
                          onClick={() => alterar(l.chave, { respostaGorjeta: valor, gorjeta: valor === 'parte' ? l.gorjeta : '' })}>
                          {texto}
                        </button>
                      ))}
                    </div>
                    {l.respostaGorjeta === 'parte' && (
                      <div className="mt-2">
                        <label htmlFor={`gorjetaParte${l.chave}`} className="rotulo">Valor da gorjeta (MT)</label>
                        <input id={`gorjetaParte${l.chave}`} type="number" inputMode="decimal" min={0} max={l.sobra} step="0.01" className="campo text-lg" autoFocus
                          value={l.gorjeta} onChange={(e) => alterar(l.chave, { gorjeta: e.target.value })} />
                      </div>
                    )}
                  </div>
                )}
                {l.g > 0 && l.metodo?.permiteTroco && !l.erroLinha && <p className="mt-2 text-sm font-medium text-primaria-700">Gorjeta: {formatarMoeda(l.g)}</p>}
                {l.troco > 0 && !l.erroLinha && <p className="mt-2 text-sm font-medium text-green-800">{l.g > 0 ? 'Devolver ao cliente' : 'Troco'}: {formatarMoeda(l.troco)}</p>}
                {l.erroLinha && linhas.length > 1 && <p className="mt-2 text-sm text-amber-700">{l.erroLinha}</p>}
              </li>
            ))}
          </ol>

          {aCredito && (
            <div className="rounded-lg border border-slate-200 p-3">
              <SeletorCliente valor={clienteCredito} aoMudar={setClienteCredito} rotulo="Cliente da factura" permiteCriar />
              <p className="mt-2 text-xs text-slate-500">Gera uma factura a crédito, em dívida na conta corrente do cliente. Não entra dinheiro no caixa.</p>
            </div>
          )}

          <button type="button" className="btn-secundario w-full" onClick={adicionarLinha} disabled={aCredito || linhas.length >= MAXIMO_LINHAS || activos.length === 0}>
            <Plus className="h-4 w-4" aria-hidden /> Juntar outro método de pagamento
          </button>

          <div className={`grid ${gorjetaTotal > 0 ? 'grid-cols-4' : 'grid-cols-3'} gap-2 rounded-lg bg-slate-50 p-3 text-center text-sm`}>
            <div><p className="text-slate-500">A pagar agora</p><p className="font-semibold">{formatarMoeda(soma)}</p></div>
            <div><p className="text-slate-500">Fica em dívida</p><p className={`font-semibold ${resta > 0 ? 'text-amber-700' : ''}`}>{formatarMoeda(Math.max(resta, 0))}</p></div>
            {gorjetaTotal > 0 && <div><p className="text-slate-500">Gorjeta</p><p className="font-semibold text-primaria-700">{formatarMoeda(gorjetaTotal)}</p></div>}
            <div><p className="text-slate-500">Troco</p><p className="text-lg font-bold text-green-700">{formatarMoeda(trocoTotal)}</p></div>
          </div>
          {erroLocal && <p className="text-sm text-amber-700">{erroLocal}</p>}
          <p className="text-xs text-slate-500">Para dividir a conta, pague só uma parte (ou use «Dividir em partes iguais»); o resto pode ser pago depois. Para separar produtos: «Separar a conta» no menu da conta.</p>
          {sessao.dados && <p className="text-xs text-slate-500">Sessão de caixa n.º {sessao.dados.id} · {sessao.dados.terminal}</p>}
        </div>
      )}
    </Modal>
  )
}

/** Leitura do Cartão Evento (magnético, código de barras, QR code ou chip NFC): mostra o saldo antes de confirmar. */
function LerCartao({ cartao, aoLer }: { cartao: CartaoEvento | null; aoLer: (c: CartaoEvento | null) => void }) {
  const [lido, setLido] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aLer, setALer] = useState(false)
  // Na app do PDA, tocar no campo abre a câmara para ler o QR code ou o código de barras do cartão.
  const camara = temCamara()
  const ler = async (texto = lido) => {
    if (!texto.trim()) return
    setALer(true)
    setErro(null)
    try {
      aoLer(await api.get<CartaoEvento>(`/api/cartoes/consulta?numero=${encodeURIComponent(texto)}`))
      setLido('')
    } catch (e) {
      setErro(mensagemErro(e))
      aoLer(null)
    } finally {
      setALer(false)
    }
  }
  const abrirCamara = async () => {
    const texto = await lerComCamara()
    setLido(texto)
    void ler(texto)
  }
  return (
    <div>
      <label htmlFor="lerCartao" className="rotulo">Cartão Evento</label>
      <div className="flex gap-2">
        <input id="lerCartao" className="campo" autoFocus={!camara} autoComplete="off" value={lido}
          placeholder={camara ? 'Toque para ler com a câmara' : 'Passe o cartão ou leia o código e Enter'} inputMode={camara ? 'none' : undefined}
          onClick={camara ? () => void abrirCamara() : undefined}
          onChange={(e) => setLido(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); void ler() } }} onBlur={() => void ler()} />
        <LeituraCartaoTelemovel aoLer={(texto) => { setLido(texto); void ler(texto) }} />
      </div>
      {aLer && <p className="mt-1 text-xs text-slate-500">A ler…</p>}
      {erro && <p className="mt-1 text-xs text-red-700">{erro}</p>}
      {cartao && (
        <p className="mt-1 text-sm">
          <strong className="tabular-nums">{cartao.numero}</strong>
          {cartao.clienteNome ? <> · cliente <strong>{cartao.clienteNome}</strong></> : cartao.titular && ` · ${cartao.titular}`} · saldo <strong className="text-primaria-700">{formatarMoeda(cartao.saldo)}</strong>
        </p>
      )}
      {cartao?.clienteNome && <p className="text-xs text-slate-500">Se o pedido não tiver cliente, fica com este (VD com o nome e pontos de fidelização).</p>}
    </div>
  )
}
