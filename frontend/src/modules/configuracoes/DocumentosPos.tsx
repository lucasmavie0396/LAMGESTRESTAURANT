import { useEffect, useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { Configuracao, Impressora, TabelaPreco } from '../../types/api'
import { CampoQr } from './QrPagamento'

interface Opcao { chave: string; rotulo: string; ajuda?: string }

const FECHO: Opcao[] = [
  { chave: 'impressao.fecho-automatico', rotulo: 'Imprimir o fecho automaticamente ao fechar', ajuda: 'O fecho de caixa e o fecho do dia saem logo na impressora de caixa do terminal (sem ela, abre a janela de impressão). O botão «Imprimir» continua para segundas vias.' },
  { chave: 'impressao.fecho-produtos', rotulo: 'Imprimir os produtos vendidos no fecho de caixa', ajuda: 'Lista por categoria, com quantidades e valores, no fim do documento do fecho de caixa.' },
  { chave: 'impressao.fecho-dia-produtos', rotulo: 'Mostrar os produtos vendidos no fecho do dia', ajuda: 'Lista por categoria, com quantidades e valores, no ecrã e no documento do fecho do dia. Desligado: deixa de aparecer, também nas segundas vias; os produtos continuam gravados e no relatório de produtos vendidos.' },
  { chave: 'impressao.fecho-por-posto', rotulo: 'Mostrar as vendas por posto no fecho do dia', ajuda: 'Total e número de pedidos de cada posto (o terminal do caixa onde a conta foi paga), no ecrã e no documento do fecho do dia.' },
  { chave: 'impressao.fecho-por-zona', rotulo: 'Mostrar as vendas por zona nos fechos', ajuda: 'Total e número de pedidos de cada zona de mesas (balcão, take away e delivery aparecem como «Sem mesa»), no fecho do dia e no fecho de caixa.' },
  { chave: 'impressao.fecho-contagem-cega', rotulo: 'Imprimir contagem cega', ajuda: 'O documento do fecho mostra só o valor contado, sem recebimentos, valor esperado nem diferença.' },
  { chave: 'caixa.exigir-dia', rotulo: 'Exigir «Abrir Dia» para abrir os caixas e vender', ajuda: 'Menu Caixa: o gerente abre o dia antes dos caixas e, no fim, «Fechar Dia» junta todos os caixas num só fecho. Sem dia aberto não se abrem mesas nem pedidos.' },
  { chave: 'caixa.sessao-por-posto', rotulo: 'Um caixa por posto, partilhado pelos operadores', ajuda: 'Ligado: o primeiro a abrir o caixa num posto abre-o para todos; os outros operadores desse posto recebem nele e qualquer um pode fechá-lo. Desligado: cada operador abre e fecha o seu caixa. Só se muda com todos os caixas fechados.' },
  { chave: 'caixa.fechar-dia-contas-abertas', rotulo: 'Permitir fechar o dia com pedidos sem mesa abertos', ajuda: 'Ligado: os pedidos sem mesa ainda abertos (take away, entregas) transitam para o dia seguinte e saem listados no fecho. Desligado: têm de ser pagos ou cancelados antes de «Fechar Dia».' },
  { chave: 'caixa.fechar-dia-mesas-abertas', rotulo: 'Permitir fechar o dia com mesas abertas', ajuda: 'Ligado: as mesas abertas passam para o dia seguinte, com os produtos que já têm, depois de quem fecha confirmar; saem listadas no fecho e a venda conta no dia em que for paga. Desligado: o dia só fecha com todas as mesas recebidas.' },
]
const LOGOTIPO: Opcao[] = [
  { chave: 'impressao.logotipo-80mm', rotulo: 'Imprimir o logótipo nos documentos de 80 mm', ajuda: 'Os papéis de 58 mm e A4 mantêm o logótipo.' },
]
const CONTA_RECIBO: Opcao[] = [
  { chave: 'impressao.conta-dados-factura', rotulo: 'Imprimir os dados para factura no pedido de conta', ajuda: 'No fim da conta, linhas em branco para o cliente escrever o nome comercial e o NUIT da empresa, se quiser factura.' },
  { chave: 'impressao.publicidade-provedor', rotulo: 'Imprimir o provedor do sistema na conta e no recibo', ajuda: 'Uma linha pequena no fim dos talões de 58 e 80 mm: «Provedor do sistema: LAM Company» e os contactos. Em A4 não sai.' },
]
const MODOS_POS: Opcao[] = [
  { chave: 'pos.mesa', rotulo: 'Mesa' },
  { chave: 'pos.take-away', rotulo: 'Take Away' },
  { chave: 'pos.delivery', rotulo: 'Delivery' },
  { chave: 'pos.balcao', rotulo: 'Balcão (venda rápida)', ajuda: 'Lança e paga sem escolher mesa; os talões da cozinha e do bar saem ao pagar.' },
]
const LEITOR: Opcao[] = [
  { chave: 'pos.codigo-barras', rotulo: 'Usar leitor de código de barras', ajuda: 'Basta passar o produto no leitor no ecrã POS. Sem venda iniciada, começa uma venda ao Balcão.' },
  { chave: 'pos.mostrar-stock', rotulo: 'Mostrar o stock nos botões dos produtos', ajuda: 'Só nos produtos que controlam stock; laranja no mínimo ou abaixo, vermelho a zero. Actualiza-se a cada venda.' },
  { chave: 'pos.enviar-ao-sair', rotulo: 'Enviar automaticamente ao sair do pedido', ajuda: 'Ao trocar de mesa, mudar de menu ou terminar a sessão, os produtos por enviar seguem para a cozinha/bar. Desligado: o sistema pergunta.' },
]
const SUGESTOES = 'pos.sugestoes-comentario'
/** Condições impressas no recibo de reserva (vazio = sem condições). */
const CONDICOES_RESERVA = 'reservas.condicoes'
/** Nome do cliente ao abrir uma mesa: nao, opcional ou obrigatorio. */
const NOME_MESA = 'pos.nome-cliente-mesa'
/** Tabela de preço do botão «Retalho» do balcão (vazio = sem botão). */
const RETALHO = 'pos.tabela-retalho'
const BALANCA = {
  activa: 'balanca.etiquetas', prefixos: 'balanca.etiqueta-prefixos', digitos: 'balanca.etiqueta-digitos-codigo',
  conteudo: 'balanca.etiqueta-conteudo', decimais: 'balanca.etiqueta-decimais-preco',
}
const prefixosValidos = (v: string | undefined) => {
  const partes = (v ?? '').split(',').map((p) => p.trim()).filter(Boolean)
  return partes.length > 0 && partes.length <= 10 && partes.every((p) => /^2\d?$/.test(p))
}

/** Exemplo de etiqueta com o formato escolhido: 2 algarismos de prefixo, o código do produto, o peso ou o preço e o controlo. */
function exemploEtiqueta(valores: Record<string, string>) {
  const prefixo = ((valores[BALANCA.prefixos] ?? '2').split(',')[0]?.trim() || '2').padEnd(2, '1').slice(0, 2)
  const digitos = Number(valores[BALANCA.digitos] ?? '5')
  const preco = valores[BALANCA.conteudo] === 'preco'
  const decimais = Number(valores[BALANCA.decimais] ?? '0')
  const resto = 10 - digitos
  const codigo = '123'.padStart(digitos, '0')
  const valor = preco ? String(Math.round(606.25 * 10 ** decimais)).padStart(resto, '0').slice(-resto) : '485'.padStart(resto, '0')
  const significado = preco ? `preço ${(Number(valor) / 10 ** decimais).toLocaleString('pt-PT', { minimumFractionDigits: decimais })}` : 'peso 0,485 kg'
  return { partes: [prefixo, codigo, valor, 'C'], texto: `produto 123, ${significado}` }
}
/** QR codes de pagamento: conteúdo e legenda de cada um, e os documentos que os levam no rodapé. */
const QR = [
  { id: 'qrMpesa', nome: 'M-Pesa', conteudo: 'pagamento.qr-mpesa', legenda: 'pagamento.qr-mpesa-legenda' },
  { id: 'qrEmola', nome: 'e-Mola', conteudo: 'pagamento.qr-emola', legenda: 'pagamento.qr-emola-legenda' },
]
const QR_DOCUMENTOS: Opcao[] = [
  { chave: 'impressao.qr.conta', rotulo: 'Na conta (pedido de conta)' },
  { chave: 'impressao.qr.venda-dinheiro', rotulo: 'Na venda a dinheiro (recibo do pagamento)' },
  { chave: 'impressao.qr.factura', rotulo: 'Na factura' },
]
/** Lado dos QR nos talões (mm): mais pequeno gasta menos papel; todos se lêem bem com o telemóvel. */
const QR_TAMANHO = 'impressao.qr-tamanho'
/** Margens esquerda/direita (mm) da impressão pelo navegador (postos sem impressora configurada); vazio = automáticas. */
const MARGENS_NAVEGADOR = [
  { chave: 'impressao.navegador-margem-esquerda', id: 'navMargemEsquerda', rotulo: 'Margem esquerda (mm)' },
  { chave: 'impressao.navegador-margem-direita', id: 'navMargemDireita', rotulo: 'Margem direita (mm)' },
]
const margemValida = (v: string | undefined) => {
  const t = (v ?? '').trim().replace(',', '.')
  return t === '' || (/^\d{1,2}(\.\d+)?$/.test(t) && Number(t) <= 20)
}
const TAMANHOS_QR = [
  { valor: '18', rotulo: 'Pequeno (18 mm)' },
  { valor: '22', rotulo: 'Médio (22 mm)' },
  { valor: '26', rotulo: 'Grande (26 mm)' },
  { valor: '32', rotulo: 'Muito grande (32 mm)' },
]

/** Talões de pedido e de anulação: a impressora é a do produto, da categoria ou da estação (não se escolhe aqui). */
const SEM_DESTINO = ['talao', 'anulacao']
const PAPEIS_DOC: { valor: string; rotulo: string }[] = [
  { valor: '', rotulo: 'Da impressora' },
  { valor: '80', rotulo: '80 mm' },
  { valor: '58', rotulo: '58 mm' },
  { valor: '210', rotulo: 'A4' },
]
const nomePapel = (mm: number) => (mm >= 210 ? 'A4' : `${mm} mm`)
/** A impressora consegue imprimir neste papel? Em PDF, qualquer um; directa, só igual ou mais estreito que o seu. */
const aceita = (i: Impressora, papel: number) => i.modo === 'Pdf' || papel <= i.larguraPapelMm

const COPIAS: { chave: string; rotulo: string; documento: string }[] = ([
  { chave: 'talao', rotulo: 'Talão de pedido (cozinha/bar)' },
  { chave: 'anulacao', rotulo: 'Talão de anulação' },
  { chave: 'conta', rotulo: 'Conta' },
  { chave: 'venda-dinheiro', rotulo: 'Venda a dinheiro' },
  { chave: 'factura', rotulo: 'Factura' },
  { chave: 'recibo', rotulo: 'Recibo' },
  { chave: 'cotacao', rotulo: 'Cotação' },
  { chave: 'nota-credito', rotulo: 'Nota de crédito' },
  { chave: 'reserva', rotulo: 'Recibo de reserva' },
  { chave: 'fecho', rotulo: 'Fecho de caixa' },
  { chave: 'relatorios', rotulo: 'Relatórios' },
] as { chave: string; rotulo: string }[]).map((c) => ({ ...c, documento: c.chave, chave: `impressao.copias.${c.chave}` }))
const impressoraDe = (documento: string) => `impressao.impressora.${documento}`
const papelDe = (documento: string) => `impressao.papel.${documento}`

const copiasValidas = (v: string | undefined) => /^\d{1,2}$/.test(v ?? '') && Number(v) >= 1 && Number(v) <= 10

/** Configurações → Documentos e POS: o que sai nos documentos (QR codes de pagamento), cópias, impressora e papel de cada um e o que aparece no ecrã POS. */
export function DocumentosPos() {
  const { podeGravar } = useLigacao()
  const avisos = useAvisos()
  const config = useDados(() => api.get<Configuracao[]>('/api/configuracoes'), [])
  const tabelas = useDados(() => api.get<TabelaPreco[]>('/api/tabelas-preco'), [])
  const impressoras = useDados(() => api.get<Impressora[]>('/api/configuracoes/impressoras')
    .then((l) => l.filter((i) => i.activo && i.funcao !== 'Etiquetas')), [])
  const [valores, setValores] = useState<Record<string, string>>({})
  const [aGuardar, setAGuardar] = useState(false)

  useEffect(() => {
    if (config.dados) setValores(Object.fromEntries(config.dados.map((c) => [c.chave, c.valor])))
  }, [config.dados])

  if (config.erro) return <Alerta tipo="erro">{config.erro}</Alerta>
  if (!config.dados) return <Carregando />

  const definir = (chave: string, valor: string) => setValores((v) => ({ ...v, [chave]: valor }))
  const comDestino = COPIAS.filter((c) => !SEM_DESTINO.includes(c.documento))
  const nossas = [...[...FECHO, ...LOGOTIPO, ...CONTA_RECIBO, ...QR_DOCUMENTOS, ...MODOS_POS, ...LEITOR, ...COPIAS].map((o) => o.chave), SUGESTOES, CONDICOES_RESERVA, NOME_MESA, RETALHO, QR_TAMANHO, ...MARGENS_NAVEGADOR.map((m) => m.chave), ...Object.values(BALANCA),
    ...QR.flatMap((q) => [q.conteudo, q.legenda]), ...comDestino.flatMap((c) => [impressoraDe(c.documento), papelDe(c.documento)])]
  const alterados = config.dados.filter((c) => nossas.includes(c.chave) && valores[c.chave] !== undefined && valores[c.chave] !== c.valor)
  const semModos = MODOS_POS.every((m) => valores[m.chave] === 'false')
  const copiasErradas = COPIAS.some((c) => !copiasValidas(valores[c.chave]))
  const margensErradas = MARGENS_NAVEGADOR.some((m) => !margemValida(valores[m.chave]))
  const prefixosErrados = valores[BALANCA.activa] === 'true' && !prefixosValidos(valores[BALANCA.prefixos])
  const exemplo = exemploEtiqueta(valores)
  const impressoraEscolhida = (documento: string) => impressoras.dados?.find((i) => String(i.id) === valores[impressoraDe(documento)])
  /** Documentos com uma impressora que não imprime no papel escolhido (ex.: A4 numa térmica). */
  const papeisErrados = comDestino.filter((c) => {
    const i = impressoraEscolhida(c.documento)
    const papel = Number(valores[papelDe(c.documento)] || 0)
    return i !== undefined && papel > 0 && !aceita(i, papel)
  })

  const guardar = async () => {
    setAGuardar(true)
    try {
      config.setDados(await api.put<Configuracao[]>('/api/configuracoes', { valores: Object.fromEntries(alterados.map((c) => [c.chave, valores[c.chave]])) }))
      avisos.sucesso('Configurações guardadas.')
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  const caixas = (opcoes: Opcao[]) => opcoes.map((o) => (
    <div key={o.chave}>
      <label className="flex min-h-11 items-center gap-2 text-sm">
        <input type="checkbox" className="h-4 w-4" checked={valores[o.chave] !== 'false'} onChange={(e) => definir(o.chave, e.target.checked ? 'true' : 'false')} />
        {o.rotulo}
      </label>
      {o.ajuda && <p className="text-xs text-slate-500">{o.ajuda}</p>}
    </div>
  ))

  return (
    <div className="space-y-4">
      <section className="cartao p-4">
        <h2 className="mb-2 font-semibold">Fecho de caixa impresso</h2>
        <div className="space-y-2">
          {FECHO.map((o) => (
            <div key={o.chave}>
              <label className="flex min-h-11 items-center gap-2 text-sm">
                <input type="checkbox" className="h-4 w-4" checked={valores[o.chave] === 'true'} onChange={(e) => definir(o.chave, e.target.checked ? 'true' : 'false')} />
                {o.rotulo}
              </label>
              {o.ajuda && <p className="text-xs text-slate-500">{o.ajuda}</p>}
            </div>
          ))}
        </div>
      </section>

      <section className="cartao p-4">
        <h2 className="mb-2 font-semibold">Logótipo</h2>
        {caixas(LOGOTIPO)}
      </section>

      <section className="cartao p-4">
        <h2 className="mb-2 font-semibold">Conta e recibo</h2>
        {caixas(CONTA_RECIBO)}
      </section>

      <section className="cartao p-4" aria-label="QR codes de pagamento">
        <h2 className="font-semibold">QR codes de pagamento</h2>
        <p className="mb-3 text-sm text-slate-600">
          Carregue a foto (ou a captura de ecrã) do QR code de pagamento do M-Pesa e do e-Mola. O sistema lê o QR e imprime-o de novo,
          nítido, no rodapé dos documentos escolhidos, para o cliente pagar pelo telemóvel.
        </p>
        <div className="grid gap-3 lg:grid-cols-2">
          {QR.map((q) => (
            <CampoQr key={q.id} id={q.id} nome={q.nome} conteudo={valores[q.conteudo] ?? ''} legenda={valores[q.legenda] ?? ''}
              aoMudarConteudo={(v) => definir(q.conteudo, v)} aoMudarLegenda={(v) => definir(q.legenda, v)} desactivado={!podeGravar} />
          ))}
        </div>
        <p className="mb-1 mt-3 text-sm font-medium">Imprimir os QR codes</p>
        <div className="grid gap-x-4 sm:grid-cols-3">
          {QR_DOCUMENTOS.map((o) => (
            <label key={o.chave} className="flex min-h-11 items-center gap-2 text-sm">
              <input type="checkbox" className="h-4 w-4" checked={valores[o.chave] === 'true'} onChange={(e) => definir(o.chave, e.target.checked ? 'true' : 'false')} />
              {o.rotulo}
            </label>
          ))}
        </div>
        <label className="mt-2 flex flex-wrap items-center gap-2 text-sm" htmlFor="qrTamanho">
          Tamanho nos talões de 58 e 80 mm
          <select id="qrTamanho" className="campo w-auto" value={valores[QR_TAMANHO] || '22'} onChange={(e) => definir(QR_TAMANHO, e.target.value)}>
            {TAMANHOS_QR.map((t) => <option key={t.valor} value={t.valor}>{t.rotulo}</option>)}
          </select>
        </label>
        <p className="text-xs text-slate-500">Em 80 mm e A4 os dois QR ficam lado a lado; em 58 mm, um por baixo do outro. Em A4 têm sempre 35 mm. Na impressora do PDA não saem.</p>
      </section>

      <section className="cartao p-4">
        <h2 className="font-semibold">Cópias, impressora e papel por documento</h2>
        <p className="mb-3 text-sm text-slate-600">
          Cópias de 1 a 10 (em impressoras no modo PDF, o documento abre uma vez). «Automática» usa a impressora de caixa do terminal, como até aqui;
          escolhendo uma impressora, o documento sai sempre nela, de qualquer posto. O papel também vale para a impressão pelo navegador.
        </p>
        <div className="overflow-x-auto">
          <table className="w-full min-w-[34rem] text-sm">
            <thead>
              <tr className="border-b border-slate-200 text-left text-xs uppercase text-slate-500">
                <th className="py-2 pr-2 font-medium">Documento</th>
                <th className="w-20 py-2 pr-2 font-medium">Cópias</th>
                <th className="py-2 pr-2 font-medium">Impressora</th>
                <th className="w-36 py-2 font-medium">Papel</th>
              </tr>
            </thead>
            <tbody>
              {COPIAS.map((c) => {
                const errado = papeisErrados.includes(c)
                return (
                  <tr key={c.chave} className="border-b border-slate-100">
                    <td className="py-1.5 pr-2"><label htmlFor={c.chave}>{c.rotulo}</label></td>
                    <td className="py-1.5 pr-2">
                      <input id={c.chave} className="campo w-16 text-center" inputMode="numeric" maxLength={2} aria-invalid={!copiasValidas(valores[c.chave])}
                        value={valores[c.chave] ?? ''} onChange={(e) => definir(c.chave, e.target.value.trim())} />
                    </td>
                    {SEM_DESTINO.includes(c.documento) ? (
                      <td colSpan={2} className="py-1.5 text-xs text-slate-500">Impressora do produto, da categoria ou da estação</td>
                    ) : (
                      <>
                        <td className="py-1.5 pr-2">
                          <select className="campo" aria-label={`Impressora: ${c.rotulo}`} value={valores[impressoraDe(c.documento)] ?? ''}
                            onChange={(e) => definir(impressoraDe(c.documento), e.target.value)}>
                            <option value="">Automática (caixa do terminal)</option>
                            {impressoras.dados?.map((i) => (
                              <option key={i.id} value={String(i.id)}>{i.nome} ({nomePapel(i.larguraPapelMm)}{i.modo === 'Pdf' ? ', PDF' : ''})</option>
                            ))}
                            {valores[impressoraDe(c.documento)] && impressoras.dados && !impressoraEscolhida(c.documento) && (
                              <option value={valores[impressoraDe(c.documento)]}>Impressora inactiva ou apagada</option>
                            )}
                          </select>
                        </td>
                        <td className="py-1.5">
                          <select className={`campo ${errado ? 'campo-erro' : ''}`} aria-label={`Papel: ${c.rotulo}`} aria-invalid={errado}
                            value={valores[papelDe(c.documento)] ?? ''} onChange={(e) => definir(papelDe(c.documento), e.target.value)}>
                            {PAPEIS_DOC.map((p) => <option key={p.valor} value={p.valor}>{p.rotulo}</option>)}
                          </select>
                        </td>
                      </>
                    )}
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
        <div className="mt-3 border-t border-slate-100 pt-3">
          <label htmlFor="condicoesReserva" className="rotulo">Condições no recibo de reserva</label>
          <textarea id="condicoesReserva" rows={3} className="campo py-2" maxLength={1000} value={valores[CONDICOES_RESERVA] ?? ''}
            placeholder={'O sinal não é devolvido em cancelamentos com menos de 48 horas.'} onChange={(e) => definir(CONDICOES_RESERVA, e.target.value)} />
          <p className="text-xs text-slate-500">Saem no fim do recibo e do comprovativo de reserva; deixe vazio para não imprimir.</p>
        </div>
        {copiasErradas && <p className="mt-2 text-sm text-red-700">O número de cópias é de 1 a 10.</p>}
        {papeisErrados.map((c) => {
          const i = impressoraEscolhida(c.documento)!
          return <p key={c.chave} className="mt-2 text-sm text-red-700">
            {`${c.rotulo}: a impressora «${i.nome}» (${nomePapel(i.larguraPapelMm)}) não imprime em ${nomePapel(Number(valores[papelDe(c.documento)]))}.`}
          </p>
        })}
        {impressoras.erro && <p className="mt-2 text-sm text-red-700">{impressoras.erro}</p>}
      </section>

      <section className="cartao p-4">
        <h2 className="font-semibold">Margens da impressão pelo navegador</h2>
        <p className="mb-3 text-sm text-slate-600">
          Para os postos que imprimem pelo navegador (sem impressora configurada). As impressoras configuradas têm as suas margens na ficha da impressora (Configurações → Impressoras).
        </p>
        <div className="grid gap-3 sm:grid-cols-2">
          {MARGENS_NAVEGADOR.map((m) => (
            <div key={m.chave}>
              <label htmlFor={m.id} className="rotulo">{m.rotulo}</label>
              <input id={m.id} className="campo" inputMode="decimal" placeholder="Automática" value={valores[m.chave] ?? ''}
                aria-invalid={!margemValida(valores[m.chave])} onChange={(e) => definir(m.chave, e.target.value.replace(',', '.'))} />
            </div>
          ))}
        </div>
        {margensErradas && <p className="mt-2 text-sm text-red-700">Cada margem é de 0 a 20 mm (ex.: 1.5); deixe vazio para a automática.</p>}
        <p className="mt-1 text-xs text-slate-500">Talões: conta a partir da área que a impressora imprime (72 mm no rolo de 80, 48 mm no de 58). A4: distância à borda da folha.</p>
      </section>

      <section className="cartao p-4">
        <h2 className="font-semibold">Ecrã POS</h2>
        <p className="mb-2 text-sm text-slate-600">Botões disponíveis para iniciar uma venda. Os pedidos já abertos continuam a funcionar.</p>
        <div className="grid gap-2 sm:grid-cols-2">{caixas(MODOS_POS)}</div>
        {semModos && <p className="mt-2 text-sm text-red-700">Deixe pelo menos um botão activo.</p>}
        <div className="mt-4 max-w-md">
          <label htmlFor="nomeClienteMesa" className="rotulo">Nome do cliente ao abrir a mesa</label>
          <select id="nomeClienteMesa" className="campo" value={valores[NOME_MESA] || 'nao'} onChange={(e) => definir(NOME_MESA, e.target.value)}>
            <option value="nao">Não pedir</option>
            <option value="opcional">Pedir (pode ficar em branco)</option>
            <option value="obrigatorio">Obrigatório</option>
          </select>
          <p className="mt-1 text-xs text-slate-500">Ao abrir uma mesa no POS aparece o campo «Nome do cliente» (com o nome da reserva, se houver). Sai no mapa das mesas, nos talões da cozinha e na conta; corrige-se no menu ⋯ do pedido.</p>
        </div>
        <div className="mt-4 max-w-md">
          <label htmlFor="tabelaRetalho" className="rotulo">Botão «Normal / Retalho» no balcão</label>
          <select id="tabelaRetalho" className="campo" value={valores[RETALHO] ?? ''} onChange={(e) => definir(RETALHO, e.target.value)}>
            <option value="">Sem botão (só o preço normal)</option>
            {tabelas.dados?.map((t) => <option key={t.id} value={t.id}>Retalho = tabela «{t.nome}»</option>)}
          </select>
          <p className="mt-1 text-xs text-slate-500">Na venda rápida, o botão muda os preços para esta tabela (Produtos → Tabelas de preço). Só quem tem a permissão «Mudar o balcão para o preço de retalho».</p>
        </div>
        <div className="mt-3 border-t border-slate-100 pt-2">{caixas(LEITOR)}</div>
        <div className="mt-3 border-t border-slate-100 pt-3">
          <label htmlFor="sugestoesComentario" className="rotulo">Sugestões de comentários dos produtos</label>
          <textarea id="sugestoesComentario" rows={4} className="campo py-2" maxLength={1000} value={valores[SUGESTOES] ?? ''}
            placeholder={'Sem batata\nMolho à parte'} onChange={(e) => definir(SUGESTOES, e.target.value)} />
          <p className="text-xs text-slate-500">Uma por linha (até 60 caracteres). Aparecem como botões ao comentar um produto no POS; o comentário livre continua disponível.</p>
        </div>
      </section>

      <section className="cartao p-4" aria-label="Etiquetas da balança">
        <h2 className="font-semibold">Etiquetas da balança</h2>
        <p className="mb-2 text-sm text-slate-600">
          Balanças que imprimem uma etiqueta com código de barras (EAN-13) com o peso ou o preço. Ao ler a etiqueta no POS, o produto com
          esse «Código na balança» entra com a quantidade certa. A balança ligada ao posto configura-se em Postos → «Balança».
        </p>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" checked={valores[BALANCA.activa] === 'true'} onChange={(e) => definir(BALANCA.activa, e.target.checked ? 'true' : 'false')} />
          Ler as etiquetas da balança no POS
        </label>
        {valores[BALANCA.activa] === 'true' && (
          <div className="mt-2 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <div>
              <label htmlFor="balancaPrefixos" className="rotulo">Começa por</label>
              <input id="balancaPrefixos" className="campo font-mono" maxLength={40} aria-invalid={prefixosErrados} value={valores[BALANCA.prefixos] ?? ''}
                onChange={(e) => definir(BALANCA.prefixos, e.target.value.replace(/\s/g, ''))} />
              <p className="mt-1 text-xs text-slate-500">«2» = de 20 a 29; ou só alguns: 21,28</p>
            </div>
            <div>
              <label htmlFor="balancaDigitos" className="rotulo">Algarismos do código do produto</label>
              <select id="balancaDigitos" className="campo" value={valores[BALANCA.digitos] ?? '5'} onChange={(e) => definir(BALANCA.digitos, e.target.value)}>
                {['4', '5', '6'].map((d) => <option key={d} value={d}>{d}</option>)}
              </select>
            </div>
            <div>
              <label htmlFor="balancaConteudo" className="rotulo">A etiqueta leva</label>
              <select id="balancaConteudo" className="campo" value={valores[BALANCA.conteudo] ?? 'peso'} onChange={(e) => definir(BALANCA.conteudo, e.target.value)}>
                <option value="peso">O peso (em gramas)</option>
                <option value="preco">O preço</option>
              </select>
            </div>
            {valores[BALANCA.conteudo] === 'preco' && (
              <div>
                <label htmlFor="balancaDecimais" className="rotulo">Casas decimais do preço</label>
                <select id="balancaDecimais" className="campo" value={valores[BALANCA.decimais] ?? '0'} onChange={(e) => definir(BALANCA.decimais, e.target.value)}>
                  {['0', '1', '2'].map((d) => <option key={d} value={d}>{d}</option>)}
                </select>
              </div>
            )}
            <div className="sm:col-span-2 lg:col-span-4">
              <p className="text-sm">
                Exemplo: <code className="rounded bg-slate-100 px-1.5 py-0.5" data-testid="exemplo-etiqueta">{exemplo.partes.join(' ')}</code> → {exemplo.texto} (C = algarismo de controlo).
              </p>
              {valores[BALANCA.conteudo] === 'preco' && (
                <p className="mt-1 text-xs text-amber-700">Com o preço na etiqueta, o peso é calculado a dividir pelo preço por kg: o total pode diferir uns centavos. Prefira etiquetas com o peso.</p>
              )}
              {prefixosErrados && <p className="mt-1 text-sm text-red-700">Prefixos de 1 ou 2 algarismos começados por 2, separados por vírgulas.</p>}
            </div>
          </div>
        )}
      </section>

      <div className="flex justify-end">
        <button type="button" className="btn-primario" onClick={() => void guardar()} disabled={aGuardar || !podeGravar || alterados.length === 0 || semModos || copiasErradas || margensErradas || prefixosErrados || papeisErrados.length > 0}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar {alterados.length > 0 && `(${alterados.length})`}
        </button>
      </div>
    </div>
  )
}
