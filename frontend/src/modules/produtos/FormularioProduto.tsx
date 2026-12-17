import { BotaoCamara } from '../../components/BotaoCamara'
import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Barcode, Boxes, Loader2 } from 'lucide-react'
import { api, ErroApi } from '../../api/cliente'
import { Alerta, ErroCampo, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useDados } from '../../hooks/useDados'
import type { Armazem, Categoria, ImpressoraTalao, Produto, TabelaPreco, TaxaImposto, TipoProduto, Unidade } from '../../types/api'
import { SeletorImagem } from './SeletorImagem'
import { ConversaoUnidade } from '../stock/ConversaoUnidade'
import { unidadePadrao } from '../stock/comum'

const valorMonetario = (rotulo: string) =>
  z.coerce
    .number({ error: `${rotulo}: valor inválido.` })
    .min(0, `${rotulo} tem de ser zero ou positivo.`)
    .max(999_999_999, `${rotulo} demasiado alto.`)
    .refine((v) => Number.isInteger(Math.round(v * 100)) && Math.abs(v * 100 - Math.round(v * 100)) < 1e-6, `${rotulo}: no máximo 2 casas decimais.`)

/** Número opcional do stock inicial (aceita vírgula decimal). */
const numeroTexto = (v: string) => Number(v.replace(',', '.'))

const esquema = z.object({
  codigo: z.string().trim().min(1, 'Indique o código interno.').max(30, 'Máximo 30 caracteres.').regex(/^[A-Za-z0-9._-]+$/, 'Só letras, algarismos e . _ -'),
  codigoBarras: z.string().trim().max(50, 'Máximo 50 caracteres.').regex(/^[0-9A-Za-z-]*$/, 'Código de barras inválido.'),
  nome: z.string().trim().min(1, 'Indique o nome do produto.').max(150, 'Máximo 150 caracteres.'),
  descricao: z.string().max(1000, 'Máximo 1000 caracteres.'),
  categoriaId: z.coerce.number().min(1, 'Seleccione a categoria.'),
  tipo: z.enum(['Restaurante', 'Bar', 'Outro']),
  precoVenda: valorMonetario('O preço'),
  custo: valorMonetario('O custo'),
  taxaImpostoId: z.string(),
  impressoraId: z.string(),
  unidadeMedidaId: z.string().min(1, 'Seleccione a unidade.'),
  armazemId: z.string(),
  pedeQuantidade: z.enum(['nao', 'sim']),
  pedePreco: z.enum(['nao', 'sim']),
  codigoBalanca: z.string().trim().regex(/^\d{0,6}$/, 'Número de 1 a 999999.').refine((v) => v === '' || Number(v) >= 1, 'Número de 1 a 999999.'),
  enviaCozinha: z.boolean(),
  disponivel: z.boolean(),
  controlarStock: z.boolean(),
  stockQuantidade: z.string(),
  stockCusto: z.string(),
  stockMinimo: z.string(),
}).superRefine((d, ctx) => {
  if (!d.controlarStock) return
  const verificar = (campo: 'stockQuantidade' | 'stockCusto' | 'stockMinimo', rotulo: string, casas: number) => {
    const v = numeroTexto(d[campo] || '0')
    if (!Number.isFinite(v) || v < 0) ctx.addIssue({ code: 'custom', path: [campo], message: `${rotulo}: valor inválido.` })
    else if (Math.abs(v * 10 ** casas - Math.round(v * 10 ** casas)) > 1e-6) ctx.addIssue({ code: 'custom', path: [campo], message: `${rotulo}: no máximo ${casas} casas decimais.` })
  }
  verificar('stockQuantidade', 'Quantidade', 3)
  verificar('stockCusto', 'Custo', 2)
  verificar('stockMinimo', 'Mínimo', 3)
})
type Dados = z.infer<typeof esquema>

/** Impressora que a categoria (ou a sua principal) define, para mostrar na opção «Da categoria». */
function impressoraDaCategoria(id: number, categorias: Categoria[]) {
  const c = categorias.find((x) => x.id === id)
  if (!c) return null
  return c.impressoraNome ?? categorias.find((p) => p.id === c.categoriaPaiId)?.impressoraNome ?? null
}

export function FormularioProduto({
  produto,
  categorias,
  taxas,
  podeAlterarPreco,
  podeLancarStock,
  aoFechar,
  aoGuardar,
  aoCriar,
}: {
  produto?: Produto
  categorias: Categoria[]
  taxas: TaxaImposto[]
  podeAlterarPreco: boolean
  podeLancarStock: boolean
  aoFechar: () => void
  /** Produto existente gravado (a ficha fecha). */
  aoGuardar: () => void
  /** Produto novo criado (a ficha fica aberta para o seguinte). */
  aoCriar?: () => void
}) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const [erro, setErro] = useState<string | null>(null)
  const [imagemUrl, setImagemUrl] = useState<string | null>(produto?.imagemUrl ?? null)
  const impressoras = useDados(() => api.get<ImpressoraTalao[]>('/api/catalogo/impressoras'), [])
  const unidades = useDados(() => api.get<Unidade[]>('/api/stock/unidades'), [])
  const armazens = useDados(() => api.get<Armazem[]>('/api/stock/armazens'), [])
  // Preços por tabela de preço (vazio = preço normal).
  const tabelas = useDados(() => api.get<TabelaPreco[]>('/api/tabelas-preco'), [])
  const [precosTabela, setPrecosTabela] = useState<Record<number, string>>(
    () => Object.fromEntries((produto?.precos ?? []).map((p) => [p.tabelaPrecoId, String(p.preco)])))
  const { register, handleSubmit, formState, setError, setValue, watch, getValues, reset, setFocus } = useForm<z.input<typeof esquema>, unknown, Dados>({
    resolver: zodResolver(esquema),
    defaultValues: {
      codigo: produto?.codigo ?? '',
      codigoBarras: produto?.codigoBarras ?? '',
      nome: produto?.nome ?? '',
      descricao: produto?.descricao ?? '',
      categoriaId: produto?.categoriaId ?? 0,
      tipo: produto?.tipo ?? 'Restaurante',
      precoVenda: produto?.precoVenda ?? 0,
      custo: produto?.custo ?? 0,
      taxaImpostoId: produto?.taxaImpostoId?.toString() ?? '',
      impressoraId: produto?.impressoraId?.toString() ?? '',
      unidadeMedidaId: produto?.unidadeMedidaId?.toString() ?? '',
      armazemId: produto?.armazemId?.toString() ?? '',
      pedeQuantidade: produto?.pedeQuantidade ? 'sim' : 'nao',
      pedePreco: produto?.pedePreco ? 'sim' : 'nao',
      codigoBalanca: produto?.codigoBalanca?.toString() ?? '',
      enviaCozinha: produto?.enviaCozinha ?? true,
      disponivel: produto?.disponivel ?? true,
      controlarStock: produto?.controlaStock ?? true,
      stockQuantidade: '',
      stockCusto: '',
      stockMinimo: '',
    },
  })

  // Código de barras gerado no servidor (EAN-13 interno, livre); só se grava ao guardar o produto.
  const codigoBarras = watch('codigoBarras') ?? ''
  const [aGerarBarras, setAGerarBarras] = useState(false)
  const [erroBarras, setErroBarras] = useState<string | null>(null)
  const gerarCodigoBarras = async () => {
    setErroBarras(null)
    setAGerarBarras(true)
    try {
      const r = await api.get<{ codigoBarras: string }>('/api/produtos/gerar-codigo-barras')
      setValue('codigoBarras', r.codigoBarras, { shouldDirty: true, shouldValidate: true })
    } catch (e) {
      setErroBarras(e instanceof Error ? e.message : 'Não foi possível gerar o código de barras.')
    } finally {
      setAGerarBarras(false)
    }
  }

  // Sugestão de código para produtos novos (pode ser alterada); de novo depois de cada produto criado.
  const sugerirCodigo = () =>
    api
      .get<{ codigo: string }>('/api/produtos/sugerir-codigo')
      .then((r) => setValue('codigo', r.codigo))
      .catch(() => undefined)
  useEffect(() => {
    if (!produto) void sugerirCodigo()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [produto])
  /** Produtos criados nesta ficha (a ficha fica aberta para o seguinte). */
  const [criados, setCriados] = useState(0)

  // Produto novo, ou antigo sem unidade: começa na unidade padrão («Unidade»).
  useEffect(() => {
    if (unidades.dados && !watch('unidadeMedidaId')) {
      const padrao = unidadePadrao(unidades.dados)
      if (padrao) setValue('unidadeMedidaId', String(padrao.id))
    }
  }, [unidades.dados, watch, setValue])
  // Mudança de unidade de um produto com stock: quanto vale 1 unidade antiga na nova (entre tipos diferentes).
  const [factorUnidade, setFactorUnidade] = useState('')
  const unidadeEscolhida = Number(watch('unidadeMedidaId')) || null

  const precoBloqueado = Boolean(produto) && !podeAlterarPreco
  const categoriasDisponiveis = categorias.filter((c) => c.activo || c.id === produto?.categoriaId)
  // Categorias principais seguidas das suas subcategorias, para a lista ficar agrupada.
  const ordenadas = categoriasDisponiveis.filter((c) => !c.categoriaPaiId)
    .flatMap((p) => [p, ...categoriasDisponiveis.filter((f) => f.categoriaPaiId === p.id)])
    .concat(categoriasDisponiveis.filter((c) => c.categoriaPaiId && !categoriasDisponiveis.some((p) => p.id === c.categoriaPaiId)))
  const categoriaId = Number(watch('categoriaId'))
  const daCategoria = impressoraDaCategoria(categoriaId, categorias)
  const controlarStock = watch('controlarStock')
  const nome = watch('nome')

  const submeter = handleSubmit(async (d) => {
    setErro(null)
    const { controlarStock: comStock, stockQuantidade, stockCusto, stockMinimo, unidadeMedidaId, armazemId, pedeQuantidade, pedePreco, ...resto } = d
    const lancarStock = !produto && comStock && podeLancarStock && numeroTexto(stockQuantidade || '0') > 0
    const corpo = {
      ...resto,
      codigoBarras: d.codigoBarras || null,
      descricao: d.descricao || null,
      imagemUrl,
      taxaImpostoId: d.taxaImpostoId ? Number(d.taxaImpostoId) : null,
      impressoraId: d.impressoraId ? Number(d.impressoraId) : null,
      tipo: d.tipo as TipoProduto,
      rowVersion: produto?.rowVersion ?? null,
      controlaStock: comStock,
      unidadeMedidaId: Number(unidadeMedidaId),
      factorUnidade: produto?.unidadeMedidaId && Number(unidadeMedidaId) !== produto.unidadeMedidaId && factorUnidade.trim() ? numeroTexto(factorUnidade) : null,
      armazemId: armazemId ? Number(armazemId) : null,
      pedeQuantidade: pedeQuantidade === 'sim',
      pedePreco: pedePreco === 'sim',
      codigoBalanca: d.codigoBalanca ? Number(d.codigoBalanca) : null,
      precos: tabelas.dados
        ? tabelas.dados.map((t) => ({ tabelaPrecoId: t.id, preco: (precosTabela[t.id] ?? '').trim() ? numeroTexto(precosTabela[t.id]) : null }))
        : null,
      stockInicial: lancarStock
        ? { quantidade: numeroTexto(stockQuantidade || '0'), custoUnitario: numeroTexto(stockCusto || '0'), stockMinimo: numeroTexto(stockMinimo || '0'), armazemId: null }
        : null,
    }
    try {
      if (produto) {
        await api.put(`/api/produtos/${produto.id}`, corpo)
        avisos.sucesso('Produto actualizado.')
        aoGuardar()
        return
      }
      await api.post('/api/produtos', corpo)
      avisos.sucesso(`«${d.nome}» ${lancarStock ? 'criado com o stock inicial' : 'criado'}. A ficha continua aberta para o produto seguinte.`)
      // Produto novo: a ficha fica aberta com a categoria, o tipo, o imposto e as outras escolhas; limpa-se o que é de cada produto.
      reset({
        ...getValues(),
        codigo: '', codigoBarras: '', nome: '', descricao: '', precoVenda: 0, custo: 0, codigoBalanca: '',
        stockQuantidade: '', stockCusto: '', stockMinimo: '',
      })
      setImagemUrl(null)
      setPrecosTabela({})
      setCriados((n) => n + 1)
      void sugerirCodigo()
      window.setTimeout(() => setFocus('nome'), 0)
      aoCriar?.()
    } catch (e) {
      if (e instanceof ErroApi) {
        // Mensagem no campo e cursor no primeiro campo com erro (ex.: a unidade).
        Object.entries(e.erros).forEach(([campo, mensagens], i) => setError(campo as keyof Dados, { message: mensagens[0] }, { shouldFocus: i === 0 }))
        // A conversão da unidade não está registada no formulário: o cursor vai para ela à mão.
        if (Object.keys(e.erros)[0] === 'factorUnidade') window.setTimeout(() => document.getElementById('factorUnidade')?.focus(), 0)
        setErro(e.estado === 409 && e.message.includes('alterado por outro') ? `${e.message} Feche o formulário e abra-o de novo.` : e.message)
      } else setErro('Não foi possível guardar o produto.')
    }
  })

  const campo = (nome: keyof Dados) => `campo ${formState.errors[nome] ? 'campo-erro' : ''}`

  return (
    <Modal
      titulo={produto ? `Editar ${produto.nome}` : 'Novo produto'}
      aoFechar={aoFechar}
      largura="max-w-3xl"
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>{criados > 0 ? 'Fechar' : 'Cancelar'}</button>
          <button type="submit" form="form-produto" className="btn-primario" disabled={formState.isSubmitting || !podeGravar}>
            {formState.isSubmitting && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            Guardar
          </button>
        </>
      }
    >
      <form id="form-produto" onSubmit={submeter} noValidate className="grid gap-4 sm:grid-cols-2">
        {erro && (
          <div className="sm:col-span-2">
            <Alerta tipo="erro">{erro}</Alerta>
          </div>
        )}
        <div>
          <label htmlFor="codigo" className="rotulo">Código interno</label>
          <input id="codigo" className={campo('codigo')} {...register('codigo')} />
          <ErroCampo mensagem={formState.errors.codigo?.message} />
        </div>
        <div>
          <label htmlFor="codigoBarras" className="rotulo">Código de barras (opcional)</label>
          <div className="flex gap-2">
            <input id="codigoBarras" className={campo('codigoBarras')} {...register('codigoBarras')} />
            <BotaoCamara rotulo="Ler o código de barras com a câmara" desactivado={!podeGravar}
              aoLer={(c) => setValue('codigoBarras', c, { shouldDirty: true, shouldValidate: true })} />
            <button type="button" className="btn-secundario shrink-0" onClick={() => void gerarCodigoBarras()}
              disabled={aGerarBarras || !podeGravar || !!codigoBarras.trim()}
              title={codigoBarras.trim() ? 'O produto já tem código de barras' : 'Gerar um código de barras EAN-13 interno'}>
              {aGerarBarras ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <Barcode className="h-4 w-4" aria-hidden />} Gerar
            </button>
          </div>
          <ErroCampo mensagem={formState.errors.codigoBarras?.message ?? erroBarras ?? undefined} />
        </div>
        <div className="sm:col-span-2">
          <label htmlFor="nome" className="rotulo">Nome</label>
          <input id="nome" className={campo('nome')} {...register('nome')} />
          <ErroCampo mensagem={formState.errors.nome?.message} />
        </div>
        <div>
          <label htmlFor="categoriaId" className="rotulo">Categoria</label>
          <select id="categoriaId" className={campo('categoriaId')} {...register('categoriaId')}>
            <option value={0}>Seleccione…</option>
            {ordenadas.map((c) => (
              <option key={c.id} value={c.id}>
                {c.categoriaPaiNome ? `${c.categoriaPaiNome} › ${c.nome}` : c.nome}
              </option>
            ))}
          </select>
          <ErroCampo mensagem={formState.errors.categoriaId?.message} />
        </div>
        <div>
          <label htmlFor="tipo" className="rotulo">Tipo</label>
          <select id="tipo" className={campo('tipo')} {...register('tipo')}>
            <option value="Restaurante">Restaurante</option>
            <option value="Bar">Bar</option>
            <option value="Outro">Outro</option>
          </select>
        </div>
        <div>
          <label htmlFor="precoVenda" className="rotulo">Preço de venda (MT, impostos incluídos)</label>
          <input id="precoVenda" type="number" step="0.01" min="0" inputMode="decimal" className={`${campo('precoVenda')} read-only:bg-slate-100`} readOnly={precoBloqueado} {...register('precoVenda')} />
          <ErroCampo mensagem={formState.errors.precoVenda?.message} />
          {precoBloqueado && <p className="mt-1 text-xs text-slate-500">Não tem permissão para alterar preços.</p>}
        </div>
        <div>
          <label htmlFor="custo" className="rotulo">Custo de referência (MT)</label>
          <input id="custo" type="number" step="0.01" min="0" inputMode="decimal" className={campo('custo')} {...register('custo')} />
          <ErroCampo mensagem={formState.errors.custo?.message} />
        </div>
        <div>
          <label htmlFor="taxaImpostoId" className="rotulo">Imposto</label>
          <select id="taxaImpostoId" className={campo('taxaImpostoId')} {...register('taxaImpostoId')}>
            <option value="">Sem imposto definido</option>
            {taxas.filter((t) => t.activo || t.id === produto?.taxaImpostoId).map((t) => (
              <option key={t.id} value={t.id}>{t.nome}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor="impressoraId" className="rotulo">Impressora dos pedidos</label>
          <select id="impressoraId" className={campo('impressoraId')} {...register('impressoraId')}>
            <option value="">{daCategoria ? `Da categoria (${daCategoria})` : 'Da categoria (regras automáticas)'}</option>
            {impressoras.dados?.filter((i) => i.activo || String(i.id) === watch('impressoraId')).map((i) => (
              <option key={i.id} value={i.id}>{i.nome} ({i.funcao === 'Producao' ? 'outro centro' : i.funcao})</option>
            ))}
          </select>
        </div>

        <div>
          <label htmlFor="unidadeMedidaId" className="rotulo">Unidade</label>
          <select id="unidadeMedidaId" className={campo('unidadeMedidaId')} {...register('unidadeMedidaId')}>
            {!unidades.dados && <option value="">A carregar…</option>}
            {unidades.dados?.map((u) => <option key={u.id} value={u.id}>{u.nome} ({u.codigo})</option>)}
          </select>
          <ErroCampo mensagem={formState.errors.unidadeMedidaId?.message} />
        </div>
        <div>
          <label htmlFor="armazemId" className="rotulo">Armazém do produto</label>
          <select id="armazemId" className={campo('armazemId')} {...register('armazemId')}>
            <option value="">Armazém principal</option>
            {armazens.dados?.filter((a) => a.activo || String(a.id) === watch('armazemId')).map((a) => <option key={a.id} value={a.id}>{a.nome}</option>)}
          </select>
          <p className="mt-1 text-xs text-slate-500">Usado na baixa quando o centro de produção da categoria não define armazém.</p>
        </div>
        {produto?.unidadeMedidaId && controlarStock && (
          <ConversaoUnidade id="factorUnidade" antiga={unidades.dados?.find((u) => u.id === produto.unidadeMedidaId)}
            nova={unidades.dados?.find((u) => u.id === unidadeEscolhida)} valor={factorUnidade} aoMudar={setFactorUnidade}
            erro={Boolean((formState.errors as Record<string, unknown>).factorUnidade)} />
        )}
        <fieldset className="sm:col-span-2">
          <legend className="rotulo">Ao lançar no POS</legend>
          <div className="flex flex-wrap gap-x-6">
            <label className="flex min-h-11 items-center gap-2 text-sm"><input type="radio" value="nao" className="h-4 w-4" {...register('pedeQuantidade')} /> Lança directo (1 de cada vez)</label>
            <label className="flex min-h-11 items-center gap-2 text-sm"><input type="radio" value="sim" className="h-4 w-4" {...register('pedeQuantidade')} /> Pede a quantidade</label>
          </div>
          <p className="text-xs text-slate-500">Vendido a peso: unidade kg e «Pede a quantidade». Com balança no posto, o peso vem da balança.</p>
          <div className="mt-2 flex flex-wrap gap-x-6">
            <label className="flex min-h-11 items-center gap-2 text-sm"><input type="radio" value="nao" className="h-4 w-4" {...register('pedePreco')} /> Preço da ficha</label>
            <label className="flex min-h-11 items-center gap-2 text-sm"><input type="radio" value="sim" className="h-4 w-4" {...register('pedePreco')} /> Pede o preço ao lançar</label>
          </div>
          <p className="text-xs text-slate-500">Preço livre: o POS pede o preço (o da ficha fica como sugestão). Só quem tem a permissão «Indicar o preço ao lançar produtos de preço livre»; cada preço indicado fica na auditoria.</p>
        </fieldset>
        <div>
          <label htmlFor="codigoBalanca" className="rotulo">Código na balança (PLU, opcional)</label>
          <input id="codigoBalanca" inputMode="numeric" maxLength={6} className={campo('codigoBalanca')} {...register('codigoBalanca')} />
          <ErroCampo mensagem={formState.errors.codigoBalanca?.message} />
          <p className="mt-1 text-xs text-slate-500">O número deste produto na balança etiquetadora: ao ler a etiqueta no POS, o produto entra com o peso ou o preço dela.</p>
        </div>

        {!!tabelas.dados?.length && (
          <fieldset className="sm:col-span-2">
            <legend className="rotulo">Preços por tabela de preço (vazio = preço normal)</legend>
            <div className="grid gap-3 sm:grid-cols-3">
              {tabelas.dados.map((t) => (
                <div key={t.id}>
                  <label htmlFor={`precoTabela${t.id}`} className="text-sm text-slate-600">{t.nome}{t.retalho ? ' (retalho)' : ''}</label>
                  <input id={`precoTabela${t.id}`} className="campo" inputMode="decimal" disabled={precoBloqueado} placeholder="Preço normal"
                    value={precosTabela[t.id] ?? ''} onChange={(e) => setPrecosTabela((p) => ({ ...p, [t.id]: e.target.value }))} />
                </div>
              ))}
            </div>
            {precoBloqueado && <p className="mt-1 text-xs text-slate-500">Sem permissão para alterar preços.</p>}
          </fieldset>
        )}

        <div className="sm:col-span-2">
          <span className="rotulo">Imagem</span>
          <SeletorImagem valor={imagemUrl} aoMudar={setImagemUrl} sugestao={nome || 'produto'} desactivado={!podeGravar} />
        </div>

        <div className="sm:col-span-2">
          <label htmlFor="descricao" className="rotulo">Descrição (opcional)</label>
          <textarea id="descricao" rows={2} className={`${campo('descricao')} py-2`} {...register('descricao')} />
        </div>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" {...register('enviaCozinha')} />
          Mostrar no ecrã da cozinha (KDS)
        </label>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" {...register('disponivel')} />
          Disponível para venda
        </label>

        <fieldset className="rounded-lg border border-slate-200 p-3 sm:col-span-2">
          <legend className="px-1">
            <label className="flex items-center gap-2 text-sm font-medium">
              <input type="checkbox" className="h-4 w-4" {...register('controlarStock')} />
              <Boxes className="h-4 w-4 text-slate-500" aria-hidden /> Controlar stock deste produto
            </label>
          </legend>
          {!controlarStock ? (
            <p className="text-xs text-slate-500">As vendas deste produto não mexem no stock (ex.: serviços, taxas, couvert).</p>
          ) : produto ? (
            <p className="text-xs text-slate-500">
              O produto aparece no Stock, nos inventários e nos movimentos; cada venda baixa o stock (pela ficha técnica, ou 1 unidade por venda).
              Para corrigir quantidades use Stock → Ajuste ou um inventário.
            </p>
          ) : (
            <div className="grid gap-3 sm:grid-cols-3">
              {podeLancarStock && (
                <>
                  <div>
                    <label htmlFor="stockQuantidade" className="rotulo">Quantidade inicial (opcional)</label>
                    <input id="stockQuantidade" inputMode="decimal" className={campo('stockQuantidade')} placeholder="Ex.: 24" {...register('stockQuantidade')} />
                    <ErroCampo mensagem={formState.errors.stockQuantidade?.message} />
                  </div>
                  <div>
                    <label htmlFor="stockCusto" className="rotulo">Custo por unidade (MT, sem IVA)</label>
                    <input id="stockCusto" inputMode="decimal" className={campo('stockCusto')} placeholder="Ex.: 45,50" {...register('stockCusto')} />
                    <ErroCampo mensagem={formState.errors.stockCusto?.message} />
                  </div>
                  <div>
                    <label htmlFor="stockMinimo" className="rotulo">Stock mínimo (alerta)</label>
                    <input id="stockMinimo" inputMode="decimal" className={campo('stockMinimo')} placeholder="Ex.: 6" {...register('stockMinimo')} />
                    <ErroCampo mensagem={formState.errors.stockMinimo?.message} />
                  </div>
                </>
              )}
              <p className="text-xs text-slate-500 sm:col-span-3">
                É criado o artigo de stock com o mesmo código e a ficha técnica «1 venda = 1 unidade»: o produto aparece no Stock, nos inventários
                e nos movimentos. Sem quantidade inicial, as vendas não ficam bloqueadas (o stock pode ficar negativo até registar uma compra ou um
                inventário). Pratos confeccionados: defina depois a ficha técnica com os ingredientes (Stock → Fichas técnicas).
              </p>
            </div>
          )}
        </fieldset>
      </form>
    </Modal>
  )
}
