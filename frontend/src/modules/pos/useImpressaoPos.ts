import { api, ErroApi, query } from '../../api/cliente'
import { useAvisos } from '../../contexts/AvisosContext'
import { mensagemErro } from '../../hooks/useDados'
import type { ConfiguracoesPublicas, DocumentoImpressao, Pedido } from '../../types/api'
import { imprimirNoNavegador, papelConfigurado } from '../../utils/impressaoDocumento'
import { emPda, imprimeNoPda, imprimirNoPda } from '../../utils/pda'
import { lerTerminalLocal } from '../../utils/terminalLocal'
import { lerContasMesa } from './contasMesa'

/** Impressões do POS: recibo, conta, talões e gaveta — no servidor, neste posto ou na impressora do próprio PDA. */
export function useImpressaoPos(p: Pedido | null, publicas: ConfiguracoesPublicas | null | undefined) {
  const avisos = useAvisos()

  /**
   * Recibo automático feito por este posto quando o servidor não tem impressora de caixa para o terminal
   * (ex.: impressora de talão USB ligada ao próprio posto). Com impressora no servidor, é ele que imprime.
   */
  const imprimirReciboNoPosto = async (pago: Pedido) => {
    try {
      const destino = await api.get<{ impressoraServidor: string | null; automatico: boolean }>('/api/pedidos/recibo/destino' + query({ terminalId: lerTerminalLocal() }))
      if (imprimeNoPda()) {
        if (destino.automatico) reciboNoPda(await api.get<DocumentoImpressao>(`/api/pedidos/${pago.id}/recibo/documento`))
        return
      }
      if (!destino.automatico || destino.impressoraServidor) return
      imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/pedidos/${pago.id}/recibo/documento`), 'venda-dinheiro')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'O pagamento ficou registado, mas não foi possível imprimir o recibo neste posto.'))
    }
  }

  /** Sem impressora no servidor: janela de impressão do posto (a app do PDA não a tem). */
  const imprimirNesteAparelho = (documento: DocumentoImpressao, chave: string) => {
    if (emPda()) avisos.erro('O posto não tem impressora de caixa. Escolha «Este PDA» no menu, em Recibos e contas.')
    else imprimirNoNavegador(documento, papelConfigurado(publicas, chave, 80), publicas, chave)
  }

  /** Recibo na impressora do próprio PDA (com as cópias configuradas). */
  const reciboNoPda = (documento: DocumentoImpressao) => {
    imprimirNoPda(documento, publicas?.copias?.['venda-dinheiro'] ?? 1)
    avisos.sucesso('Recibo impresso neste PDA.')
  }

  const imprimir = async () => {
    if (!p) return
    if (imprimeNoPda()) {
      try {
        reciboNoPda(await api.get<DocumentoImpressao>(`/api/pedidos/${p.id}/recibo/documento`))
      } catch (e) {
        avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
      }
      return
    }
    try {
      // Impressora de caixa configurada no servidor (deste terminal ou a geral): imprime sem diálogo.
      const r = await api.post<{ impressora: string; pdf: boolean }>(`/api/pedidos/${p.id}/recibo/imprimir`, { terminalId: lerTerminalLocal() })
      avisos.sucesso(r.pdf ? 'O recibo abre em PDF dentro de momentos.' : `Recibo enviado para a impressora ${r.impressora}.`)
      return
    } catch (e) {
      if (!(e instanceof ErroApi && e.estado === 422)) {
        avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
        return
      }
    }
    // Sem impressora de caixa: janela de impressão do navegador neste posto (talão de 80 mm, com o logótipo).
    try {
      imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/pedidos/${p.id}/recibo/documento`), 'venda-dinheiro')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível imprimir o recibo.'))
    }
  }

  /** Botão «Abrir gaveta»: na impressora de pagamentos deste terminal (fica na auditoria). */
  const abrirGaveta = async () => {
    try {
      const r = await api.post<{ impressora: string }>('/api/caixa/gaveta', { terminalId: lerTerminalLocal() })
      avisos.sucesso(`Gaveta aberta (${r.impressora}).`)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível abrir a gaveta.'))
    }
  }

  /** Recibo do «Pagamento de Fatura»: no PDA, na impressora de caixa do terminal ou, sem ela, pela janela de impressão do posto. */
  const imprimirReciboFatura = async (documentoId: number) => {
    avisos.sucesso('Recibo emitido.')
    try {
      if (imprimeNoPda()) {
        imprimirNoPda(await api.get<DocumentoImpressao>(`/api/documentos/${documentoId}/impressao`), publicas?.copias?.recibo ?? 1)
        return
      }
      try {
        await api.post(`/api/documentos/${documentoId}/imprimir`, { impressoraId: null, terminalId: lerTerminalLocal() })
      } catch (e) {
        if (!(e instanceof ErroApi && e.estado === 422)) throw e
        imprimirNesteAparelho(await api.get<DocumentoImpressao>(`/api/documentos/${documentoId}/impressao`), 'recibo')
      }
    } catch (e) {
      avisos.erro(mensagemErro(e, 'O recibo foi emitido, mas não foi possível imprimi-lo.'))
    }
  }

  /** Conta para o cliente: na impressora de caixa do terminal (directa ou PDF) ou, sem ela, pela janela de impressão deste posto. */
  const pedirConta = async (id = p?.id) => {
    if (!id) return
    try {
      // No PDA com impressora própria o servidor só compõe a conta (semImpressora).
      const r = await api.post<{ impressora: string | null; pdf: boolean; documento: DocumentoImpressao }>(`/api/pedidos/${id}/conta`, { terminalId: lerTerminalLocal(), semImpressora: imprimeNoPda() })
      if (imprimeNoPda()) {
        imprimirNoPda(r.documento, publicas?.copias?.conta ?? 1)
        avisos.sucesso('Conta impressa neste PDA.')
      } else if (r.impressora) avisos.sucesso(r.pdf ? 'A conta abre em PDF dentro de momentos.' : `Conta enviada para a impressora ${r.impressora}.`)
      else imprimirNesteAparelho(r.documento, 'conta')
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível imprimir a conta.'))
    }
  }

  /** Todas as contas da mesa, cada uma no seu talão; sem impressora no servidor, saem seguidas num só documento (uma só janela de impressão). */
  const imprimirContas = async () => {
    if (!p?.mesaId) return
    try {
      const docs: DocumentoImpressao[] = []
      let enviadas = 0
      for (const c of await lerContasMesa(p.mesaId)) {
        if (c.total <= 0) continue
        const r = await api.post<{ impressora: string | null; documento: DocumentoImpressao }>(`/api/pedidos/${c.id}/conta`, { terminalId: lerTerminalLocal(), semImpressora: imprimeNoPda() })
        if (imprimeNoPda()) imprimirNoPda(r.documento, publicas?.copias?.conta ?? 1)
        else if (!r.impressora) { docs.push(r.documento); continue }
        enviadas++
      }
      if (docs.length > 0)
        imprimirNesteAparelho({ ...docs[0], linhas: docs.flatMap((d, i) => (i === 0 ? d.linhas : [{ texto: '', direita: null, alinhamento: 'Esquerda' as const, negrito: false, grande: false, separador: true }, ...(d.cabecalho ?? []), ...d.linhas])) }, 'conta')
      else avisos.sucesso(`${enviadas} ${enviadas === 1 ? 'conta enviada' : 'contas enviadas'} para impressão.`)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível imprimir a conta.'))
    }
  }

  const reimprimirTaloes = async () => {
    if (!p) return
    try {
      const r = await api.post<{ itens: number }>(`/api/pedidos/${p.id}/taloes/reimprimir`)
      avisos.sucesso(`Talões reenviados para a produção (${r.itens} ${r.itens === 1 ? 'item' : 'itens'}).`)
    } catch (e) {
      avisos.erro(mensagemErro(e, 'Não foi possível reimprimir os talões.'))
    }
  }

  return { imprimirReciboNoPosto, imprimir, abrirGaveta, imprimirReciboFatura, pedirConta, imprimirContas, reimprimirTaloes }
}
