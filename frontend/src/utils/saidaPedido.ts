// Saída do pedido aberto no ecrã POS: antes de terminar a sessão, o POS envia para a cozinha/bar o que está por enviar
// (Configurações → Documentos e POS → «Enviar automaticamente ao sair do pedido»). Troca de mesa e de menu tratam-se no próprio POS.

type Saida = () => Promise<boolean>

let saida: Saida | null = null

/** O POS regista aqui a sua saída enquanto está no ecrã (null ao sair dele). */
export function registarSaidaPedido(fn: Saida | null) {
  saida = fn
}

/** Corre a saída registada; false = não foi possível enviar (o POS já mostrou o erro) e não se deve sair. */
export async function antesDeSairDoPedido() {
  return saida ? saida() : true
}
