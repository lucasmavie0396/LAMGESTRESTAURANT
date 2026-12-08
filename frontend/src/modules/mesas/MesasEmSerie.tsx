import { useEffect, useMemo, useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api, ErroApi, query } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import type { Mesa, SugestaoSerieMesas, Zona } from '../../types/api'
import { nomesSerie } from '../../utils/mesas'

export type ModoNovaMesa = 'uma' | 'serie'

/** Separador «Uma mesa / Várias mesas» no topo da ficha de nova mesa. */
export function SeletorModoMesa({ modo, aoMudar }: { modo: ModoNovaMesa; aoMudar: (m: ModoNovaMesa) => void }) {
  const botao = (m: ModoNovaMesa) =>
    `flex-1 rounded-md px-3 py-2 text-sm ${modo === m ? 'bg-superficie font-semibold text-slate-900 shadow-sm ring-1 ring-slate-200' : 'text-slate-600 hover:text-slate-900'}`
  return (
    <div className="flex gap-1 rounded-lg bg-slate-100 p-1">
      <button type="button" className={botao('uma')} aria-pressed={modo === 'uma'} onClick={() => aoMudar('uma')}>Uma mesa</button>
      <button type="button" className={botao('serie')} aria-pressed={modo === 'serie'} onClick={() => aoMudar('serie')}>Várias mesas</button>
    </div>
  )
}

/**
 * Cria várias mesas de uma vez numa zona. A zona sugere o seu prefixo e o número seguinte ao último usado;
 * mudar o prefixo pede ao servidor o número seguinte desse prefixo e se outra zona já o usa.
 */
export function MesasEmSerie({ zonas, mesas, aoFechar, aoGuardar, aoMudarModo }: {
  zonas: Zona[]
  /** Todas as mesas (incluindo inactivas): os nomes são únicos em todo o restaurante. */
  mesas: Mesa[]
  aoFechar: () => void
  aoGuardar: () => Promise<void>
  aoMudarModo: (m: ModoNovaMesa) => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const activas = zonas.filter((z) => z.activo)
  const [zonaId, setZonaId] = useState(activas[0]?.id ?? 0)
  const [prefixo, setPrefixo] = useState('')
  const [inicio, setInicio] = useState(1)
  const [quantidade, setQuantidade] = useState(10)
  const [capacidade, setCapacidade] = useState(4)
  // prefixo null = usar o da zona (ao abrir ou ao mudar de zona); texto = o que o utilizador escreveu.
  const [pedido, setPedido] = useState<{ zonaId: number; prefixo: string | null }>({ zonaId: activas[0]?.id ?? 0, prefixo: null })
  const [sugestao, setSugestao] = useState<SugestaoSerieMesas | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)

  useEffect(() => {
    if (!pedido.zonaId) return
    let vivo = true
    const t = setTimeout(async () => {
      try {
        const indicado = pedido.prefixo !== null
        const s = await api.get<SugestaoSerieMesas>(`/api/mesas/serie/sugestao${query({ zonaId: pedido.zonaId, prefixo: pedido.prefixo, indicado: indicado || undefined })}`)
        if (!vivo) return
        setSugestao(s)
        if (!indicado) setPrefixo(s.prefixo)
        setInicio(s.proximoNumero)
      } catch (e) {
        if (vivo) setErro(e instanceof ErroApi ? e.message : 'Não foi possível obter o número seguinte.')
      }
    }, pedido.prefixo === null ? 0 : 300)
    return () => { vivo = false; clearTimeout(t) }
  }, [pedido])

  const zona = zonas.find((z) => z.id === zonaId)
  const nomes = useMemo(() => nomesSerie(prefixo, inicio, quantidade), [prefixo, inicio, quantidade])
  const existentes = useMemo(() => new Set(mesas.map((m) => m.nome.toLocaleLowerCase())), [mesas])
  const repetidos = nomes.filter((n) => existentes.has(n.toLocaleLowerCase()))
  const quantidadeValida = Number.isInteger(quantidade) && quantidade >= 1 && quantidade <= 100
  const inicioValido = Number.isInteger(inicio) && inicio >= 1 && inicio <= 99999
  const capacidadeValida = Number.isInteger(capacidade) && capacidade >= 1 && capacidade <= 100

  const info = !zona || !sugestao ? null
    : sugestao.ultimaMesa ? `${zona.nome}: última mesa ${sugestao.ultimaMesa}. O sistema continua no ${sugestao.proximoNumero}.`
      : prefixo.trim() ? `${zona.nome} ainda não tem mesas com este prefixo. Começa no ${sugestao.proximoNumero}.`
        : `Sem prefixo, as mesas ficam só com números e seguem a numeração geral do restaurante (começa no ${sugestao.proximoNumero}).`

  const guardar = async () => {
    if (!zonaId) return setErro('Seleccione a zona.')
    if (!quantidadeValida) return setErro('Pode criar entre 1 e 100 mesas de cada vez.')
    if (!inicioValido) return setErro('O primeiro número deve estar entre 1 e 99999.')
    if (!capacidadeValida) return setErro('A capacidade deve estar entre 1 e 100 lugares.')
    if (repetidos.length) return setErro(`Já existem mesas com estes nomes: ${repetidos.join(', ')}.`)
    setErro(null)
    setAGuardar(true)
    try {
      await api.post('/api/mesas/serie', { zonaId, prefixo, inicio, quantidade, capacidade })
      avisos.sucesso(quantidade === 1 ? `Mesa ${nomes[0]} criada.` : `${quantidade} mesas criadas (${nomes[0]} a ${nomes[nomes.length - 1]}).`)
      await aoGuardar()
    } catch (e) {
      setErro(e instanceof ErroApi ? e.message : 'Não foi possível criar as mesas.')
    } finally {
      setAGuardar(false)
    }
  }

  const proximoLivre = repetidos.length
    ? Math.max(...mesas.map((m) => m.nome).filter((n) => n.toLocaleLowerCase().startsWith(prefixo.trimStart().toLocaleLowerCase()))
      .map((n) => n.slice(prefixo.trimStart().length)).filter((s) => /^\d{1,6}$/.test(s)).map(Number)) + 1
    : null

  return (
    <Modal
      titulo="Novas mesas"
      largura="max-w-2xl"
      aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar || !quantidadeValida || repetidos.length > 0}>
            {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            {quantidadeValida && quantidade > 1 ? `Criar ${quantidade} mesas` : 'Criar mesa'}
          </button>
        </>
      }
    >
      <div className="space-y-4">
        <SeletorModoMesa modo="serie" aoMudar={aoMudarModo} />
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <label htmlFor="zonaSerie" className="rotulo">Zona</label>
            <select id="zonaSerie" className="campo" value={zonaId} onChange={(e) => {
              const id = Number(e.target.value)
              setZonaId(id)
              setSugestao(null)
              setPedido({ zonaId: id, prefixo: null })
            }}>
              {activas.map((z) => <option key={z.id} value={z.id}>{z.nome}</option>)}
            </select>
          </div>
          <div>
            <label htmlFor="prefixoSerie" className="rotulo">Prefixo do nome</label>
            <input id="prefixoSerie" className="campo" value={prefixo} maxLength={20} placeholder="Ex.: M, V, VIP, Mesa"
              onChange={(e) => { setPrefixo(e.target.value); setPedido({ zonaId, prefixo: e.target.value }) }} />
          </div>
        </div>
        {info && <Alerta tipo="info">{info}</Alerta>}
        {sugestao?.zonaDoPrefixo && sugestao.zonaDoPrefixo !== zona?.nome && (
          <Alerta tipo="aviso">{`O prefixo «${prefixo.trim()}» já é usado na zona ${sugestao.zonaDoPrefixo}. Use outro para não misturar as zonas.`}</Alerta>
        )}
        <div className="grid grid-cols-3 gap-3">
          <div>
            <label htmlFor="inicioSerie" className="rotulo">Começar no número</label>
            <input id="inicioSerie" type="number" min={1} max={99999} className="campo" value={inicio} onChange={(e) => setInicio(Number(e.target.value))} />
          </div>
          <div>
            <label htmlFor="quantidadeSerie" className="rotulo">Quantidade</label>
            <input id="quantidadeSerie" type="number" min={1} max={100} className="campo" value={quantidade} onChange={(e) => setQuantidade(Number(e.target.value))} />
          </div>
          <div>
            <label htmlFor="capacidadeSerie" className="rotulo">Lugares (cada)</label>
            <input id="capacidadeSerie" type="number" min={1} max={100} className="campo" value={capacidade} onChange={(e) => setCapacidade(Number(e.target.value))} />
          </div>
        </div>
        <div>
          <div className="mb-2 flex justify-between text-sm text-slate-600">
            <span>Pré-visualização</span>
            {quantidadeValida && <span>{`${quantidade} ${quantidade === 1 ? 'mesa' : 'mesas'}`}</span>}
          </div>
          {quantidadeValida ? (
            <ul className="flex max-h-40 flex-wrap gap-1.5 overflow-y-auto" aria-label="Mesas a criar" translate="no">
              {nomes.map((n) => {
                const repetido = existentes.has(n.toLocaleLowerCase())
                return (
                  <li key={n} className={`rounded-md border px-2 py-0.5 text-sm ${repetido ? 'border-red-300 bg-red-50 text-red-700 line-through' : 'border-green-300 bg-green-50 text-green-800'}`}>
                    {n}
                  </li>
                )
              })}
            </ul>
          ) : (
            <p className="text-sm text-red-700">Pode criar entre 1 e 100 mesas de cada vez.</p>
          )}
          {repetidos.length > 0 && (
            <p className="mt-2 text-sm text-red-700">
              {`${repetidos.length === 1 ? 'Já existe uma mesa' : `Já existem ${repetidos.length} mesas`} com estes nomes.`}{' '}
              {proximoLivre && Number.isFinite(proximoLivre) && (
                <button type="button" className="font-semibold underline" onClick={() => setInicio(proximoLivre)}>
                  {`Começar no ${proximoLivre}`}
                </button>
              )}
            </p>
          )}
        </div>
      </div>
    </Modal>
  )
}
