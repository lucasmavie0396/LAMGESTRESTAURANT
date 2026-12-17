import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, Copy, ExternalLink, Loader2, Monitor, Pencil, Plus, Power, Printer, QrCode, RefreshCw, X } from 'lucide-react'
import { api, query } from '../../api/cliente'
import { Alerta, Carregando, Confirmacao, Etiqueta, Modal, Vazio } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Categoria, Menu, MenuGerado, ModeloMenu, PapelMenu, Produto, TabelaPreco } from '../../types/api'
import { obterTodasPaginas } from '../../utils/exportarLista'
import { alternarCategoria, categoriasVisiveis } from '../../utils/menus'
import { svgQr } from '../../utils/qrPagamento'
import { MenuVisual } from './MenuVisual'
import { ESTILOS, MODELOS, PAPEIS, dimensoesFolha, enderecoPublico } from './modelos'

const nomeModelo = (m: ModeloMenu) => MODELOS.find((x) => x.valor === m)?.nome ?? m

/**
 * Produtos → Menus: menus do restaurante para imprimir (PDF), abrir pelo QR nas mesas ou mostrar num televisor. Cada menu
 * escolhe o modelo, as categorias que aparecem e os produtos que ficam de fora; os preços são sempre os de agora.
 */
export function Menus({ podeGerir }: { podeGerir: boolean }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const lista = useDados(() => api.get<Menu[]>('/api/menus?incluirInactivos=true'), [])
  const [editar, setEditar] = useState<Menu | 'novo' | null>(null)
  const [qr, setQr] = useState<Menu | null>(null)

  const alternar = async (m: Menu) => {
    try {
      await api.post(`/api/menus/${m.id}/activo`, { activo: !m.activo })
      avisos.sucesso(m.activo ? 'Menu desactivado: o QR e o televisor deixam de o mostrar.' : 'Menu activado.')
      await lista.recarregar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <section className="cartao p-4">
      <div className="mb-3 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 className="font-semibold">Menus</h2>
          <p className="max-w-3xl text-sm text-slate-600">
            Menus do restaurante com o logotipo e o nome do estabelecimento: escolha o modelo, as categorias que aparecem e os produtos que ficam de
            fora. Os preços são sempre os de agora. Imprima ou guarde em PDF, ou ligue a página pública para o QR das mesas e para um televisor.
          </p>
        </div>
        {podeGerir && (
          <button type="button" className="btn-primario" disabled={!podeGravar} onClick={() => setEditar('novo')}>
            <Plus className="h-4 w-4" aria-hidden /> Novo menu
          </button>
        )}
      </div>
      {lista.erro && <Alerta tipo="erro">{lista.erro}</Alerta>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <Vazio texto="Ainda não há menus. Crie o primeiro com «Novo menu»." />}
      {!!lista.dados?.length && (
        <ul className="divide-y divide-slate-100">
          {lista.dados.map((m) => (
            <li key={m.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <div>
                <p className={`font-medium ${m.activo ? '' : 'text-slate-400'}`}>
                  {m.nome} {m.publico && m.activo && <Etiqueta cor="verde">Página pública</Etiqueta>} {!m.activo && <Etiqueta cor="cinza">Inactivo</Etiqueta>}
                </p>
                <p className="text-sm text-slate-600">
                  {nomeModelo(m.modelo)} · {PAPEIS.find((p) => p.valor === m.papel)?.nome} · {m.categorias.length} categoria(s)
                  {m.produtosOcultos.length > 0 && ` · ${m.produtosOcultos.length} produto(s) de fora`}
                  {m.tabelaPreco && ` · preços da tabela ${m.tabelaPreco}`}
                </p>
              </div>
              <div className="flex flex-wrap gap-2">
                <a className="btn-secundario" href={`/menu/imprimir/${m.id}`} target="_blank" rel="noreferrer">
                  <Printer className="h-4 w-4" aria-hidden /> Imprimir / PDF
                </a>
                {m.publico && m.activo && (
                  <>
                    <button type="button" className="btn-secundario" onClick={() => setQr(m)}><QrCode className="h-4 w-4" aria-hidden /> QR</button>
                    <a className="btn-secundario" href={`/menu/${m.chavePublica}?tv=1`} target="_blank" rel="noreferrer">
                      <Monitor className="h-4 w-4" aria-hidden /> Televisor
                    </a>
                  </>
                )}
                {podeGerir && (
                  <>
                    <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setEditar(m)}><Pencil className="h-4 w-4" aria-hidden /> Editar</button>
                    <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => void alternar(m)}>
                      <Power className="h-4 w-4" aria-hidden /> {m.activo ? 'Desactivar' : 'Activar'}
                    </button>
                  </>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
      {editar && <EditorMenu menu={editar === 'novo' ? null : editar} aoFechar={(ok) => { setEditar(null); if (ok) void lista.recarregar() }} />}
      {qr && <JanelaQr menu={qr} podeGerir={podeGerir} aoFechar={(mudou) => { setQr(null); if (mudou) void lista.recarregar() }} />}
    </section>
  )
}

interface Formulario {
  nome: string
  titulo: string
  rodape: string
  modelo: ModeloMenu
  papel: PapelMenu
  mostrarDescricoes: boolean
  mostrarFotografias: boolean
  mostrarQr: boolean
  esconderIndisponiveis: boolean
  tabelaPrecoId: number | null
  publico: boolean
  categorias: number[]
  produtosOcultos: number[]
  /** null = a cor do modelo. */
  corDestaque: string | null
  letraGrande: boolean
  ajustarPagina: boolean
  /** Pratos do dia pela ordem (até MAX_PRATOS). */
  pratosDoDia: number[]
}

/** Máximo de pratos do dia (o mesmo do servidor). */
const MAX_PRATOS = 6

const formularioDe = (m: Menu | null): Formulario => ({
  nome: m?.nome ?? '',
  titulo: m?.titulo ?? '',
  rodape: m?.rodape ?? 'Preços em MT, IVA incluído.',
  modelo: m?.modelo ?? 'Classico',
  papel: m?.papel ?? 'A4',
  mostrarDescricoes: m?.mostrarDescricoes ?? true,
  mostrarFotografias: m?.mostrarFotografias ?? false,
  mostrarQr: m?.mostrarQr ?? false,
  esconderIndisponiveis: m?.esconderIndisponiveis ?? true,
  tabelaPrecoId: m?.tabelaPrecoId ?? null,
  publico: m?.publico ?? false,
  categorias: m?.categorias ?? [],
  produtosOcultos: m?.produtosOcultos ?? [],
  corDestaque: m?.corDestaque ?? null,
  letraGrande: m?.letraGrande ?? false,
  ajustarPagina: m?.ajustarPagina ?? false,
  pratosDoDia: m?.pratosDoDia ?? (m?.pratoDoDiaId ? [m.pratoDoDiaId] : []),
})

const corpoDe = (f: Formulario) => ({ ...f, nome: f.nome.trim() || 'Menu', titulo: f.titulo.trim() || null, rodape: f.rodape.trim() || null })


function EditorMenu({ menu, aoFechar }: { menu: Menu | null; aoFechar: (ok?: boolean) => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [f, setF] = useState<Formulario>(() => formularioDe(menu))
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const categorias = useDados(() => api.get<Categoria[]>('/api/categorias'), [])
  const tabelas = useDados(() => api.get<TabelaPreco[]>('/api/tabelas-preco'), [])
  const produtos = useDados(() => obterTodasPaginas<Produto>('/api/produtos', { activo: true }, 5000).then((r) => r.itens), [])
  const [previa, setPrevia] = useState<MenuGerado | null>(null)
  const [erroPrevia, setErroPrevia] = useState<string | null>(null)
  const mudar = <K extends keyof Formulario>(k: K, v: Formulario[K]) => setF((x) => ({ ...x, [k]: v }))

  // Pré-visualização gerada pelo servidor (preços de agora), um pouco depois da última alteração.
  useEffect(() => {
    const t = window.setTimeout(() => {
      api.post<MenuGerado>('/api/menus/pre-visualizar' + query({ id: menu?.id }), corpoDe(f))
        .then((m) => { setPrevia(m); setErroPrevia(null) }, (e: unknown) => setErroPrevia(mensagemErro(e)))
    }, 350)
    return () => window.clearTimeout(t)
  }, [f, menu?.id])

  const guardar = async () => {
    if (!f.nome.trim()) return setErro('Indique o nome do menu.')
    if (f.categorias.length === 0) return setErro('Escolha pelo menos uma categoria para o menu.')
    setAGuardar(true)
    setErro(null)
    try {
      if (menu) await api.put(`/api/menus/${menu.id}`, corpoDe(f))
      else await api.post('/api/menus', corpoDe(f))
      avisos.sucesso(menu ? 'Menu actualizado.' : 'Menu criado.')
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={menu ? `Menu ${menu.nome}` : 'Novo menu'} largura="max-w-7xl" aoFechar={() => aoFechar()}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <div className="grid gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <div className="space-y-4">
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          <div className="grid gap-3 sm:grid-cols-2">
            <div><label htmlFor="mnNome" className="rotulo">Nome do menu</label>
              <input id="mnNome" className="campo" maxLength={100} autoFocus value={f.nome} onChange={(e) => mudar('nome', e.target.value)} placeholder="Jantar, Bar, Esplanada…" /></div>
            <div><label htmlFor="mnTitulo" className="rotulo">Título no menu (opcional)</label>
              <input id="mnTitulo" className="campo" maxLength={150} value={f.titulo} onChange={(e) => mudar('titulo', e.target.value)} placeholder="Ementa de jantar" /></div>
          </div>

          <fieldset>
            <legend className="rotulo">Modelo</legend>
            <div className="grid grid-cols-2 gap-2 sm:grid-cols-6" role="radiogroup">
              {MODELOS.map((m) => (
                <button key={m.valor} type="button" role="radio" aria-checked={f.modelo === m.valor} title={m.descricao}
                  onClick={() => setF((x) => ({ ...x, modelo: m.valor, papel: m.valor === 'Ecra' ? 'Ecra' : x.papel === 'Ecra' ? 'A4' : x.papel, mostrarFotografias: m.valor === 'Fotografias' ? true : x.mostrarFotografias }))}
                  className={`rounded-lg border-2 p-1 text-xs font-medium ${f.modelo === m.valor ? 'border-primaria-600 text-primaria-700' : 'border-slate-200 text-slate-700 hover:border-slate-300'}`}>
                  <span className="tema-claro mb-1 block h-10 rounded" style={{ background: AMOSTRA[m.valor] }} aria-hidden />
                  {m.nome}
                </button>
              ))}
            </div>
          </fieldset>

          <div className="grid gap-3 sm:grid-cols-2">
            <div><label htmlFor="mnPapel" className="rotulo">Tamanho</label>
              <select id="mnPapel" className="campo" value={f.papel} onChange={(e) => mudar('papel', e.target.value as PapelMenu)}>
                {PAPEIS.map((p) => <option key={p.valor} value={p.valor}>{p.nome}</option>)}
              </select></div>
            <div><label htmlFor="mnTabela" className="rotulo">Preços</label>
              <select id="mnTabela" className="campo" value={f.tabelaPrecoId ?? ''} onChange={(e) => mudar('tabelaPrecoId', e.target.value ? Number(e.target.value) : null)}>
                <option value="">Preço normal</option>
                {tabelas.dados?.map((t) => <option key={t.id} value={t.id}>Tabela {t.nome}</option>)}
              </select></div>
          </div>
          <div className="flex flex-wrap gap-x-5 gap-y-2 text-sm">
            <label className="flex items-center gap-2"><input type="checkbox" checked={f.mostrarDescricoes} onChange={(e) => mudar('mostrarDescricoes', e.target.checked)} /> Descrições</label>
            <label className="flex items-center gap-2"><input type="checkbox" checked={f.mostrarFotografias} onChange={(e) => mudar('mostrarFotografias', e.target.checked)} /> Fotografias</label>
            <label className="flex items-center gap-2"><input type="checkbox" checked={f.esconderIndisponiveis} onChange={(e) => mudar('esconderIndisponiveis', e.target.checked)} /> Esconder os esgotados</label>
            <label className="flex items-center gap-2"><input type="checkbox" checked={f.letraGrande} onChange={(e) => mudar('letraGrande', e.target.checked)} /> Letra maior</label>
            <label className="flex items-center gap-2" title="Encolhe um pouco a letra para caber em menos páginas, ou aumenta-a quando sobra espaço na folha">
              <input type="checkbox" checked={f.ajustarPagina} onChange={(e) => mudar('ajustarPagina', e.target.checked)} /> Ajustar à página
            </label>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <div>
              <label htmlFor="mnCor" className="rotulo">Cor de destaque</label>
              <div className="flex items-center gap-2">
                <input id="mnCor" type="color" className="h-11 w-14 cursor-pointer rounded-lg border border-slate-300 bg-superficie p-1"
                  value={(f.corDestaque ?? ESTILOS[f.modelo].destaque).toLowerCase()} onChange={(e) => mudar('corDestaque', e.target.value.toUpperCase())} />
                {f.corDestaque
                  ? <button type="button" className="btn-secundario" onClick={() => mudar('corDestaque', null)}>Cor do modelo</button>
                  : <span className="text-sm text-slate-600">A do modelo</span>}
              </div>
            </div>
            <PratosDoDia escolhidos={f.pratosDoDia} produtos={produtos.dados ?? []} mudar={(v) => mudar('pratosDoDia', v)} />
          </div>
          <div><label htmlFor="mnRodape" className="rotulo">Nota no fim (opcional)</label>
            <input id="mnRodape" className="campo" maxLength={300} value={f.rodape} onChange={(e) => mudar('rodape', e.target.value)} /></div>

          <div className="space-y-2 rounded-lg border border-slate-200 p-3">
            <label className="flex items-start gap-2 text-sm">
              <input type="checkbox" className="mt-1" checked={f.publico} onChange={(e) => mudar('publico', e.target.checked)} />
              <span><span className="font-medium">Página pública (QR e televisor)</span><br />
                <span className="text-slate-600">Qualquer pessoa com o endereço do menu o vê, sem iniciar sessão: só o que está neste menu.</span></span>
            </label>
            <label className={`flex items-center gap-2 text-sm ${f.publico ? '' : 'text-slate-400'}`}>
              <input type="checkbox" disabled={!f.publico} checked={f.publico && f.mostrarQr} onChange={(e) => mudar('mostrarQr', e.target.checked)} /> Imprimir o QR no fim do menu
            </label>
            {f.publico && f.mostrarQr && !menu && <p className="text-xs text-slate-600">O QR aparece depois de gravar o menu.</p>}
          </div>

          <div>
            <p className="rotulo">Categorias e produtos que aparecem</p>
            {categorias.erro && <Alerta tipo="erro">{categorias.erro}</Alerta>}
            {!categorias.dados && !categorias.erro && <Carregando />}
            {categorias.dados && (
              <ArvoreCategorias categorias={categorias.dados} produtos={produtos.dados} escolhidas={f.categorias} ocultos={f.produtosOcultos}
                aoEscolher={(c) => mudar('categorias', c)} aoOcultar={(p) => mudar('produtosOcultos', p)} />
            )}
          </div>
        </div>

        <div className="lg:sticky lg:top-0 lg:self-start">
          <p className="rotulo">Pré-visualização</p>
          {erroPrevia && <Alerta tipo="erro">{erroPrevia}</Alerta>}
          {!previa && !erroPrevia && <Carregando />}
          {previa && <Previa menu={previa} />}
        </div>
      </div>
    </Modal>
  )
}

/** Cor da amostra de cada modelo nos botões de escolha. */
const AMOSTRA: Record<ModeloMenu, string> = {
  Classico: '#FBF7EE', Escuro: '#1E1E1C', Fotografias: 'linear-gradient(90deg,#F0997B 0 33%,#FAC775 33% 66%,#97C459 66%)', Cafe: '#FBEAF0', Ecra: '#444441',
  Minimalista: 'linear-gradient(#FFFFFF 0 45%,#2C2C2A 45% 50%,#FFFFFF 50%)', Giz: '#2B3A2E', Costa: 'linear-gradient(#185FA5 0 40%,#E6F1FB 40% 80%,#FAC775 80%)',
  Rustico: '#D9C3A0', Jornal: 'repeating-linear-gradient(90deg,#FFFFFF 0 30%,#888780 30% 32%)', Triptico: 'linear-gradient(90deg,#F1EFE8 0 66%,#993C1D 66%)',
  BarraLateral: 'linear-gradient(90deg,#0F6E56 0 28%,#FFFFFF 28%)', ListaPrecos: 'repeating-linear-gradient(#FFFFFF 0 4px,#F1EFE8 4px 8px)',
  FotosLista: 'radial-gradient(circle at 25% 50%,#D85A30 0 18%,#FFFDF8 19%)', Gourmet: 'linear-gradient(#1F1B2D 0 46%,#C9A45C 46% 52%,#1F1B2D 52%)',
  Capulana: 'linear-gradient(#D85A30 0 15%,#0F6E56 15% 25%,#FAEEDA 25% 75%,#EF9F27 75% 85%,#D85A30 85%)', Bistro: 'linear-gradient(#993C1D 0 22%,#FFFFFF 22% 78%,#993C1D 78%)',
}

/** O menu reduzido à largura do painel (a folha tem a largura real do papel). */
function Previa({ menu }: { menu: MenuGerado }) {
  const caixa = useRef<HTMLDivElement>(null)
  const [largura, setLargura] = useState(480)
  useEffect(() => {
    const el = caixa.current
    if (!el) return
    const o = new ResizeObserver(([e]) => setLargura(e.contentRect.width))
    o.observe(el)
    return () => o.disconnect()
  }, [])
  // Largura da folha em píxeis (96 ppp), para reduzir a pré-visualização à largura do painel.
  const folha = Math.round(dimensoesFolha(menu.papel, menu.modelo)[0] * 96 / 25.4)
  return (
    <div ref={caixa} className="max-h-[75vh] overflow-auto rounded-lg border border-slate-200" data-testid="previa-menu">
      <div style={{ width: folha, zoom: Math.min(1, largura / folha) }}>
        <MenuVisual menu={menu} paginado />
      </div>
    </div>
  )
}

function ArvoreCategorias({ categorias, produtos, escolhidas, ocultos, aoEscolher, aoOcultar }: {
  categorias: Categoria[]
  produtos: Produto[] | null
  escolhidas: number[]
  ocultos: number[]
  aoEscolher: (c: number[]) => void
  aoOcultar: (p: number[]) => void
}) {
  const [abertas, setAbertas] = useState<number[]>([])
  const visiveis = useMemo(() => categoriasVisiveis(categorias, escolhidas), [categorias, escolhidas])
  const porCategoria = useMemo(() => {
    const m = new Map<number, Produto[]>()
    for (const p of produtos ?? []) m.set(p.categoriaId, [...(m.get(p.categoriaId) ?? []), p])
    return m
  }, [produtos])
  const filhas = (pai: number | null) => categorias.filter((c) => c.categoriaPaiId === pai).sort((a, b) => a.ordem - b.ordem || a.nome.localeCompare(b.nome))
  const todas = () => aoEscolher(categorias.filter((c) => !c.ocultaNoPos).map((c) => c.id))

  const no = (c: Categoria, nivel: number): ReactNode => {
    const lista = porCategoria.get(c.id) ?? []
    const dentro = lista.filter((p) => !ocultos.includes(p.id)).length
    const aberta = abertas.includes(c.id)
    const marcada = escolhidas.includes(c.id)
    return (
      <li key={c.id}>
        <div className="flex items-center gap-2 py-1" style={{ paddingLeft: nivel * 20 }}>
          <button type="button" className="rounded p-0.5 text-slate-500 hover:bg-slate-100 disabled:invisible" disabled={lista.length === 0}
            aria-label={aberta ? `Fechar os produtos de ${c.nome}` : `Ver os produtos de ${c.nome}`} aria-expanded={aberta}
            onClick={() => setAbertas((a) => (aberta ? a.filter((x) => x !== c.id) : [...a, c.id]))}>
            {aberta ? <ChevronDown className="h-4 w-4" aria-hidden /> : <ChevronRight className="h-4 w-4" aria-hidden />}
          </button>
          <label className={`flex items-center gap-2 text-sm ${marcada && !visiveis.has(c.id) ? 'text-slate-400' : ''}`}>
            <input type="checkbox" checked={marcada} onChange={(e) => aoEscolher(alternarCategoria(categorias, escolhidas, c.id, e.target.checked))} />
            <span className={nivel === 0 ? 'font-medium' : ''}>{c.nome}</span>
          </label>
          {produtos && lista.length > 0 && <span className="text-xs text-slate-500">{dentro} de {lista.length}</span>}
          {c.ocultaNoPos && <Etiqueta cor="cinza">Só stock</Etiqueta>}
        </div>
        {aberta && (
          <ul style={{ paddingLeft: nivel * 20 + 52 }}>
            {lista.map((p) => (
              <li key={p.id} className="py-0.5">
                <label className={`flex items-center gap-2 text-sm ${ocultos.includes(p.id) ? 'text-slate-400 line-through' : 'text-slate-700'}`}>
                  <input type="checkbox" checked={!ocultos.includes(p.id)}
                    onChange={(e) => aoOcultar(e.target.checked ? ocultos.filter((x) => x !== p.id) : [...ocultos, p.id])} />
                  {p.nome}{!p.disponivel && <span className="text-xs text-amber-700">(esgotado)</span>}
                </label>
              </li>
            ))}
          </ul>
        )}
        {filhas(c.id).length > 0 && <ul>{filhas(c.id).map((f) => no(f, nivel + 1))}</ul>}
      </li>
    )
  }

  return (
    <div className="rounded-lg border border-slate-200">
      <div className="flex flex-wrap gap-2 border-b border-slate-200 p-2 text-sm">
        <button type="button" className="btn-secundario" onClick={todas}>Marcar todas</button>
        <button type="button" className="btn-secundario" onClick={() => aoEscolher([])}>Desmarcar todas</button>
        {!produtos && <span className="flex items-center gap-1 text-slate-500"><Loader2 className="h-4 w-4 animate-spin" aria-hidden /> A carregar os produtos…</span>}
      </div>
      {categorias.length === 0
        ? <p className="p-3 text-sm text-slate-600">Ainda não há categorias. Crie-as no separador «Categorias».</p>
        : <ul className="max-h-96 overflow-auto p-2">{filhas(null).map((c) => no(c, 0))}</ul>}
    </div>
  )
}

/** QR do endereço público do menu, para imprimir e pôr nas mesas; trocar o endereço invalida os QR antigos. */
function JanelaQr({ menu, podeGerir, aoFechar }: { menu: Menu; podeGerir: boolean; aoFechar: (mudou?: boolean) => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [chave, setChave] = useState(menu.chavePublica)
  const [confirmar, setConfirmar] = useState(false)
  const [mudou, setMudou] = useState(false)
  const endereco = enderecoPublico(chave)
  const svg = svgQr(endereco, '100%')

  const imprimir = () => {
    const janela = window.open('', '_blank', 'width=600,height=750')
    if (!janela) return avisos.erro('O navegador bloqueou a janela de impressão. Permita janelas deste endereço.')
    janela.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>QR ${escapar(menu.nome)}</title>
      <style>body{font-family:"Segoe UI",system-ui,sans-serif;text-align:center;margin:0;padding:24px}div{width:60mm;margin:12mm auto 4mm}p{margin:4px 0}</style>
      </head><body><p style="font-size:20px;font-weight:600">${escapar(menu.nome)}</p><div>${svg}</div><p>Leia o QR para ver o menu no telemóvel.</p>
      <script>window.onload=function(){window.print()}</script></body></html>`)
    janela.document.close()
  }

  const copiar = async () => {
    try {
      await navigator.clipboard.writeText(endereco)
      avisos.sucesso('Endereço copiado.')
    } catch {
      avisos.erro('Não foi possível copiar. Seleccione o endereço e copie-o à mão.')
    }
  }

  const trocar = async () => {
    try {
      const novo = await api.post<Menu>(`/api/menus/${menu.id}/nova-chave`)
      setChave(novo.chavePublica)
      setMudou(true)
      setConfirmar(false)
      avisos.sucesso('Endereço trocado. Imprima de novo o QR: os antigos já não abrem o menu.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    }
  }

  return (
    <Modal titulo={`QR do menu ${menu.nome}`} aoFechar={() => aoFechar(mudou)}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar(mudou)}>Fechar</button>
        <button type="button" className="btn-primario" onClick={imprimir}><Printer className="h-4 w-4" aria-hidden /> Imprimir QR</button>
      </>}>
      <div className="space-y-3 text-center">
        <div className="tema-claro mx-auto w-56 rounded-lg bg-white p-2" dangerouslySetInnerHTML={{ __html: svg }} role="img" aria-label="QR do menu" />
        <p className="break-all text-sm text-slate-700">{endereco}</p>
        <div className="flex flex-wrap justify-center gap-2">
          <button type="button" className="btn-secundario" onClick={() => void copiar()}><Copy className="h-4 w-4" aria-hidden /> Copiar endereço</button>
          <a className="btn-secundario" href={endereco} target="_blank" rel="noreferrer"><ExternalLink className="h-4 w-4" aria-hidden /> Abrir</a>
          {podeGerir && (
            <button type="button" className="btn-secundario" disabled={!podeGravar} onClick={() => setConfirmar(true)}>
              <RefreshCw className="h-4 w-4" aria-hidden /> Trocar endereço
            </button>
          )}
        </div>
        <p className="text-xs text-slate-600">O telemóvel tem de estar na rede do restaurante (Wi-Fi) para abrir o endereço.</p>
      </div>
      {confirmar && (
        <Confirmacao titulo="Trocar o endereço do menu?" mensagem="Os QR já impressos deixam de abrir o menu. Terá de imprimir os novos."
          textoConfirmar="Trocar" aoConfirmar={() => void trocar()} aoCancelar={() => setConfirmar(false)} />
      )}
    </Modal>
  )
}

function escapar(s: string) {
  return s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!)
}

/** Pratos do dia do menu: a lista pela ordem (subir, descer, tirar) e uma lista para acrescentar mais, até ao máximo. */
function PratosDoDia({ escolhidos, produtos, mudar }: { escolhidos: number[]; produtos: Produto[]; mudar: (v: number[]) => void }) {
  const nome = (id: number) => produtos.find((p) => p.id === id)?.nome ?? `Produto ${id}`
  const mover = (i: number, d: number) => {
    const v = [...escolhidos]
    ;[v[i], v[i + d]] = [v[i + d], v[i]]
    mudar(v)
  }
  const livres = [...produtos].filter((p) => !escolhidos.includes(p.id)).sort((a, b) => a.nome.localeCompare(b.nome, 'pt'))
  return (
    <div>
      <label htmlFor="mnPrato" className="rotulo">Pratos do dia (opcional)</label>
      {escolhidos.length > 0 && (
        <ol className="mb-2 space-y-1" aria-label="Pratos do dia escolhidos">
          {escolhidos.map((id, i) => (
            <li key={id} className="flex items-center gap-1 rounded-lg border border-slate-200 px-2 py-1 text-sm">
              <span className="min-w-0 flex-1 truncate">{nome(id)}</span>
              <button type="button" className="rounded p-1 hover:bg-slate-100 disabled:opacity-30" disabled={i === 0} onClick={() => mover(i, -1)} aria-label={`Subir ${nome(id)}`} title="Subir">
                <ArrowUp className="h-4 w-4" aria-hidden /></button>
              <button type="button" className="rounded p-1 hover:bg-slate-100 disabled:opacity-30" disabled={i === escolhidos.length - 1} onClick={() => mover(i, 1)} aria-label={`Descer ${nome(id)}`} title="Descer">
                <ArrowDown className="h-4 w-4" aria-hidden /></button>
              <button type="button" className="rounded p-1 text-red-700 hover:bg-red-50" onClick={() => mudar(escolhidos.filter((x) => x !== id))} aria-label={`Tirar ${nome(id)}`} title="Tirar">
                <X className="h-4 w-4" aria-hidden /></button>
            </li>
          ))}
        </ol>
      )}
      {escolhidos.length < MAX_PRATOS
        ? (
          <select id="mnPrato" className="campo" value="" onChange={(e) => e.target.value && mudar([...escolhidos, Number(e.target.value)])}>
            <option value="">{escolhidos.length === 0 ? 'Sem prato do dia' : '+ Acrescentar prato'}</option>
            {livres.map((p) => <option key={p.id} value={p.id}>{p.nome}</option>)}
          </select>
        )
        : <p className="text-sm text-slate-600">No máximo {MAX_PRATOS} pratos do dia.</p>}
    </div>
  )
}
