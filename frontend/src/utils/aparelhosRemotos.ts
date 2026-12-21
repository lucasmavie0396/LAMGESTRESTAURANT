/** Aparelho (navegador) por onde um utilizador entrou pelo acesso remoto. */
export interface AparelhoRemoto {
  id: number
  utilizadorId: number
  utilizador: string
  /** Navegador e sistema, ex.: «Chrome · Android». */
  descricao: string
  enderecoIp: string | null
  primeiraEntradaUtc: string
  ultimaEntradaUtc: string
  /** Ainda ninguém disse que o conhece: aparece no sino. */
  novo: boolean
}

export const URL_APARELHOS_REMOTOS = '/api/configuracoes/acesso-remoto/aparelhos'
/** Um aparelho foi reconhecido ou expulso: o sino volta a ler os avisos. */
export const EVENTO_APARELHOS_REMOTOS = 'lamgest:aparelhos-remotos'
