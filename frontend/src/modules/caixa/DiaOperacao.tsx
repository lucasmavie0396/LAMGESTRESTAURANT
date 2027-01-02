import { useEffect, useState } from 'react'
import { Ban, CalendarCheck, CalendarX, Loader2, Lock, Printer } from 'lucide-react'
import { api, ErroApi, query } from '../../api/cliente'
import { DialogoImprimir } from '../../components/DialogoImprimir'
import { Alerta, Carregando, Confirmacao, Etiqueta, Modal, Paginacao, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useSessao } from '../../contexts/SessaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { CaixaEmAtraso, DiaOperacao, EstadoDiaOperacao, Pagina, ResumoDia, SessaoCaixa, TipoMovimentoCaixa } from '../../types/api'
import { dataCurta, horaLocal } from '../../utils/datas'
import { formatarDataHora, formatarMoeda } from '../../utils/formatar'
import { P } from '../../utils/permissoes'
import { imprimirFechoAutomatico } from '../../utils/fechoAutomatico'
import { avisosAbrirDia } from '../../utils/relogio'
import { ExportarLista } from '../../components/ExportarLista'
import { montarLista, obterTodasPaginas } from '../../utils/exportarLista'
import { COLUNAS_DIAS } from '../../utils/colunasListas'
import { nomeComDatas, SEM_DATAS, textoDatas } from './datasFiltro'
import { FecharCaixaModal } from './FecharCaixaModal'
import { FiltroDatas } from './FiltroDatas'
import { todasConfirmadas } from './mesasConfirmadas'
import { ConfirmarMesas, TabelaContas } from './MesasTransitar'

const NOMES_MOVIMENTO: Record<TipoMovimentoCaixa, string> = {
  Entrada: 'Entradas (recargas, recebimentos, reforços)',
  Saida: 'Saídas',
  Despesa: 'Despesas pagas pelo caixa',
  Reembolso: 'Reembolsos (estornos)',
}

const pct = (parte: number, total: number) => (total === 0 ? '—' : `${((parte * 100) / total).toFixed(1).replace('.', ',')}`)
const comSinal = (v: number) => (v > 0 ? '+' : '') + formatarMoeda(v)
const corDiferenca = (v: number | null) => (v ? (v > 0 ? 'text-green-700' : 'text-red-700') : '')

/** Fecho do dia (ou ponto de situação) em imprimir: talão 80/58 mm ou A4. */
export function BotaoImprimirDia({ diaId, texto = 'Imprimir' }: { diaId: number; texto?: string }) {
  const [aberto, setAberto] = useState(false)
  return (
    <>
      <button type="button" className="btn-secundario" onClick={() => setAberto(true)}>
        <Printer className="h-4 w-4" aria-hidden /> {texto}
      </button>
      {aberto && <DialogoImprimir tipos={['FechoDia']} diaId={diaId} aoFechar={() => setAberto(false)} />}
    </>
  )
}

/**
 * Barra do dia de operação no topo do menu Caixa: estado do dia e botões «Abrir Dia» / «Fechar Dia» (permissão caixa.dia).
 * `aoMudar` recarrega o estado (o caixa deste terminal depende do dia aberto); `aoFecharCaixa`: um caixa foi fechado em «Fechar Dia».
 */
export function PainelDia({ estado, aoMudar, aoFecharCaixa }: { estado: EstadoDiaOperacao; aoMudar: () => void; aoFecharCaixa?: () => void }) {
  const { tem } = useSessao()
  const { podeGravar } = useLigacao()
  const [dialogo, setDialogo] = useState<'abrir' | 'fechar' | 'anular' | null>(null)
  const [fechado, setFechado] = useState<ResumoDia | null>(null)
  const gere = tem(P.caixaDia)
  const dia = estado.aberto
  const [emAtraso, setEmAtraso] = useState<CaixaEmAtraso | null>(null)

  return (
    <>
    {(estado.caixasEmAtraso ?? []).map((c) => (
      <Alerta key={c.sessaoId} tipo="aviso" titulo={`Caixa aberto desde ${dataCurta(c.data)}`}>
        <div className="flex flex-wrap items-center gap-3">
          <span className="min-w-0 flex-1">
            O caixa do posto {c.terminal}, aberto por {c.abertaPor} em {formatarDataHora(c.abertaEmUtc)}, nunca foi fechado.{' '}
            {c.dataOcupada
              ? `Já existe o dia ${dataCurta(c.data)}: feche este caixa normalmente (Fechar caixa).`
              : gere ? `Feche-o com o dia ${dataCurta(c.data)}: o fecho do dia fica com essa data.` : 'Peça ao gerente para fechar esse dia.'}
          </span>
          {gere && !c.dataOcupada && (
            <button type="button" className="btn-perigo" onClick={() => setEmAtraso(c)} disabled={!podeGravar}>
              <CalendarX className="h-4 w-4" aria-hidden /> Fechar o dia {dataCurta(c.data)}
            </button>
          )}
        </div>
      </Alerta>
    ))}
    {emAtraso && (
      <FecharDiaEmAtrasoModal caixa={emAtraso} aoFechar={() => { setEmAtraso(null); aoMudar() }}
        aoFecharDia={(r) => { setEmAtraso(null); setFechado(r); aoMudar() }} />
    )}
    <div className={`cartao flex flex-wrap items-center gap-3 p-4 print:hidden ${dia ? 'border-l-4 border-l-green-600' : 'border-l-4 border-l-amber-500'}`}>
      {dia ? <CalendarCheck className="h-6 w-6 text-green-700" aria-hidden /> : <CalendarX className="h-6 w-6 text-amber-600" aria-hidden />}
      <div className="min-w-0 flex-1">
        <p className="font-semibold" data-testid="estado-dia">
          {dia ? `Dia ${dataCurta(dia.data)} aberto` : 'Dia não aberto'}
        </p>
        <p className="text-sm text-slate-600">
          {dia
            ? `Aberto por ${dia.abertoPor} às ${horaLocal(dia.abertoEmUtc)} · ${dia.caixas} caixa(s), ${dia.caixasAbertos} aberto(s)`
            : estado.exigir
              ? 'Os caixas só abrem depois de «Abrir Dia».'
              : 'Os caixas abrem sem dia (Configurações → Documentos e POS).'}
          {estado.ultimoFechado && ` · Último fecho: ${dataCurta(estado.ultimoFechado.data)} (${estado.ultimoFechado.numero})`}
        </p>
      </div>
      {estado.ultimoFechado && !dia && tem(P.caixaDia) && <BotaoImprimirDia diaId={estado.ultimoFechado.id} texto="Imprimir último fecho" />}
      {gere && !dia && (
        <button type="button" className="btn-primario" onClick={() => setDialogo('abrir')} disabled={!podeGravar}>
          <CalendarCheck className="h-4 w-4" aria-hidden /> Abrir Dia
        </button>
      )}
      {gere && dia && (
        <button type="button" className="btn-perigo" onClick={() => setDialogo('fechar')} disabled={!podeGravar}>
          <CalendarX className="h-4 w-4" aria-hidden /> Fechar Dia
        </button>
      )}
      {gere && dia && dia.caixas === 0 && tem(P.caixaDiaAnular) && (
        <button type="button" className="btn-secundario" onClick={() => setDialogo('anular')} disabled={!podeGravar}>
          <Ban className="h-4 w-4" aria-hidden /> Anular dia
        </button>
      )}
      {dialogo === 'abrir' && <AbrirDiaModal hoje={estado.hoje} agoraUtc={estado.agoraUtc} fimDiaComercial={estado.fimDiaComercial ?? 0} ultimoDia={estado.ultimoFechado?.data ?? null}
        aoFechar={() => setDialogo(null)} aoAbrir={() => { setDialogo(null); aoMudar() }} />}
      {dialogo === 'anular' && dia && <AnularDiaModal dia={dia} aoFechar={() => setDialogo(null)} aoAnular={() => { setDialogo(null); aoMudar() }} />}
      {dialogo === 'fechar' && dia && (
        <FecharDiaModal dia={dia} aoFechar={() => { setDialogo(null); aoMudar() }} aoFecharCaixa={() => { aoFecharCaixa?.(); aoMudar() }}
          aoFecharDia={(r) => { setDialogo(null); setFechado(r); aoMudar() }} />
      )}
      {fechado && (
        <Modal titulo={`Fecho do dia ${dataCurta(fechado.data)} · ${fechado.numero}`} aoFechar={() => setFechado(null)} largura="max-w-5xl"
          rodape={<><BotaoImprimirDia diaId={fechado.diaId} />
            <button type="button" className="btn-primario" onClick={() => setFechado(null)}>Fechar</button></>}>
          <ResumoDiaVista resumo={fechado} />
        </Modal>
      )}
    </div>
    </>
  )
}

/**
 * «Fechar o dia em atraso»: conta o caixa esquecido (fecho cego, como no fecho normal) e fecha-o com o dia da data em que foi
 * aberto; o servidor cria esse dia já fechado, com número e resumo, e regista que foi fechado em atraso.
 */
function FecharDiaEmAtrasoModal({ caixa, aoFechar, aoFecharDia }: { caixa: CaixaEmAtraso; aoFechar: () => void; aoFecharDia: (r: ResumoDia) => void }) {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const sessao = useDados(() => api.get<SessaoCaixa>(`/api/caixa/sessoes/${caixa.sessaoId}`), [caixa.sessaoId])
  const linhas = sessao.dados?.porMetodo.filter((m) => m.contar) ?? []
  const mesas = caixa.mesas ?? []
  const [contagens, setContagens] = useState<Record<number, string>>({})
  const [confirmadas, setConfirmadas] = useState<number[]>([])
  const [observacoes, setObservacoes] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [confirmar, setConfirmar] = useState(false)
  const [aFechar, setAFechar] = useState(false)
  const valor = (id: number) => (contagens[id] === undefined || contagens[id] === '' ? null : Number(contagens[id]))

  const pedirConfirmacao = () => {
    const emFalta = linhas.filter((l) => valor(l.metodoPagamentoId) === null)
    if (emFalta.length > 0) return setErro(`Indique o valor contado em: ${emFalta.map((l) => l.metodo).join(', ')}.`)
    if (linhas.some((l) => { const v = valor(l.metodoPagamentoId); return v !== null && (!Number.isFinite(v) || v < 0) })) return setErro('Há valores contados inválidos.')
    setErro(null)
    setConfirmar(true)
  }

  const fechar = async () => {
    if (!sessao.dados) return
    setAFechar(true)
    try {
      const r = await api.post<ResumoDia>('/api/caixa/dias/atraso', {
        sessaoId: caixa.sessaoId,
        contagens: linhas.map((l) => ({ metodoPagamentoId: l.metodoPagamentoId, valorContado: valor(l.metodoPagamentoId) ?? 0 })),
        observacoes: observacoes.trim() || null,
        rowVersion: sessao.dados.rowVersion,
        mesasConfirmadas: confirmadas,
      })
      avisos.sucesso(`Dia ${dataCurta(r.data)} fechado (${r.numero}).`)
      void imprimirFechoAutomatico({ diaId: r.diaId }, avisos, 80)
      aoFecharDia(r)
    } catch (e) {
      setConfirmar(false)
      setErro(mensagemErro(e))
    } finally {
      setAFechar(false)
    }
  }

  return (
    <>
      <Modal titulo={`Fechar o dia ${dataCurta(caixa.data)}`} aoFechar={aoFechar} largura="max-w-2xl"
        rodape={<>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-perigo" onClick={pedirConfirmacao} disabled={!podeGravar || !sessao.dados || !todasConfirmadas(mesas, confirmadas)}>Fechar o dia {dataCurta(caixa.data)}</button>
        </>}>
        <div className="space-y-4">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          <p className="text-sm text-slate-600">
            O caixa do posto {caixa.terminal} está aberto desde {formatarDataHora(caixa.abertaEmUtc)}. Conte o dinheiro e os comprovativos de cada
            método: o caixa fecha e o fecho do dia fica com a data {dataCurta(caixa.data)}, com tudo o que este caixa recebeu até agora.
            Fica registado que o dia foi fechado em atraso, por quem e quando.
          </p>
          {sessao.erro && <Alerta tipo="erro">{sessao.erro}</Alerta>}
          {sessao.aCarregar && <Carregando />}
          {sessao.dados && (
            <table className="w-full text-sm">
              <thead className="text-left text-slate-600">
                <tr><th scope="col" className="py-2">Método</th><th scope="col" className="py-2 text-right">Valor contado</th></tr>
              </thead>
              <tbody className="tabular-nums">
                {linhas.map((l) => (
                  <tr key={l.metodoPagamentoId} className="border-t border-slate-100">
                    <td className="py-2 font-medium">{l.metodo}</td>
                    <td className="py-2 pl-4">
                      <input type="number" inputMode="decimal" min={0} step="0.01" className="campo text-right" aria-label={`Valor contado em ${l.metodo}`}
                        value={contagens[l.metodoPagamentoId] ?? ''} onChange={(e) => setContagens((c) => ({ ...c, [l.metodoPagamentoId]: e.target.value }))} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {mesas.length > 0 && (
            <div className="space-y-2">
              <TabelaContas contas={mesas} />
              <ConfirmarMesas mesas={mesas} confirmadas={confirmadas} aoMudar={setConfirmadas} />
            </div>
          )}
          <div>
            <label htmlFor="obsAtraso" className="rotulo">Observações (ex.: porque ficou aberto)</label>
            <textarea id="obsAtraso" rows={2} className="campo py-2" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
          </div>
        </div>
      </Modal>
      {confirmar && (
        <Confirmacao titulo={`Confirmar o fecho do dia ${dataCurta(caixa.data)}`}
          mensagem={<>O caixa fecha com os valores contados (<strong>{linhas.map((l) => `${l.metodo} ${formatarMoeda(valor(l.metodoPagamentoId) ?? 0)}`).join(' · ')}</strong>)
            e o dia {dataCurta(caixa.data)} fica fechado. Não pode ser desfeito.</>}
          textoConfirmar="Confirmar fecho" perigo aProcessar={aFechar} aoCancelar={() => setConfirmar(false)} aoConfirmar={() => void fechar()} />
      )}
    </>
  )
}

/**
 * Anular um dia aberto por engano (ex.: com a data do servidor adiantada), só sem caixas: fica registado como anulado e deixa de
 * impedir as datas seguintes.
 */
function AnularDiaModal({ dia, aoFechar, aoAnular }: { dia: DiaOperacao; aoFechar: () => void; aoAnular: () => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [motivo, setMotivo] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aAnular, setAAnular] = useState(false)

  const anular = async () => {
    setAAnular(true)
    setErro(null)
    try {
      await api.post(`/api/caixa/dias/${dia.id}/anular`, { motivo, rowVersion: dia.rowVersion })
      avisos.sucesso(`Dia ${dataCurta(dia.data)} anulado. Pode abrir o dia com a data certa.`)
      aoAnular()
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAAnular(false)
    }
  }

  return (
    <Modal titulo={`Anular o dia ${dataCurta(dia.data)}`} aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-perigo" onClick={() => void anular()} disabled={aAnular || !podeGravar || motivo.trim().length < 3}>
          {aAnular && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Anular dia
        </button>
      </>}>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <p className="text-sm text-slate-600">
          Use quando o dia foi aberto com a data errada (por exemplo, com o relógio do servidor adiantado). Só é possível enquanto o dia não
          tiver nenhum caixa. O dia fica registado como anulado, com o motivo, e a data volta a poder ser aberta. Acerte primeiro a data do servidor.
        </p>
        <div>
          <label htmlFor="motivoAnularDia" className="rotulo">Motivo</label>
          <input id="motivoAnularDia" className="campo" maxLength={500} value={motivo} onChange={(e) => setMotivo(e.target.value)}
            placeholder="ex.: aberto com o relógio do servidor adiantado" />
        </div>
      </div>
    </Modal>
  )
}

function AbrirDiaModal({ hoje, agoraUtc, fimDiaComercial, ultimoDia, aoFechar, aoAbrir }: {
  hoje: string; agoraUtc: string; fimDiaComercial: number; ultimoDia: string | null; aoFechar: () => void; aoAbrir: () => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [data, setData] = useState(hoje)
  const [observacoes, setObservacoes] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aAbrir, setAAbrir] = useState(false)
  const [confirmado, setConfirmado] = useState(false)
  // A hora do servidor avança enquanto a janela está aberta: compara-se com a hora a que o estado foi lido.
  const [lidoEm] = useState(() => Date.now())
  const avisosData = data ? avisosAbrirDia({ data, agoraServidorUtc: agoraUtc, ultimoDia, agora: new Date(lidoEm), fimDiaComercial }) : []
  const precisaConfirmar = avisosData.length > 0

  const abrir = async () => {
    setAAbrir(true)
    setErro(null)
    try {
      await api.post<DiaOperacao>('/api/caixa/dias', { data, observacoes: observacoes || null })
      avisos.sucesso(`Dia ${dataCurta(data)} aberto. Os caixas já podem abrir.`)
      aoAbrir()
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAAbrir(false)
    }
  }

  return (
    <Modal titulo="Abrir Dia" aoFechar={aoFechar}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
        <button type="button" className="btn-primario" onClick={() => void abrir()} disabled={aAbrir || !podeGravar || !data || (precisaConfirmar && !confirmado)}>
          {aAbrir && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Abrir Dia
        </button>
      </>}>
      <div className="space-y-4">
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        {data && <p className="text-center text-2xl font-bold" data-testid="data-a-abrir">{dataCurta(data)}</p>}
        {precisaConfirmar && (
          <Alerta tipo="aviso" titulo="Confirme a data antes de abrir">
            <ul className="list-disc space-y-1 pl-5">{avisosData.map((a) => <li key={a}>{a}</li>)}</ul>
            <p className="mt-2">Abrir um dia com a data errada deixa as vendas com essa data e pode impedir a abertura dos dias seguintes.</p>
            <label className="mt-2 flex items-center gap-2 font-medium">
              <input type="checkbox" checked={confirmado} onChange={(e) => setConfirmado(e.target.checked)} /> Confirmo que a data está certa
            </label>
          </Alerta>
        )}
        <p className="text-sm text-slate-600">
          O dia de operação junta todos os caixas abertos até ao «Fechar Dia», mesmo depois da meia-noite. Cada data só se abre uma vez.
        </p>
        <div>
          <label htmlFor="dataDia" className="rotulo">Data de operação</label>
          <input id="dataDia" type="date" className="campo" value={data} max={hoje} onChange={(e) => setData(e.target.value)} />
        </div>
        <div>
          <label htmlFor="obsDia" className="rotulo">Observações (opcional)</label>
          <input id="obsDia" className="campo" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
        </div>
      </div>
    </Modal>
  )
}

/**
 * «Fechar Dia»: com mesas por receber fica bloqueado, a não ser que a configuração as deixe passar para o dia seguinte (e então quem fecha
 * tem de o confirmar). Sem contas a impedir, os caixas ainda abertos contam-se e fecham-se aqui, um a um, e só
 * depois se confirma o fecho do dia. O servidor volta a verificar tudo ao confirmar.
 */
function FecharDiaModal({ dia, aoFechar, aoFecharCaixa, aoFecharDia }: {
  dia: DiaOperacao; aoFechar: () => void; aoFecharCaixa: () => void; aoFecharDia: (r: ResumoDia) => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const resumo = useDados(() => api.get<ResumoDia>(`/api/caixa/dias/${dia.id}/resumo`), [dia.id])
  const [observacoes, setObservacoes] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [confirmar, setConfirmar] = useState(false)
  const [aFechar, setAFechar] = useState(false)
  const [sessao, setSessao] = useState<SessaoCaixa | null>(null)
  const [aAbrir, setAAbrir] = useState<number | null>(null)
  const pendencias = resumo.dados?.pendencias ?? []
  const contas = resumo.dados?.pedidosAbertos?.filter((p) => p.impede) ?? []
  const mesas = resumo.dados?.pedidosAbertos?.filter((p) => p.confirmar) ?? []
  const [confirmadas, setConfirmadas] = useState<number[]>([])
  const abertos = resumo.dados?.caixas.filter((c) => c.aberta) ?? []

  // Enquanto houver mesas ou caixas por fechar, acompanha o que os outros postos vão recebendo e fechando.
  const { recarregar } = resumo
  const porResolver = pendencias.length > 0 || mesas.length > 0
  useEffect(() => {
    if (!porResolver) return
    const relogio = setInterval(() => void recarregar(), 15_000)
    return () => clearInterval(relogio)
  }, [porResolver, recarregar])

  const contar = async (id: number) => {
    setErro(null)
    setAAbrir(id)
    try {
      setSessao(await api.get<SessaoCaixa>(`/api/caixa/sessoes/${id}`))
    } catch (e) {
      setErro(mensagemErro(e))
      void recarregar()
    } finally {
      setAAbrir(null)
    }
  }

  const fechar = async () => {
    setAFechar(true)
    try {
      const r = await api.post<ResumoDia>(`/api/caixa/dias/${dia.id}/fechar`, { observacoes: observacoes || null, rowVersion: dia.rowVersion, mesasConfirmadas: confirmadas })
      avisos.sucesso(`Dia ${dataCurta(r.data)} fechado (${r.numero}).`)
      void imprimirFechoAutomatico({ diaId: r.diaId }, avisos, 210)
      aoFecharDia(r)
    } catch (e) {
      setConfirmar(false)
      setErro(e instanceof ErroApi && e.estado === 409 ? `${e.message} Feche esta janela e volte a tentar.` : mensagemErro(e))
      void recarregar() // ex.: abriram uma mesa entretanto
    } finally {
      setAFechar(false)
    }
  }

  if (sessao)
    return (
      <FecharCaixaModal sessao={sessao} titulo={`Fechar caixa · ${sessao.terminal} (${sessao.abertaPor})`}
        aoFechar={() => { setSessao(null); void recarregar() }}
        aoFecharSessao={() => { setSessao(null); void recarregar(); aoFecharCaixa() }} />
    )

  return (
    <>
      <Modal titulo={`Fechar Dia ${dataCurta(dia.data)}`} aoFechar={aoFechar} largura="max-w-5xl"
        rodape={<>
          <BotaoImprimirDia diaId={dia.id} texto="Imprimir ponto de situação" />
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-perigo" onClick={() => setConfirmar(true)} disabled={!podeGravar || !resumo.dados || pendencias.length > 0 || !todasConfirmadas(mesas, confirmadas)}>
            Fechar Dia
          </button>
        </>}>
        <div className="space-y-4">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          {resumo.erro && <Alerta tipo="erro">{resumo.erro}</Alerta>}
          {!resumo.dados && !resumo.erro && <Carregando />}
          {contas.length > 0 && (
            <Alerta tipo="aviso" titulo="Ainda não pode fechar o dia">
              Receba primeiro as contas em aberto: {contas.map((c) => c.local).join(', ')}.
            </Alerta>
          )}
          {abertos.length > 0 && (
            <div className="space-y-2">
              <Alerta tipo="aviso" titulo="Caixas ainda abertos">
                {contas.length > 0 ? 'Os caixas fecham-se aqui depois de recebidas as contas em aberto.' : 'Conte e feche cada caixa aqui. Depois pode fechar o dia.'}
              </Alerta>
              <table className="w-full text-sm" aria-label="Caixas ainda abertos">
                <thead className="bg-slate-50 text-left text-slate-600">
                  <tr><th className="px-3 py-1.5">Caixa</th><th className="px-3 py-1.5">Aberto por</th><th className="px-3 py-1.5">Desde</th><th className="px-3 py-1.5"><span className="sr-only">Acções</span></th></tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {abertos.map((c) => (
                    <tr key={c.sessaoId}>
                      <td className="px-3 py-1.5 font-medium">{c.terminal}</td><td className="px-3 py-1.5">{c.operador}</td>
                      <td className="px-3 py-1.5 tabular-nums">{formatarDataHora(c.abertaEmUtc)}</td>
                      <td className="px-3 py-1.5 text-right">
                        {c.podeFechar ? (
                          <button type="button" className="btn-secundario" disabled={!podeGravar || contas.length > 0 || aAbrir !== null} onClick={() => void contar(c.sessaoId)}>
                            {aAbrir === c.sessaoId ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Lock className="h-4 w-4" aria-hidden />} Fechar este caixa
                          </button>
                        ) : <span className="text-slate-600">Tem de ser fechado por {c.operador} ou pelo gerente</span>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {resumo.dados && resumo.dados.controlo.pedidosEmAberto > 0 && (
            <div className="space-y-2">
              {contas.length === 0 && (
                <Alerta tipo="aviso">Há {resumo.dados.controlo.pedidosEmAberto} conta(s) em aberto. Se fechar o dia, transitam para o dia seguinte e saem listadas no fecho.</Alerta>
              )}
              {(resumo.dados.pedidosAbertos?.length ?? 0) > 0 && <TabelaContas contas={resumo.dados.pedidosAbertos!} />}
              {contas.length === 0 && mesas.length > 0 && <ConfirmarMesas mesas={mesas} confirmadas={confirmadas} aoMudar={setConfirmadas} />}
            </div>
          )}
          {resumo.dados && <ResumoDiaVista resumo={resumo.dados} />}
          <div>
            <label htmlFor="obsFechoDia" className="rotulo">Observações do fecho (opcional)</label>
            <textarea id="obsFechoDia" rows={2} className="campo py-2" maxLength={1000} value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
          </div>
        </div>
      </Modal>
      {confirmar && resumo.dados && (
        <Confirmacao
          titulo="Confirmar fecho do dia"
          mensagem={<>
            O dia {dataCurta(dia.data)} será fechado com vendas líquidas de <strong>{formatarMoeda(resumo.dados.vendasLiquidas)}</strong> em{' '}
            {resumo.dados.caixas.length} caixa(s). O resumo fica gravado e não pode ser alterado; os caixas só voltam a abrir no próximo «Abrir Dia».
          </>}
          textoConfirmar="Confirmar fecho do dia"
          perigo
          aProcessar={aFechar}
          aoCancelar={() => setConfirmar(false)}
          aoConfirmar={() => void fechar()}
        />
      )}
    </>
  )
}

/** Resumo do dia no ecrã: indicadores, caixas, meios de pagamento, movimentos, controlo e produtos por categoria. */
export function ResumoDiaVista({ resumo: r }: { resumo: ResumoDia }) {
  const totalMetodos = r.metodos.reduce((s, m) => s + m.total, 0)
  const totalProdutos = r.categorias.reduce((s, c) => s + c.total, 0)
  const indicadores: [string, string, string?][] = [
    ['Vendas brutas', formatarMoeda(r.vendasBrutas)],
    ['Descontos', formatarMoeda(-r.descontos), r.descontos ? 'text-red-700' : ''],
    ['Vendas líquidas', formatarMoeda(r.vendasLiquidas)],
    ['Ticket médio', formatarMoeda(r.ticketMedio)],
    ['IVA incluído', formatarMoeda(r.impostos)],
    ['Total entrado', formatarMoeda(r.totalEntrado), 'text-green-700'],
    ...(r.gorjetas ? [['Gorjetas', formatarMoeda(r.gorjetas)] as [string, string]] : []),
    ['Total saído', formatarMoeda(r.totalSaido), r.totalSaido ? 'text-red-700' : ''],
    ['Diferença de caixa', r.diferenca === null ? '—' : comSinal(r.diferenca), corDiferenca(r.diferenca)],
  ]
  const th = 'px-2 py-2 font-medium'
  const td = 'px-2 py-1.5'
  const n = 'text-right tabular-nums'

  return (
    <div className="space-y-5 text-sm" data-testid="resumo-dia">
      <div className="flex flex-wrap gap-x-6 gap-y-1 text-slate-600">
        <span>Dia de operação <strong className="text-slate-900">{dataCurta(r.data)}</strong></span>
        {r.numero && <span>N.º <strong className="text-slate-900">{r.numero}</strong></span>}
        <span>Aberto por {r.abertoPor} em {formatarDataHora(r.abertoEmUtc)}</span>
        {r.fechadoEmUtc && <span>Fechado por {r.fechadoPor ?? '—'} em {formatarDataHora(r.fechadoEmUtc)}</span>}
        <span>{r.pedidos} pedidos pagos</span>
        {r.estado === 'Aberto' ? <Etiqueta cor="amarelo">Ponto de situação</Etiqueta> : <Etiqueta cor="verde">Dia fechado</Etiqueta>}
        {r.fechadoEmAtraso && <Etiqueta cor="amarelo">Fechado em atraso</Etiqueta>}
      </div>
      {(r.fechosAnteriores ?? []).map((f, i) => (
        <Alerta key={i} tipo="aviso">
          Substitui o {i + 1}.º fecho ({f.numero ?? '—'}{f.vendasLiquidas !== null ? `, ${formatarMoeda(f.vendasLiquidas)}` : ''}),
          reaberto por {f.reabertoPor} em {formatarDataHora(f.reabertoEmUtc)}: {f.motivo}
        </Alerta>
      ))}

      <div className="grid grid-cols-2 gap-2 md:grid-cols-4">
        {indicadores.map(([rotulo, valor, cor]) => (
          <div key={rotulo} className="rounded-lg border border-slate-200 px-3 py-2">
            <p className="text-xs uppercase tracking-wide text-slate-500">{rotulo}</p>
            <p className={`text-lg font-semibold tabular-nums ${cor ?? ''}`}>{valor}</p>
          </div>
        ))}
      </div>

      <section>
        <h3 className="mb-1 font-semibold">Resumo por caixa</h3>
        {r.caixas.length === 0 ? <p className="text-slate-500">Nenhum caixa aberto neste dia.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left">
              <thead className="border-b border-slate-300 text-slate-600"><tr>
                <th scope="col" className={th}>Caixa</th><th scope="col" className={th}>Operador</th><th scope="col" className={th}>Aberto</th>
                <th scope="col" className={th}>Fechado</th><th scope="col" className={`${th} text-right`}>Pedidos</th><th scope="col" className={`${th} text-right`}>Recebido</th>
                <th scope="col" className={`${th} text-right`}>Fundo</th><th scope="col" className={`${th} text-right`}>Esperado</th>
                <th scope="col" className={`${th} text-right`}>Contado</th><th scope="col" className={`${th} text-right`}>Diferença</th>
              </tr></thead>
              <tbody className="divide-y divide-slate-100">
                {r.caixas.map((c) => (
                  <tr key={c.sessaoId}>
                    <td className={td}>{c.terminal}</td><td className={td}>{c.operador}</td><td className={td}>{horaLocal(c.abertaEmUtc)}</td>
                    <td className={td}>{c.fechadaEmUtc ? horaLocal(c.fechadaEmUtc) : <Etiqueta cor="amarelo">Aberto</Etiqueta>}</td>
                    <td className={`${td} ${n}`}>{c.pedidos}</td><td className={`${td} ${n}`}>{formatarMoeda(c.recebido)}</td>
                    <td className={`${td} ${n}`}>{formatarMoeda(c.fundo)}</td>
                    <td className={`${td} ${n}`}>{c.esperado === null ? '—' : formatarMoeda(c.esperado)}</td>
                    <td className={`${td} ${n}`}>{c.contado === null ? '—' : formatarMoeda(c.contado)}</td>
                    <td className={`${td} ${n} font-medium ${corDiferenca(c.diferenca)}`}>{c.diferenca === null ? '—' : comSinal(c.diferenca)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section>
        <h3 className="mb-1 font-semibold">Vendas por meio de pagamento</h3>
        {r.metodos.length === 0 ? <p className="text-slate-500">Sem pagamentos.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left">
              <thead className="border-b border-slate-300 text-slate-600"><tr>
                <th scope="col" className={th}>Meio de pagamento</th>
                {r.caixas.map((c) => <th key={c.sessaoId} scope="col" className={`${th} text-right`}>{c.terminal}</th>)}
                <th scope="col" className={`${th} text-right`}>Total</th><th scope="col" className={`${th} text-right`}>%</th>
              </tr></thead>
              <tbody className="divide-y divide-slate-100">
                {r.metodos.map((m) => (
                  <tr key={m.metodo}>
                    <td className={td}>{m.metodo}</td>
                    {m.porCaixa.map((v, i) => <td key={i} className={`${td} ${n}`}>{formatarMoeda(v)}</td>)}
                    <td className={`${td} ${n} font-medium`}>{formatarMoeda(m.total)}</td><td className={`${td} ${n}`}>{pct(m.total, totalMetodos)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {(!!r.gorjetasPorEmpregado?.length || !!r.consumoInterno) && (
        <div className="grid gap-5 md:grid-cols-2">
          {!!r.gorjetasPorEmpregado?.length && (
            <VendasAgrupadas titulo="Gorjetas por empregado (a entregar)" coluna="Empregado" linhas={r.gorjetasPorEmpregado} total={r.gorjetas ?? 0} contagem="Pagamentos" />
          )}
          {r.consumoInterno && (
            <VendasAgrupadas titulo={`Consumo interno (não é venda) · custo ${formatarMoeda(r.consumoInterno.custo)}`} coluna="Tipo"
              linhas={r.consumoInterno.porTipo.map((t) => ({ rotulo: t.rotulo, valor: t.valor, quantidade: t.pedidos }))} total={r.consumoInterno.valor} />
          )}
        </div>
      )}

      {r.sinais && (
        <section>
          <h3 className="mb-1 font-semibold">Sinais de reservas (não são vendas)</h3>
          <ul className="divide-y divide-slate-100">
            <li className="flex justify-between py-1.5"><span>{`Recebidos (${r.sinais.recebidos})`}</span><span className="tabular-nums">{formatarMoeda(r.sinais.valorRecebido)}</span></li>
            <li className="flex justify-between py-1.5"><span>Devolvidos</span><span className="tabular-nums">{formatarMoeda(r.sinais.valorDevolvido)}</span></li>
            <li className="flex justify-between py-1.5"><span>Descontados em contas (já recebidos antes)</span><span className="tabular-nums">{formatarMoeda(r.sinais.valorDescontado)}</span></li>
          </ul>
        </section>
      )}

      {(!!r.porPosto?.length || !!r.porZona?.length) && (
        <div className="grid gap-5 md:grid-cols-2">
          {!!r.porPosto?.length && <VendasAgrupadas titulo="Vendas por posto" coluna="Posto" linhas={r.porPosto} total={r.vendasLiquidas} />}
          {!!r.porZona?.length && <VendasAgrupadas titulo="Vendas por zona" coluna="Zona" linhas={r.porZona} total={r.vendasLiquidas} />}
        </div>
      )}

      <div className="grid gap-5 md:grid-cols-2">
        <section>
          <h3 className="mb-1 font-semibold">Outros movimentos de caixa</h3>
          {r.movimentos.length === 0 ? <p className="text-slate-500">Sem movimentos.</p> : (
            <ul className="divide-y divide-slate-100">
              {r.movimentos.map((m) => (
                <li key={m.tipo} className="flex justify-between py-1.5">
                  <span>{NOMES_MOVIMENTO[m.tipo]} ({m.quantidade})</span>
                  <span className={`tabular-nums ${m.valor < 0 ? 'text-red-700' : 'text-green-700'}`}>{comSinal(m.valor)}</span>
                </li>
              ))}
            </ul>
          )}
        </section>
        <section>
          <h3 className="mb-1 font-semibold">Controlo</h3>
          <ul className="divide-y divide-slate-100">
            {([
              ['Descontos concedidos', r.controlo.descontos, r.controlo.valorDescontos],
              ['Itens anulados', r.controlo.itensAnulados, r.controlo.valorItensAnulados],
              ['Pedidos estornados', r.controlo.estornos, r.controlo.valorEstornos],
              ['Pagamentos anulados', r.controlo.pagamentosAnulados, r.controlo.valorPagamentosAnulados],
            ] as const).map(([rotulo, qtd, valor]) => (
              <li key={rotulo} className="flex justify-between py-1.5"><span>{rotulo} ({qtd})</span><span className="tabular-nums">{formatarMoeda(valor)}</span></li>
            ))}
            <li className="flex justify-between py-1.5"><span>Pedidos em aberto</span><span className={r.controlo.pedidosEmAberto ? 'font-medium text-amber-700' : ''}>{r.controlo.pedidosEmAberto}</span></li>
          </ul>
        </section>
      </div>

      {r.mostrarProdutos !== false && <section>
        <h3 className="mb-1 font-semibold">Produtos vendidos por categoria</h3>
        {r.categorias.length === 0 ? <p className="text-slate-500">Sem vendas fechadas neste dia.</p> : (
          <div className="overflow-x-auto">
            <table className="w-full text-left">
              <thead className="border-b border-slate-300 text-slate-600"><tr>
                <th scope="col" className={th}>Produto</th><th scope="col" className={`${th} text-right`}>Qtd.</th>
                <th scope="col" className={`${th} text-right`}>Total</th><th scope="col" className={`${th} text-right`}>% do dia</th>
              </tr></thead>
              <tbody>
                {r.categorias.map((c) => (
                  <CategoriaLinhas key={c.categoria} categoria={c} total={totalProdutos} />
                ))}
                <tr className="border-t-2 border-slate-300 font-semibold">
                  <td className={td}>Total (antes de descontos)</td>
                  <td className={`${td} ${n}`}>{r.categorias.reduce((s, c) => s + c.quantidade, 0).toLocaleString('pt-PT')}</td>
                  <td className={`${td} ${n}`}>{formatarMoeda(totalProdutos)}</td><td className={`${td} ${n}`}>100,0</td>
                </tr>
              </tbody>
            </table>
          </div>
        )}
      </section>}
      {r.observacoes && <p className="text-slate-600">Obs.: {r.observacoes}</p>}
    </div>
  )
}

/** Vendas do dia agrupadas (por posto ou por zona), com o número de pedidos e a percentagem. */
function VendasAgrupadas({ titulo, coluna, linhas, total, contagem = 'Pedidos' }: { titulo: string; coluna: string; linhas: { rotulo: string; valor: number; quantidade: number }[]; total: number; contagem?: string }) {
  return (
    <section>
      <h3 className="mb-1 font-semibold">{titulo}</h3>
      <table className="w-full text-left">
        <thead className="border-b border-slate-300 text-slate-600"><tr>
          <th scope="col" className="py-1 pr-2">{coluna}</th>
          <th scope="col" className="py-1 pr-2 text-right">{contagem}</th>
          <th scope="col" className="py-1 pr-2 text-right">Total</th>
          <th scope="col" className="py-1 text-right">%</th>
        </tr></thead>
        <tbody className="divide-y divide-slate-100">
          {linhas.map((l) => (
            <tr key={l.rotulo}>
              <td className="py-1 pr-2">{l.rotulo}</td>
              <td className="py-1 pr-2 text-right tabular-nums">{l.quantidade}</td>
              <td className="py-1 pr-2 text-right tabular-nums">{formatarMoeda(l.valor)}</td>
              <td className="py-1 text-right tabular-nums">{total ? `${((l.valor / total) * 100).toFixed(1).replace('.', ',')}` : '—'}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}

function CategoriaLinhas({ categoria: c, total }: { categoria: ResumoDia['categorias'][number]; total: number }) {
  const td = 'px-2 py-1.5'
  const n = 'text-right tabular-nums'
  return (
    <>
      <tr className="bg-slate-50 font-semibold text-primaria-700">
        <td className={td}>{c.categoria}</td><td className={`${td} ${n}`}>{c.quantidade.toLocaleString('pt-PT')}</td>
        <td className={`${td} ${n}`}>{formatarMoeda(c.total)}</td><td className={`${td} ${n}`}>{pct(c.total, total)}</td>
      </tr>
      {c.produtos.map((p) => (
        <tr key={p.produto} className="border-b border-slate-100">
          <td className={`${td} pl-6`}>{p.produto}</td><td className={`${td} ${n}`}>{p.quantidade.toLocaleString('pt-PT')}</td>
          <td className={`${td} ${n}`}>{formatarMoeda(p.total)}</td><td className={`${td} ${n}`}>{pct(p.total, total)}</td>
        </tr>
      ))}
    </>
  )
}

/** Histórico dos dias de operação, com o resumo gravado de cada fecho e a reimpressão. */
export function HistoricoDias() {
  const avisos = useAvisos()
  const [pagina, setPagina] = useState(1)
  const [datas, setDatas] = useState(SEM_DATAS)
  const [detalhe, setDetalhe] = useState<ResumoDia | null>(null)
  const { dados, erro, aCarregar } = useDados(() => api.get<Pagina<DiaOperacao>>('/api/caixa/dias' + query({ ...datas, pagina, tamanho: 20 })), [datas, pagina])

  const abrir = async (id: number) => {
    try {
      setDetalhe(await api.get<ResumoDia>(`/api/caixa/dias/${id}/resumo`))
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <div className="cartao">
      <div className="flex flex-wrap items-end justify-between gap-3 border-b border-slate-200 p-3">
        <FiltroDatas rotulo="Datas dos dias de operação" aoMudar={(d) => { setDatas(d); setPagina(1) }} />
        <ExportarLista obter={async () => {
          const { itens, cortada } = await obterTodasPaginas<DiaOperacao>('/api/caixa/dias', { ...datas })
          return montarLista(nomeComDatas('dias-operacao', datas), 'Dias de operação', [textoDatas(datas)], COLUNAS_DIAS, itens, cortada)
        }} />
      </div>
      {erro && <div className="p-4"><Alerta tipo="erro">{erro}</Alerta></div>}
      {aCarregar && !dados && <Carregando />}
      {dados && dados.itens.length === 0 && <Vazio texto={datas.desde || datas.ate ? 'Sem dias de operação nestas datas.' : 'Ainda não há dias de operação.'} />}
      {dados && dados.itens.length > 0 && (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead className="bg-slate-50 text-slate-600"><tr>
              <th scope="col" className="px-4 py-3">Dia</th><th scope="col" className="px-4 py-3">N.º do fecho</th>
              <th scope="col" className="px-4 py-3">Aberto por</th><th scope="col" className="px-4 py-3">Fechado</th>
              <th scope="col" className="px-4 py-3 text-right">Caixas</th><th scope="col" className="px-4 py-3">Estado</th>
            </tr></thead>
            <tbody className="divide-y divide-slate-100">
              {dados.itens.map((d) => (
                <tr key={d.id} className="cursor-pointer hover:bg-slate-50" onClick={() => void abrir(d.id)}>
                  <td className="px-4 py-2 font-medium">{dataCurta(d.data)}</td>
                  <td className="px-4 py-2">{d.numero ?? '—'}</td>
                  <td className="px-4 py-2">{d.abertoPor}</td>
                  <td className="px-4 py-2">{d.fechadoEmUtc ? `${formatarDataHora(d.fechadoEmUtc)} · ${d.fechadoPor ?? ''}` : '—'}</td>
                  <td className="px-4 py-2 text-right tabular-nums">{d.caixas}</td>
                  <td className="px-4 py-2">{d.estado === 'Aberto' ? <Etiqueta cor="verde">Aberto</Etiqueta>
                    : d.estado === 'Anulado' ? <span title={d.motivoAnulacao ?? undefined}><Etiqueta cor="vermelho">Anulado</Etiqueta></span>
                    : <Etiqueta cor="cinza">Fechado</Etiqueta>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {dados && dados.total > 0 && <Paginacao pagina={pagina} tamanho={20} total={dados.total} aoMudar={setPagina} />}
      {detalhe && (
        <Modal titulo={`Dia ${dataCurta(detalhe.data)}${detalhe.numero ? ` · ${detalhe.numero}` : ''}`} aoFechar={() => setDetalhe(null)} largura="max-w-5xl"
          rodape={<><BotaoImprimirDia diaId={detalhe.diaId} />
            <button type="button" className="btn-primario" onClick={() => setDetalhe(null)}>Fechar</button></>}>
          <ResumoDiaVista resumo={detalhe} />
        </Modal>
      )}
    </div>
  )
}
