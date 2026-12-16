package com.lamgest.venda

import org.json.JSONObject
import java.net.Inet4Address
import java.net.URL
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicReference

/**
 * O servidor da loja não responde no endereço guardado (ex.: o router deu-lhe outro IP depois de um corte de energia):
 * procura-o nesta rede Wi-Fi, na mesma porta e com o mesmo esquema (HTTP/HTTPS).
 *
 * Só aceita o servidor desta loja: o identificador em /api/loja tem de ser o guardado no emparelhamento e, numa loja em
 * HTTPS, o certificado tem de ser assinado pela autoridade local da loja (um servidor falso na rede não a tem). A procura
 * não envia o token do aparelho a ninguém.
 */
object ProcuraServidor {
    /** Endereços por rede: só se percorrem redes /24 (até 254 endereços), em paralelo. */
    private const val PARALELO = 32
    private const val ESPERA_LIGAR_MS = 700
    private const val ESPERA_LER_MS = 1500
    private const val ESPERA_TOTAL_S = 25L

    /** Novo endereço do servidor (ex.: http://192.168.1.30:8080) ou null se não estiver nesta rede. */
    fun procurar(loja: Config.Loja): String? {
        // Lojas emparelhadas com servidores antigos ficaram guardadas pelo endereço (sem identificador): não há como confirmar.
        if (loja.id.isEmpty() || loja.id == loja.servidor || loja.id.contains("://")) return null
        val url = runCatching { URL(loja.servidor) }.getOrNull() ?: return null
        val porta = if (url.port > 0) url.port else url.defaultPort
        val guardado = url.host
        // Só no Wi-Fi da loja (sem Wi-Fi não há rede local onde procurar).
        val proprio = LamgestApp.enderecoWifi() ?: return null

        val candidatos = (listOfNotNull(rede24(proprio), rede24(guardado)).distinct())
            .flatMap { prefixo -> (1..254).map { "$prefixo.$it" } }
            .filter { it != guardado && it != proprio.hostAddress }
            .distinct()
        if (candidatos.isEmpty()) return null

        val encontrado = AtomicReference<String?>(null)
        val trabalhadores = Executors.newFixedThreadPool(PARALELO)
        try {
            for (ip in candidatos) {
                trabalhadores.execute {
                    if (encontrado.get() != null) return@execute
                    val base = "${url.protocol}://$ip:$porta"
                    if (eDestaLoja(base, loja)) encontrado.compareAndSet(null, base)
                }
            }
            trabalhadores.shutdown()
            val fim = System.currentTimeMillis() + TimeUnit.SECONDS.toMillis(ESPERA_TOTAL_S)
            while (!trabalhadores.isTerminated && encontrado.get() == null && System.currentTimeMillis() < fim)
                trabalhadores.awaitTermination(200, TimeUnit.MILLISECONDS)
        } finally {
            trabalhadores.shutdownNow()
        }
        return encontrado.get()
    }

    private fun eDestaLoja(base: String, loja: Config.Loja): Boolean = runCatching {
        val ligacao = LigacaoSegura.abrir("$base/api/loja", loja.certificado)
        try {
            ligacao.connectTimeout = ESPERA_LIGAR_MS
            ligacao.readTimeout = ESPERA_LER_MS
            if (ligacao.responseCode !in 200..299) return@runCatching false
            JSONObject(ligacao.inputStream.bufferedReader().use { it.readText() }).optString("identificador") == loja.id
        } finally {
            ligacao.disconnect()
        }
    }.getOrDefault(false)

    /** «192.168.1» para 192.168.1.x; só endereços IPv4 privados (nunca se percorre a internet). */
    private fun rede24(endereco: Inet4Address): String? = rede24(endereco.hostAddress ?: "")

    private fun rede24(host: String): String? {
        val partes = host.split('.')
        if (partes.size != 4) return null
        val n = partes.map { it.toIntOrNull() ?: return null }
        if (n.any { it !in 0..255 }) return null
        val privado = n[0] == 10 || (n[0] == 172 && n[1] in 16..31) || (n[0] == 192 && n[1] == 168)
        return if (privado) "${n[0]}.${n[1]}.${n[2]}" else null
    }
}
