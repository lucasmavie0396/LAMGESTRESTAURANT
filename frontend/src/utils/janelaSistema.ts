// Fechar o sistema termina a sessão: ao voltar a abrir pede-se sempre a entrada.
// O cookie da sessão só desaparece quando o navegador inteiro termina; com o visor do cliente ou outro separador aberto, o
// Chrome/Edge em segundo plano ou «Continuar onde parei», sobrevive ao fecho da janela. Por isso cada janela sabe se continua
// (recarregada) ou se foi aberta de novo, e uma janela nova só aproveita a sessão se houver outra janela do sistema aberta.

const CHAVE_JANELA = 'lamgest.janela'
const CHAVE_SAIDA = 'lamgest.janela-saida'
const CANAL = 'lamgest-janelas'
/** Entre sair da página e voltar a carregá-la (F5). Mais do que isto é o navegador a repor uma janela que tinha sido fechada. */
const RECARGA_MS = 10_000
const ESPERA_RESPOSTA_MS = 800

/** Esta janela já passou pela verificação (continua, entrou ou não havia sessão). */
let pronta = false
let canal: BroadcastChannel | null = null

function ler(chave: string) {
  try { return sessionStorage.getItem(chave) } catch { return null }
}

function ouvir() {
  if (canal || typeof BroadcastChannel === 'undefined') return
  canal = new BroadcastChannel(CANAL)
  canal.addEventListener('message', (e: MessageEvent) => {
    if (e.data === 'ha-alguem' && pronta) canal?.postMessage('estou-aqui')
  })
  window.addEventListener('pagehide', () => {
    try { sessionStorage.setItem(CHAVE_SAIDA, String(Date.now())) } catch { /* sem armazenamento */ }
  })
}

/** A janela foi recarregada (F5, versão nova) ou reposta pelo navegador para poupar memória: a venda continua. */
function continua() {
  if (ler(CHAVE_JANELA) !== '1') return false
  if ((document as Document & { wasDiscarded?: boolean }).wasDiscarded) return true
  const passou = Date.now() - Number(ler(CHAVE_SAIDA) ?? 0)
  return passou >= 0 && passou < RECARGA_MS
}

function outraJanelaAberta() {
  return new Promise<boolean>((resolver) => {
    const c = canal
    if (!c) return resolver(false)
    const acabar = (ha: boolean) => {
      clearTimeout(limite)
      c.removeEventListener('message', resposta)
      resolver(ha)
    }
    const resposta = (e: MessageEvent) => { if (e.data === 'estou-aqui') acabar(true) }
    const limite = setTimeout(() => acabar(false), ESPERA_RESPOSTA_MS)
    c.addEventListener('message', resposta)
    c.postMessage('ha-alguem')
  })
}

/** true se a sessão encontrada ao arrancar ficou de uma utilização anterior, já fechada (tem de ser terminada). */
export async function sessaoDeJanelaFechada() {
  ouvir()
  if (pronta || continua()) return false
  return !(await outraJanelaAberta())
}

/** A partir daqui a sessão é desta janela: recarregar não a termina e as janelas novas podem aproveitá-la. */
export function marcarJanela() {
  ouvir()
  pronta = true
  try { sessionStorage.setItem(CHAVE_JANELA, '1') } catch { /* sem armazenamento: ao recarregar pede a entrada */ }
}

/** Só para os testes: volta ao estado de uma página acabada de carregar. */
export function reporJanela() {
  canal?.close()
  canal = null
  pronta = false
}
