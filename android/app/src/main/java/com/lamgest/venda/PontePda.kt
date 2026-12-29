package com.lamgest.venda

import android.webkit.JavascriptInterface
import org.json.JSONArray
import org.json.JSONObject

/** Ponte `window.LamgestPDA` usada pelo sistema (frontend/src/utils/pda.ts). */
class PontePda(
    private val config: Config,
    private val impressora: ImpressoraSunmi,
    private val abrirConfiguracao: () -> Unit,
    private val lerComCamara: () -> Unit,
    private val mudarDeLoja: (String) -> Unit,
    private val nfc: LeitorNfc,
    private val bloqueado: (String) -> Unit = {},
    private val versaoInstalada: () -> String = { "" },
    private val actualizar: (String) -> Unit = {},
) {
    /** Versão da app instalada: { versao, codigo, chaveFixa }. */
    @JavascriptInterface fun versaoApp(): String = versaoInstalada()

    /** Instala a app que o servidor tem ([pedido]: a resposta do servidor); o andamento chega à página no evento `lamgest-actualizacao`. */
    @JavascriptInterface fun actualizarApp(pedido: String) = actualizar(pedido)

    /** O servidor recusou este aparelho (bloqueado ou retirado em Configurações → Postos): mostra o motivo. */
    @JavascriptInterface fun aparelhoBloqueado(mensagem: String) = bloqueado(mensagem)

    /** Nome deste aparelho (registo dos tablets). */
    @JavascriptInterface fun nomeAparelho(): String = config.nomeAparelho

    @JavascriptInterface fun terminalId(): Int = config.terminalId
    @JavascriptInterface fun posto(): String = config.posto
    @JavascriptInterface fun destino(): String = config.destino
    @JavascriptInterface fun definirDestino(destino: String) {
        config.destino = if (destino == "pda") "pda" else "posto"
    }
    @JavascriptInterface fun temImpressora(): Boolean = impressora.disponivel
    @JavascriptInterface fun colunas(): Int = impressora.colunas
    @JavascriptInterface fun imprimir(linhasJson: String): String = impressora.imprimir(linhasJson)
    @JavascriptInterface fun configurar() = abrirConfiguracao()

    /** Abre a câmara para ler um QR code ou código de barras; o resultado chega à página no evento `lamgest-codigo`. */
    @JavascriptInterface fun lerCodigo() = lerComCamara()

    /** O telemóvel tem leitor NFC (cartões sem contacto)? */
    @JavascriptInterface fun temNfc(): Boolean = nfc.existe

    /** Espera um cartão sem contacto; o número do chip chega no evento `lamgest-nfc`. Devolve "", "sem-nfc" ou "desligado". */
    @JavascriptInterface fun lerNfc(): String = nfc.comecar()

    @JavascriptInterface fun pararNfc() = nfc.parar()

    /** Abre as definições do Android para ligar o NFC. */
    @JavascriptInterface fun definicoesNfc() = nfc.abrirDefinicoes()

    /** Armazenamento da página para esta loja (pedidos em espera): sobrevive a fechar a app, desligar o aparelho ou mudar o endereço do servidor. */
    @JavascriptInterface fun guardar(chave: String, texto: String): Boolean = config.guardarTexto(chave, texto)
    @JavascriptInterface fun ler(chave: String): String = config.lerTexto(chave)

    /** Lojas guardadas neste aparelho, para o seletor do ecrã de entrada: [{ id, nome, actual }]. */
    @JavascriptInterface fun lojas(): String {
        val actual = config.lojaActual?.id
        return JSONArray(config.lojas.map { JSONObject().put("id", it.id).put("nome", it.nome).put("actual", it.id == actual) }).toString()
    }

    /** Muda para outra loja guardada: a app volta a ligar-se (rede da loja ou VPN). */
    @JavascriptInterface fun mudarLoja(id: String) {
        if (config.mudarPara(id)) mudarDeLoja(id)
    }
}
