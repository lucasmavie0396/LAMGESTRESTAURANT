package com.lamgest.venda

import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.text.InputType
import android.view.Gravity
import android.widget.Button
import android.widget.CheckBox
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import androidx.activity.ComponentActivity
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import org.json.JSONObject
import kotlin.concurrent.thread

/** Liga a app ao posto: QR code ou endereço e código mostrados em Configurações → Postos. */
class EmparelharActivity : ComponentActivity() {
    private lateinit var config: Config
    private lateinit var servidor: EditText
    private lateinit var codigo: EditText
    private lateinit var estado: TextView
    private lateinit var ligar: Button
    private lateinit var gestor: CheckBox
    private lateinit var nomeAparelho: EditText

    private val leitor = registerForActivityResult(ScanContract()) { resultado ->
        val lido = resultado.contents ?: return@registerForActivityResult
        val uri = Uri.parse(lido)
        if (uri.scheme != "lamgest") {
            estado.text = "Este QR code não é o de emparelhamento do LAMGest."
            return@registerForActivityResult
        }
        servidor.setText(uri.getQueryParameter("servidor") ?: "")
        codigo.setText(uri.getQueryParameter("codigo") ?: "")
        emparelhar()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        config = Config(this)
        val painel = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER_HORIZONTAL
            setPadding(48, 64, 48, 48)
        }
        painel.addView(TextView(this).apply { text = "LAMGest Venda"; textSize = 26f; gravity = Gravity.CENTER })
        painel.addView(TextView(this).apply {
            text = if (config.posto.isEmpty()) "No computador: Configurações → Postos → Ligar tablets a este posto." else "Ligado ao posto ${config.posto}."
            textSize = 15f
            gravity = Gravity.CENTER
            setPadding(0, 16, 0, 16)
        })
        // Motivo de voltar aqui (ex.: aparelho bloqueado, ou registo dos tablets em falta).
        intent.getStringExtra(EXTRA_MENSAGEM)?.takeIf { it.isNotEmpty() }?.let { aviso ->
            painel.addView(TextView(this).apply { text = aviso; textSize = 15f; gravity = Gravity.CENTER; setTextColor(0xFFB45309.toInt()); setPadding(0, 0, 0, 16) })
        }
        nomeAparelho = EditText(this).apply {
            hint = "Nome deste aparelho (ex.: Tablet Sala 1)"
            setText(config.nomeAparelho.ifEmpty { Build.MODEL ?: "" })
        }
        painel.addView(nomeAparelho)
        painel.addView(Button(this).apply {
            text = "Ler QR code"
            setOnClickListener {
                leitor.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE).setPrompt("Aponte para o QR code do posto").setBeepEnabled(false).setOrientationLocked(true))
            }
        })
        servidor = EditText(this).apply {
            hint = "Servidor (ex.: 192.168.1.10:5000)"
            inputType = InputType.TYPE_TEXT_VARIATION_URI
            setText(config.servidor)
        }
        codigo = EditText(this).apply {
            hint = "Código (ex.: ABCD-EFGH)"
            inputType = InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS
        }
        painel.addView(servidor)
        painel.addView(codigo)
        gestor = CheckBox(this).apply {
            text = "Aparelho de gestor (ver todas as lojas ligadas)"
            isChecked = config.gestor
            setPadding(0, 16, 0, 16)
        }
        painel.addView(gestor)
        ligar = Button(this).apply { text = "Ligar"; setOnClickListener { emparelhar() } }
        painel.addView(ligar)
        if (config.lojas.size > 1) painel.addView(TextView(this).apply {
            text = "Lojas neste aparelho: " + config.lojas.joinToString(", ") { it.nome } +
                "\nPara acrescentar outra loja, emparelhe aqui no Wi-Fi dessa loja (o servidor e o código dela)."
            textSize = 14f
            setPadding(0, 24, 0, 0)
        })
        estado = TextView(this).apply { textSize = 16f; gravity = Gravity.CENTER; setPadding(0, 24, 0, 0) }
        painel.addView(estado)
        setContentView(painel)
    }

    private fun normalizar(texto: String): String {
        val limpo = texto.trim().trimEnd('/')
        return if (limpo.startsWith("http://") || limpo.startsWith("https://")) limpo else "http://$limpo"
    }

    private fun emparelhar() {
        val endereco = normalizar(servidor.text.toString())
        val codigoLido = codigo.text.toString().trim()
        if (endereco == "http://" || codigoLido.isEmpty()) {
            estado.text = "Indique o servidor e o código."
            return
        }
        val nome = nomeAparelho.text.toString().trim()
        if (nome.length < 2) {
            estado.text = "Indique o nome deste aparelho (ex.: Tablet Sala 1)."
            return
        }
        config.nomeAparelho = nome
        // Token deste aparelho no mesmo servidor (se já estava emparelhado): o servidor reaproveita o registo.
        val anteriorToken = config.lojas.firstOrNull { it.servidor == endereco || it.servidor.substringAfter("://").substringBefore(":") == endereco.substringAfter("://").substringBefore(":") }
            ?.aparelhoToken?.takeIf { it != Config.Loja.SEM_REGISTO } ?: ""
        ligar.isEnabled = false
        estado.text = "A ligar…"
        thread {
            val resultado = runCatching { ligarComHttps(endereco, codigoLido, nome, anteriorToken) }
            runOnUiThread {
                ligar.isEnabled = true
                resultado.onSuccess { (base, certificado, posto, loja) ->
                    // A loja fica guardada pelo identificador do servidor (servidores antigos: pelo endereço).
                    val id = loja?.optString("identificador")?.takeIf { it.isNotEmpty() } ?: base
                    val anterior = config.lojas.firstOrNull { it.id == id || it.servidor == base || it.servidor == endereco }
                    config.gestor = gestor.isChecked
                    // Servidores antigos não devolvem token: fica marcado para não pedir o emparelhamento outra vez.
                    val token = posto.optString("token").takeIf { it.isNotEmpty() && it != "null" } ?: Config.Loja.SEM_REGISTO
                    config.guardarLoja(Config.Loja(id, loja?.optString("nome")?.takeIf { it.isNotEmpty() } ?: posto.getString("nome"), base,
                        anterior?.servidorExterno ?: "", posto.getInt("terminalId"), posto.getString("nome"), certificado, token), tornarActual = true)
                    finish()
                }.onFailure { estado.text = it.message ?: "Não foi possível ligar ao servidor." }
            }
        }
    }

    private data class Ligado(val base: String, val certificado: String, val posto: JSONObject, val loja: JSONObject?)

    /**
     * Se o servidor tiver HTTPS, o emparelhamento (e tudo o resto) já vai cifrado, com a autoridade local do servidor.
     * Com HTTPS indisponível (ex.: porta fechada), um endereço HTTP continua em HTTP.
     */
    private fun ligarComHttps(endereco: String, codigoLido: String, nome: String, anteriorToken: String): Ligado {
        val autoridade = LigacaoSegura.descobrir(endereco)
        if (autoridade == null && endereco.startsWith("https://"))
            throw IllegalStateException("Não foi possível confirmar o certificado de segurança do servidor. Use o endereço http:// do servidor.")
        if (autoridade != null) {
            val https = LigacaoSegura.enderecoHttps(endereco, autoridade.porta)
            try {
                return Ligado(https, autoridade.certificado, pedir(https, codigoLido, autoridade.certificado, nome, anteriorToken), identidade(https, autoridade.certificado))
            } catch (e: IllegalStateException) {
                if (endereco.startsWith("https://") || e.cause !is java.io.IOException) throw e
            }
        }
        return Ligado(endereco, "", pedir(endereco, codigoLido, "", nome, anteriorToken), identidade(endereco, ""))
    }

    /** Identidade da loja (identificador, nome); null nos servidores que ainda não a têm. */
    private fun identidade(endereco: String, certificado: String): JSONObject? = runCatching {
        val ligacao = LigacaoSegura.abrir("$endereco/api/loja", certificado)
        try {
            ligacao.connectTimeout = 5000
            ligacao.readTimeout = 5000
            if (ligacao.responseCode in 200..299) JSONObject(ligacao.inputStream.bufferedReader().use { it.readText() }) else null
        } finally {
            ligacao.disconnect()
        }
    }.getOrNull()

    private fun pedir(endereco: String, codigoLido: String, certificado: String, nome: String, anteriorToken: String): JSONObject {
        val ligacao = LigacaoSegura.abrir("$endereco/api/tablets/emparelhar", certificado)
        try {
            ligacao.requestMethod = "POST"
            ligacao.connectTimeout = 8000
            ligacao.readTimeout = 8000
            ligacao.doOutput = true
            ligacao.setRequestProperty("Content-Type", "application/json")
            val corpoPedido = JSONObject().put("codigo", codigoLido).put("nome", nome)
                .put("modelo", listOf(Build.MANUFACTURER, Build.MODEL).filter { !it.isNullOrBlank() }.joinToString(" ").ifEmpty { "Android" })
                .put("versao", versaoApp())
            if (anteriorToken.isNotEmpty()) corpoPedido.put("tokenAnterior", anteriorToken)
            ligacao.outputStream.use { it.write(corpoPedido.toString().toByteArray()) }
            val estadoHttp = ligacao.responseCode
            val corpo = (if (estadoHttp in 200..299) ligacao.inputStream else ligacao.errorStream)?.bufferedReader()?.use { it.readText() } ?: ""
            if (estadoHttp in 200..299) return JSONObject(corpo)
            throw IllegalStateException(runCatching { JSONObject(corpo).getString("detail") }.getOrDefault("O servidor recusou a ligação ($estadoHttp)."))
        } catch (e: java.io.IOException) {
            throw IllegalStateException("Não foi possível contactar o servidor. Verifique o endereço e a rede Wi-Fi.", e)
        } finally {
            ligacao.disconnect()
        }
    }

    @Suppress("DEPRECATION")
    private fun versaoApp(): String = runCatching { packageManager.getPackageInfo(packageName, 0).versionName ?: "" }.getOrDefault("")

    companion object {
        /** Texto mostrado no topo (motivo de voltar ao emparelhamento). */
        const val EXTRA_MENSAGEM = "mensagem"
    }
}
