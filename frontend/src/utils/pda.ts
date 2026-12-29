// App de venda Android (PDA): o sistema corre dentro da app, que acrescenta a ponte `window.LamgestPDA`.
// Sem a ponte (navegador normal) nada disto se aplica.

import type { DocumentoImpressao, LinhaImpressao } from '../types/api'
import { guardarTerminalLocal } from './terminalLocal'
import { linhasTalao } from './impressaoDocumento'

export type DestinoImpressao = 'posto' | 'pda'

/** Métodos expostos pela app Android (android/app/.../PontePda.kt). */
export interface PontePda {
  terminalId(): number
  posto(): string
  destino(): string
  definirDestino(destino: string): void
  temImpressora(): boolean
  colunas(): number
  /** Devolve o texto do erro, ou vazio se imprimiu. */
  imprimir(linhasJson: string): string
  configurar(): void
  /** Abre a câmara (QR code ou código de barras); o texto chega no evento «lamgest-codigo». Só nas versões da app que o têm. */
  lerCodigo?(): void
  /** O telemóvel tem NFC? Só nas versões da app com leitura de cartões sem contacto. */
  temNfc?(): boolean
  /** Espera um cartão sem contacto; o número do chip chega no evento «lamgest-nfc». Devolve "", "sem-nfc" ou "desligado". */
  lerNfc?(): string
  pararNfc?(): void
  /** Abre as definições do Android para ligar o NFC. */
  definicoesNfc?(): void
  /** Lojas guardadas no aparelho (JSON: [{ id, nome, actual }]). Só nas versões da app com várias lojas. */
  lojas?(): string
  /** Muda para outra loja guardada no aparelho (a app volta a ligar-se). */
  mudarLoja?(id: string): void
  /** Armazenamento da app para esta loja (não depende do endereço do servidor). guardar: false = não ficou gravado. */
  guardar?(chave: string, texto: string): boolean
  ler?(chave: string): string
  /** Versão da app instalada (JSON: { versao, codigo, chaveFixa }). Só nas versões que se actualizam a partir do servidor. */
  versaoApp?(): string
  /** Descarrega e instala a app do servidor (JSON com a resposta dele); o andamento chega no evento «lamgest-actualizacao». */
  actualizarApp?(pedido: string): void
  /** O servidor recusou este aparelho (bloqueado/retirado): a app mostra o motivo e volta ao emparelhamento. */
  aparelhoBloqueado?(mensagem: string): void
}

declare global {
  interface Window { LamgestPDA?: PontePda }
}

export const pda = (): PontePda | null => window.LamgestPDA ?? null
export const emPda = () => pda() !== null


/** Associa o navegador da app ao posto em que foi emparelhada (caixa, impressoras e sinal de «online»). */
export function associarPda() {
  const p = pda()
  if (p && p.terminalId() > 0) guardarTerminalLocal(p.terminalId())
}

/** O recibo e a conta saem na impressora do próprio PDA? */
export function imprimeNoPda() {
  const p = pda()
  return p !== null && p.destino() === 'pda' && p.temImpressora()
}

/** Linha pronta para a impressora: a = 0 esquerda, 1 centro, 2 direita; g = letra grande. */
export interface LinhaPda { t: string; a: 0 | 1 | 2; n: boolean; g: boolean }

/** Letra grande (32 pontos, contra os 24 da normal) leva menos caracteres por linha. */
const colunasGrande = (colunas: number) => Math.floor((colunas * 24) / 32)

function partir(texto: string, largura: number): string[] {
  const linhas: string[] = []
  let actual = ''
  for (const palavra of texto.split(/\s+/).filter(Boolean)) {
    let resto = palavra
    if (actual && actual.length + 1 + resto.length > largura) {
      linhas.push(actual)
      actual = ''
    }
    while (resto.length > largura) {
      linhas.push(resto.slice(0, largura))
      resto = resto.slice(largura)
    }
    actual = actual ? `${actual} ${resto}` : resto
  }
  if (actual) linhas.push(actual)
  return linhas.length ? linhas : ['']
}

const ALINHAMENTO = { Esquerda: 0, Centro: 1, Direita: 2 } as const

function linhaSimples(l: LinhaImpressao, colunas: number): LinhaPda[] {
  const g = l.grande
  const largura = g ? colunasGrande(colunas) : colunas
  const n = l.negrito
  if (l.direita) {
    const direita = l.direita
    if (l.texto.length + 1 + direita.length <= largura)
      return [{ t: l.texto + ' '.repeat(largura - l.texto.length - direita.length) + direita, a: 0, n, g }]
    return [...partir(l.texto, largura).map((t): LinhaPda => ({ t, a: 0, n, g })), { t: direita, a: 2, n, g }]
  }
  return partir(l.texto, largura).map((t): LinhaPda => ({ t, a: ALINHAMENTO[l.alinhamento] ?? 0, n, g }))
}

/** Tabela no talão estreito: a descrição numa linha e os valores por baixo, alinhados por coluna. */
function tabela(linhas: LinhaImpressao[], colunas: number): LinhaPda[] {
  const larguras: number[] = []
  for (const l of linhas) l.celulas!.slice(1).forEach((c, i) => { larguras[i] = Math.max(larguras[i] ?? 0, c.length) })
  const total = larguras.reduce((s, x) => s + x, 0)
  const espaco = larguras.length > 1 ? Math.min(2, Math.max(1, Math.floor((colunas - total) / (larguras.length - 1)))) : 0
  const saida: LinhaPda[] = []
  for (const l of linhas) {
    const n = l.negrito || !!l.cabecalho
    saida.push(...partir(l.celulas![0], colunas).map((t): LinhaPda => ({ t, a: 0, n, g: false })))
    const valores = l.celulas!.slice(1).map((c, i) => c.padStart(larguras[i])).join(' '.repeat(espaco))
    if (valores.length <= colunas) saida.push({ t: valores.padStart(colunas), a: 0, n, g: false }) // mantém as colunas alinhadas
    else partir(valores, colunas).forEach((t) => saida.push({ t, a: 2, n, g: false }))
  }
  return saida
}

/** Converte um documento em linhas de texto com a largura do papel do PDA (32 caracteres em 58 mm, 48 em 80 mm). */
export function linhasPda(documento: DocumentoImpressao, colunas: number): LinhaPda[] {
  // Como nos talões: sem as linhas só de A4, título em duas linhas, alertas com «(!)», colunas de texto juntas.
  const todas = [...(documento.cabecalho ?? []), ...linhasTalao(documento.linhas)]
  const saida: LinhaPda[] = []
  for (let i = 0; i < todas.length; i++) {
    const l = todas[i]
    if (l.separador) saida.push({ t: '-'.repeat(colunas), a: 0, n: false, g: false })
    else if (l.campo) {
      // Campo a preencher: uma linha em branco para a letra e o rótulo com a linha à frente («NUIT: ______»).
      const rotulo = l.texto ? `${l.texto} ` : ''
      saida.push({ t: '', a: 0, n: false, g: false }, { t: rotulo + '_'.repeat(Math.max(4, colunas - rotulo.length)), a: 0, n: l.negrito, g: false })
    } else if (l.celulas && l.celulas.length > 2) {
      const bloco: LinhaImpressao[] = [l]
      while ((todas[i + 1]?.celulas?.length ?? 0) > 2) bloco.push(todas[++i])
      saida.push(...tabela(bloco, colunas))
    } else if (l.celulas?.length === 2) saida.push(...linhaSimples({ ...l, texto: l.celulas[0], direita: l.celulas[1] }, colunas))
    else saida.push(...linhaSimples(l, colunas))
  }
  return saida
}

/** Imprime no PDA; lança o erro da impressora (sem papel, tampa aberta…). */
export function imprimirNoPda(documento: DocumentoImpressao, copias = 1) {
  const p = pda()
  if (!p) throw new Error('Este dispositivo não tem impressora.')
  const json = JSON.stringify(linhasPda(documento, p.colunas()))
  for (let i = 0; i < Math.max(1, copias); i++) {
    const erro = p.imprimir(json)
    if (erro) throw new Error(erro)
  }
}

/** Endereço do servidor a usar nos tablets: o que coincide com o IP do posto ou, senão, o da mesma rede (/24) do posto. */
export function enderecoPreferido(enderecos: string[], ipPosto: string | null): string | null {
  if (enderecos.length === 0) return null
  if (!ipPosto) return enderecos[0]
  const servidor = (e: string) => e.replace(/^https?:\/\//, '').replace(/:\d+$/, '')
  const rede = (ip: string) => ip.split('.').slice(0, 3).join('.')
  return enderecos.find((e) => servidor(e) === ipPosto) ?? enderecos.find((e) => rede(servidor(e)) === rede(ipPosto)) ?? enderecos[0]
}

/** Endereço do servidor com o nome da placa de rede («Wi-Fi · http://…»), para se escolher a rede certa quando há várias. */
export function rotuloEndereco(endereco: string, redes: { nome: string; endereco: string }[] = []): string {
  const ip = endereco.replace(/^https?:\/\//, '').replace(/[:/].*$/, '')
  const rede = redes.find((r) => r.endereco.split(', ').includes(ip))
  return rede ? `${rede.nome} · ${endereco}` : endereco
}

/** Rede dos tablets escrita à mão: aceita o IP de um tablet (192.168.50.23) ou a rede (192.168.50.0/24). Vazio se não for nenhum dos dois. */
export function redeEscrita(texto: string): string {
  const m = /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})(?:\/(\d{1,2}))?$/.exec(texto.trim())
  if (!m || m.slice(1, 5).some((n) => Number(n) > 255)) return ''
  return !m[5] || m[5] === '24' ? `${[m[1], m[2], m[3]].map(Number).join('.')}.0/24` : texto.trim()
}

/** A app do PDA consegue ler códigos com a câmara? */
export const temCamara = () => typeof pda()?.lerCodigo === 'function'

// Só a última leitura pedida recebe o resultado: uma leitura cancelada (câmara fechada, janela fechada) não pode apanhar a seguinte.
const escutas: Record<string, ((e: Event) => void) | undefined> = {}

function esperarEvento(evento: string): Promise<string> {
  const anterior = escutas[evento]
  if (anterior) window.removeEventListener(evento, anterior)
  return new Promise((resolver) => {
    const aoLer = (e: Event) => {
      window.removeEventListener(evento, aoLer)
      escutas[evento] = undefined
      resolver((e as CustomEvent<string>).detail)
    }
    escutas[evento] = aoLer
    window.addEventListener(evento, aoLer)
  })
}

/** Abre a câmara do PDA e devolve o texto lido (QR code ou código de barras). Se o operador cancelar, a promessa fica por resolver. */
export function lerComCamara(): Promise<string> {
  const lido = esperarEvento('lamgest-codigo')
  pda()?.lerCodigo?.()
  return lido
}

/** A app tem leitor NFC (cartões sem contacto)? Só em telemóveis com NFC e nas versões da app que o têm. */
export const temNfc = () => {
  const p = pda()
  return typeof p?.lerNfc === 'function' && p.temNfc?.() === true
}

export type EstadoNfc = 'a-ler' | 'sem-nfc' | 'desligado'

/**
 * Espera um cartão sem contacto encostado ao telemóvel e devolve o número do chip (hexadecimal, ex.: 04A1B2C3D4E580).
 * `estado` diz logo se ficou à espera ou porque não pode; `cancelar` desliga o leitor (a promessa fica por resolver).
 */
export function lerNfc(): { estado: EstadoNfc; lido: Promise<string>; cancelar: () => void } {
  const p = pda()
  const lido = esperarEvento('lamgest-nfc')
  const resposta = p?.lerNfc?.() ?? 'sem-nfc'
  const estado: EstadoNfc = resposta === '' ? 'a-ler' : resposta === 'desligado' ? 'desligado' : 'sem-nfc'
  const cancelar = () => {
    const escuta = escutas['lamgest-nfc']
    if (escuta) window.removeEventListener('lamgest-nfc', escuta)
    escutas['lamgest-nfc'] = undefined
    p?.pararNfc?.()
  }
  if (estado !== 'a-ler') cancelar()
  return { estado, lido, cancelar }
}

/** Abre as definições do Android para ligar o NFC. */
export const definicoesNfc = () => pda()?.definicoesNfc?.()
