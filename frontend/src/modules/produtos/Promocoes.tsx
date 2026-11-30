import { useState } from 'react'
import { Loader2, Pencil, Plus, Power, X } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useAtraso } from '../../hooks/useAtraso'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Categoria, Pagina, Produto, Promocao, TipoPromocao, Zona } from '../../types/api'
import { dataCurta, hojeIso, somarDias } from '../../utils/datas'
import { formatarMoeda } from '../../utils/formatar'

const DIAS = ['Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb', 'Dom']
const MODOS = ['Mesa', 'Balcão', 'Take Away', 'Delivery']
const TIPOS: { valor: TipoPromocao; rotulo: string }[] = [
  { valor: 'PrecoEspecial', rotulo: 'Preço especial' },
  { valor: 'DescontoPercentagem', rotulo: 'Desconto em %' },
  { valor: 'DescontoValor', rotulo: 'Desconto em valor' },
  { valor: 'LeveXPagueY', rotulo: 'Leve X, pague Y' },
]

/** Texto curto da regra: «Preço 80,00 MT», «−20 %», «−50,00 MT», «Leve 2 pague 1». */
function descreverPromocao(p: Pick<Promocao, 'tipo' | 'valor' | 'leve' | 'pague'>) {
  switch (p.tipo) {
    case 'PrecoEspecial': return `Preço ${formatarMoeda(p.valor)}`
    case 'DescontoPercentagem': return `−${p.valor.toLocaleString('pt-PT')} %`
    case 'DescontoValor': return `−${formatarMoeda(p.valor)}`
    default: return `Leve ${p.leve} pague ${p.pague}`
  }
}

const bits = (mascara: number, nomes: string[]) => (mascara === 0 ? 'todos' : nomes.filter((_, i) => mascara & (1 << i)).join(', '))

/** Produtos → Promoções: por datas e horário, dias da semana, tipos de venda e zonas; aplicam-se sozinhas no POS. */
export function Promocoes({ podeGerir }: { podeGerir: boolean }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const lista = useDados(() => api.get<Promocao[]>('/api/promocoes?incluirInactivas=true'), [])
  const [editar, setEditar] = useState<Promocao | 'nova' | null>(null)

  const alternar = async (p: Promocao) => {
    try {
      await api.post(`/api/promocoes/${p.id}/activo`, { activo: !p.activo })
      avisos.sucesso(p.activo ? 'Promoção desactivada.' : 'Promoção activada.')
      await lista.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <section className="cartao p-4">
      <div className="mb-3 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 className="font-semibold">Promoções</h2>
          <p className="max-w-3xl text-sm text-slate-600">
            Do dia X ao dia Y, da hora X à hora Y (pode passar a meia-noite). Aplicam-se sozinhas ao lançar o produto no POS; com várias válidas, fica a de
            menor preço. Os produtos já lançados mantêm a promoção com que entraram.
          </p>
        </div>
        {podeGerir && (
          <button type="button" className="btn-primario" disabled={!podeGravar} onClick={() => setEditar('nova')}>
            <Plus className="h-4 w-4" aria-hidden /> Nova promoção
          </button>
        )}
      </div>
      {lista.erro && <Alerta tipo="erro">{lista.erro}</Alerta>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <Vazio texto="Ainda não há promoções." />}
      {!!lista.dados?.length && (
        <ul className="divide-y divide-slate-100">
          {lista.dados.map((p) => (
            <li key={p.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <div className={p.activo ? '' : 'text-slate-400'}>
                <p className="font-medium">
                  {p.nome} · {descreverPromocao(p)}{' '}
                  {p.emVigor ? <Etiqueta cor="verde">Em vigor agora</Etiqueta> : !p.activo ? <Etiqueta cor="cinza">Inactiva</Etiqueta> : null}
                </p>
                <p className="text-sm text-slate-600">
                  {dataCurta(p.dataInicio)} a {dataCurta(p.dataFim)} · {p.horaInicio === p.horaFim ? 'o dia todo' : `${p.horaInicio}–${p.horaFim}`}
                  {' '}· dias: {bits(p.diasSemana, DIAS)} · venda: {bits(p.modos, MODOS)}{p.zonas.length > 0 && ` · zonas: ${p.zonas.map((z) => z.nome).join(', ')}`}
                </p>
                <p className="text-xs text-slate-500">
                  {[...p.produtos.map((x) => x.nome), ...p.categorias.map((x) => `categoria ${x.nome}`)].join(', ')} · {p.vendidos} linha(s) vendida(s)
                </p>
              </div>
              {podeGerir && (
                <div className="flex gap-2">
                  <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setEditar(p)}><Pencil className="h-4 w-4" aria-hidden /> Editar</button>
                  <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => void alternar(p)}>
                    <Power className="h-4 w-4" aria-hidden /> {p.activo ? 'Desactivar' : 'Activar'}
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      {editar && <FormPromocao promocao={editar === 'nova' ? null : editar} aoFechar={(ok) => { setEditar(null); if (ok) void lista.recarregar() }} />}
    </section>
  )
}

function FormPromocao({ promocao, aoFechar }: { promocao: Promocao | null; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const categorias = useDados(() => api.get<Categoria[]>('/api/categorias'), [])
  const zonas = useDados(() => api.get<Zona[]>('/api/zonas'), [])
  const [d, setD] = useState({
    nome: promocao?.nome ?? '', tipo: promocao?.tipo ?? ('PrecoEspecial' as TipoPromocao), valor: promocao ? String(promocao.valor) : '',
    leve: String(promocao?.leve ?? 2), pague: String(promocao?.pague ?? 1),
    dataInicio: promocao?.dataInicio ?? hojeIso(), dataFim: promocao?.dataFim ?? somarDias(hojeIso(), 30),
    horaInicio: promocao?.horaInicio ?? '17:00', horaFim: promocao?.horaFim ?? '19:00', diasSemana: promocao?.diasSemana ?? 0, modos: promocao?.modos ?? 0,
  })
  const [produtos, setProdutos] = useState(promocao?.produtos ?? [])
  const [categoriasSel, setCategoriasSel] = useState<number[]>(promocao?.categorias.map((c) => c.id) ?? [])
  const [zonasSel, setZonasSel] = useState<number[]>(promocao?.zonas.map((z) => z.id) ?? [])
  const [pesquisa, setPesquisa] = useState('')
  const atrasada = useAtraso(pesquisa)
  const resultados = useDados(() => (atrasada.trim().length >= 2
    ? api.get<Pagina<Produto>>('/api/produtos' + query({ pesquisa: atrasada.trim(), activo: true, tamanho: 10 })) : Promise.resolve(null)), [atrasada])
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const mudar = (campo: keyof typeof d, valor: string | number) => setD((x) => ({ ...x, [campo]: valor }))
  const alternarBit = (campo: 'diasSemana' | 'modos', i: number) => setD((x) => ({ ...x, [campo]: x[campo] ^ (1 << i) }))
  const alternar = (lista: number[], id: number) => (lista.includes(id) ? lista.filter((x) => x !== id) : [...lista, id])

  const guardar = async () => {
    setErro(null)
    setAGuardar(true)
    try {
      const corpo = {
        nome: d.nome.trim(), tipo: d.tipo, valor: d.tipo === 'LeveXPagueY' ? 0 : Number(d.valor.replace(',', '.')),
        leve: d.tipo === 'LeveXPagueY' ? Number(d.leve) : null, pague: d.tipo === 'LeveXPagueY' ? Number(d.pague) : null,
        dataInicio: d.dataInicio, dataFim: d.dataFim, horaInicio: d.horaInicio, horaFim: d.horaFim, diasSemana: d.diasSemana, modos: d.modos,
        produtos: produtos.map((p) => p.id), categorias: categoriasSel, zonas: zonasSel,
      }
      if (promocao) await api.put(`/api/promocoes/${promocao.id}`, corpo)
      else await api.post('/api/promocoes', corpo)
      avisos.sucesso(promocao ? 'Promoção actualizada.' : 'Promoção criada.')
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={promocao ? `Promoção ${promocao.nome}` : 'Nova promoção'} aoFechar={() => aoFechar()} largura="max-w-3xl"
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !d.nome.trim()} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erro && <div className="sm:col-span-2"><Alerta tipo="erro">{erro}</Alerta></div>}
        <div className="sm:col-span-2"><label htmlFor="prNome" className="rotulo">Nome</label>
          <input id="prNome" className="campo" maxLength={100} value={d.nome} onChange={(e) => mudar('nome', e.target.value)} placeholder="Happy hour, Semana do frango…" /></div>
        <div><label htmlFor="prTipo" className="rotulo">Tipo</label>
          <select id="prTipo" className="campo" value={d.tipo} onChange={(e) => mudar('tipo', e.target.value)}>
            {TIPOS.map((t) => <option key={t.valor} value={t.valor}>{t.rotulo}</option>)}
          </select></div>
        {d.tipo === 'LeveXPagueY' ? (
          <div className="flex gap-2">
            <div><label htmlFor="prLeve" className="rotulo">Leve</label><input id="prLeve" type="number" min={2} max={100} className="campo" value={d.leve} onChange={(e) => mudar('leve', e.target.value)} /></div>
            <div><label htmlFor="prPague" className="rotulo">Pague</label><input id="prPague" type="number" min={0} max={99} className="campo" value={d.pague} onChange={(e) => mudar('pague', e.target.value)} /></div>
          </div>
        ) : (
          <div><label htmlFor="prValor" className="rotulo">{d.tipo === 'PrecoEspecial' ? 'Preço especial (MT)' : d.tipo === 'DescontoPercentagem' ? 'Desconto (%)' : 'Desconto (MT)'}</label>
            <input id="prValor" className="campo" inputMode="decimal" value={d.valor} onChange={(e) => mudar('valor', e.target.value)} /></div>
        )}
        <div><label htmlFor="prDe" className="rotulo">Do dia</label><input id="prDe" type="date" className="campo" value={d.dataInicio} onChange={(e) => mudar('dataInicio', e.target.value)} /></div>
        <div><label htmlFor="prAte" className="rotulo">Ao dia</label><input id="prAte" type="date" className="campo" min={d.dataInicio} value={d.dataFim} onChange={(e) => mudar('dataFim', e.target.value)} /></div>
        <div><label htmlFor="prHi" className="rotulo">Da hora</label><input id="prHi" type="time" className="campo" value={d.horaInicio} onChange={(e) => mudar('horaInicio', e.target.value)} /></div>
        <div><label htmlFor="prHf" className="rotulo">À hora</label><input id="prHf" type="time" className="campo" value={d.horaFim} onChange={(e) => mudar('horaFim', e.target.value)} />
          <p className="mt-1 text-xs text-slate-500">Horas iguais = o dia todo. Se a hora final for menor (ex.: 22:00 → 02:00), passa a meia-noite.</p></div>
        <fieldset><legend className="rotulo">Dias da semana (nenhum = todos)</legend>
          <div className="flex flex-wrap gap-2">{DIAS.map((n, i) => (
            <label key={n} className="flex items-center gap-1 text-sm"><input type="checkbox" className="h-4 w-4" checked={(d.diasSemana & (1 << i)) !== 0} onChange={() => alternarBit('diasSemana', i)} /> {n}</label>
          ))}</div></fieldset>
        <fieldset><legend className="rotulo">Tipo de venda (nenhum = todos)</legend>
          <div className="flex flex-wrap gap-2">{MODOS.map((n, i) => (
            <label key={n} className="flex items-center gap-1 text-sm"><input type="checkbox" className="h-4 w-4" checked={(d.modos & (1 << i)) !== 0} onChange={() => alternarBit('modos', i)} /> {n}</label>
          ))}</div></fieldset>
        {!!zonas.dados?.length && (
          <fieldset className="sm:col-span-2"><legend className="rotulo">Só nas mesas destas zonas (nenhuma = todas)</legend>
            <div className="flex flex-wrap gap-2">{zonas.dados.map((z) => (
              <label key={z.id} className="flex items-center gap-1 text-sm"><input type="checkbox" className="h-4 w-4" checked={zonasSel.includes(z.id)} onChange={() => setZonasSel((l) => alternar(l, z.id))} /> {z.nome}</label>
            ))}</div></fieldset>
        )}
        <div className="sm:col-span-2">
          <label htmlFor="prProduto" className="rotulo">Produtos</label>
          <input id="prProduto" className="campo" value={pesquisa} onChange={(e) => setPesquisa(e.target.value)} placeholder="Procurar produto (2 letras ou mais)…" />
          {!!resultados.dados?.itens.length && (
            <ul className="mt-1 max-h-40 overflow-auto rounded-lg ring-1 ring-slate-200">
              {resultados.dados.itens.filter((p) => !produtos.some((x) => x.id === p.id)).map((p) => (
                <li key={p.id}><button type="button" className="w-full px-3 py-1.5 text-left text-sm hover:bg-slate-50"
                  onClick={() => { setProdutos((l) => [...l, { id: p.id, nome: p.nome }]); setPesquisa('') }}>{p.nome} · {formatarMoeda(p.precoVenda)}</button></li>
              ))}
            </ul>
          )}
          <div className="mt-2 flex flex-wrap gap-2">{produtos.map((p) => (
            <span key={p.id} className="inline-flex items-center gap-1 rounded-full bg-slate-100 py-1 pl-3 pr-1 text-sm">{p.nome}
              <button type="button" className="rounded-full p-1 hover:bg-slate-200" aria-label={`Tirar ${p.nome}`} onClick={() => setProdutos((l) => l.filter((x) => x.id !== p.id))}><X className="h-3 w-3" /></button></span>
          ))}</div>
        </div>
        {!!categorias.dados?.length && (
          <fieldset className="sm:col-span-2"><legend className="rotulo">Ou categorias inteiras (com as subcategorias)</legend>
            <div className="flex max-h-32 flex-wrap gap-2 overflow-auto">{categorias.dados.filter((c) => !c.categoriaPaiId).map((c) => (
              <label key={c.id} className="flex items-center gap-1 text-sm"><input type="checkbox" className="h-4 w-4" checked={categoriasSel.includes(c.id)} onChange={() => setCategoriasSel((l) => alternar(l, c.id))} /> {c.nome}</label>
            ))}</div></fieldset>
        )}
      </div>
    </Modal>
  )
}
