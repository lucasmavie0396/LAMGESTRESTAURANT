package com.lamgest.venda

import android.annotation.SuppressLint
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import org.json.JSONObject
import java.io.File
import java.security.MessageDigest
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.concurrent.thread

/**
 * Actualização da app pedida em Configurações → Postos: descarrega a APK do servidor da loja, confirma que é mesmo esta app,
 * mais recente e com a mesma assinatura, e entrega-a ao instalador do Android (que volta a confirmar a assinatura).
 */
class ActualizadorApp(private val contexto: Context, private val avisar: (estado: String, mensagem: String) -> Unit) {
    /** Versão instalada, lida do ficheiro que a compilação põe na app (o mesmo que o servidor lê da APK). */
    fun versao(): String = runCatching { contexto.assets.open("lamgest-app.json").bufferedReader().use { it.readText() } }.getOrDefault("")

    /** [pedido]: o que o servidor respondeu ({ versao, codigo, tamanho, sha256 }). O andamento segue por [avisar]. */
    fun actualizar(base: String, certificado: String, pedido: String) {
        if (!autorizada()) {
            avisar("permissao", "Autorize a app a instalar actualizações, volte aqui e toque de novo em «Actualizar agora».")
            return
        }
        if (!aCorrer.compareAndSet(false, true)) return
        ouvinte = avisar
        thread {
            val ficheiro = File(contexto.cacheDir, "actualizacao.apk")
            try {
                avisar("a-descarregar", "")
                val dados = JSONObject(pedido)
                descarregar(base, certificado, dados.getLong("tamanho"), dados.getString("sha256"), ficheiro)
                confirmar(ficheiro)
                avisar("a-instalar", "")
                instalar(ficheiro)
            } catch (e: Exception) {
                avisar("erro", (e as? Recusa)?.message ?: if (e is java.io.IOException) "A descarga falhou. Verifique a rede e o espaço livre no aparelho."
                    else "Não foi possível instalar a actualização.")
            } finally {
                ficheiro.delete()
                aCorrer.set(false) // entregue ao instalador: se a confirmação ficar por responder, pode tentar-se de novo
            }
        }
    }

    private class Recusa(mensagem: String) : Exception(mensagem)

    /** Android 8+: cada app precisa de autorização para instalar; abre a definição dela (uma só vez por aparelho). */
    private fun autorizada(): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O || contexto.packageManager.canRequestPackageInstalls()) return true
        val pacote = Uri.parse("package:${contexto.packageName}")
        for (accao in listOf(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Settings.ACTION_APPLICATION_DETAILS_SETTINGS))
            if (runCatching { contexto.startActivity(Intent(accao, pacote).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isSuccess) break
        return false
    }

    private fun descarregar(base: String, certificado: String, tamanho: Long, sha256: String, destino: File) {
        val ligacao = LigacaoSegura.abrir("$base/api/app-venda/LAMGest-Venda.apk", certificado)
        try {
            ligacao.connectTimeout = 8000
            ligacao.readTimeout = 30_000
            if (ligacao.responseCode != 200) throw Recusa("O servidor não entregou a app (${ligacao.responseCode}).")
            val resumo = MessageDigest.getInstance("SHA-256")
            var lidos = 0L
            ligacao.inputStream.use { entrada ->
                destino.outputStream().use { saida ->
                    val bloco = ByteArray(64 * 1024)
                    while (true) {
                        val n = entrada.read(bloco)
                        if (n < 0) break
                        lidos += n
                        if (lidos > tamanho) break
                        resumo.update(bloco, 0, n)
                        saida.write(bloco, 0, n)
                    }
                }
            }
            if (lidos != tamanho || resumo.digest().joinToString("") { "%02x".format(it) } != sha256.lowercase())
                throw Recusa("O ficheiro chegou incompleto. Tente de novo.")
        } finally {
            ligacao.disconnect()
        }
    }

    @Suppress("DEPRECATION")
    @SuppressLint("PackageManagerGetSignatures")
    private fun confirmar(ficheiro: File) {
        val gestor = contexto.packageManager
        val nova = gestor.getPackageArchiveInfo(ficheiro.path, PackageManager.GET_SIGNATURES)
        val actual = gestor.getPackageInfo(contexto.packageName, PackageManager.GET_SIGNATURES)
        if (nova == null || nova.packageName != contexto.packageName) throw Recusa("O ficheiro do servidor não é a app de venda.")
        if (nova.versionCode <= actual.versionCode) throw Recusa("Este aparelho já tem a versão do servidor ou uma mais recente.")
        // Há versões do Android que não lêem as assinaturas de um ficheiro: aí decide o instalador.
        val assinaturas = nova.signatures?.toSet() ?: return
        if (assinaturas.isNotEmpty() && assinaturas != actual.signatures?.toSet())
            throw Recusa("A app do servidor tem outra assinatura. Desinstale esta app e instale a nova pelo QR code de Configurações → Postos.")
    }

    private fun instalar(ficheiro: File) {
        val instalador = contexto.packageManager.packageInstaller
        val parametros = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
            setAppPackageName(contexto.packageName)
            // Android 12+: uma app que se actualiza a si própria pode dispensar o toque em «Instalar» (se o Android o permitir).
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
        }
        val id = instalador.createSession(parametros)
        try {
            instalador.openSession(id).use { sessao ->
                sessao.openWrite("app", 0, ficheiro.length()).use { saida ->
                    ficheiro.inputStream().use { it.copyTo(saida) }
                    sessao.fsync(saida)
                }
                val mutavel = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) PendingIntent.FLAG_MUTABLE else 0
                val resposta = PendingIntent.getBroadcast(contexto, id, Intent(contexto, RespostaInstalador::class.java), PendingIntent.FLAG_UPDATE_CURRENT or mutavel)
                sessao.commit(resposta.intentSender)
            }
        } catch (e: Exception) {
            runCatching { instalador.abandonSession(id) }
            throw e
        }
    }

    companion object {
        private val aCorrer = AtomicBoolean(false)

        /** Recebe o resultado do instalador ([RespostaInstalador]) enquanto a app está aberta. */
        @Volatile internal var ouvinte: ((String, String) -> Unit)? = null
    }
}

/** Resposta do instalador do Android: pede a confirmação ao utilizador ou diz porque não instalou. */
class RespostaInstalador : BroadcastReceiver() {
    @Suppress("DEPRECATION")
    override fun onReceive(contexto: Context, intencao: Intent) {
        when (intencao.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                val confirmar = intencao.getParcelableExtra<Intent>(Intent.EXTRA_INTENT)
                if (confirmar == null || runCatching { contexto.startActivity(confirmar.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }.isFailure)
                    ActualizadorApp.ouvinte?.invoke("erro", "O Android não abriu a confirmação da instalação.")
            }
            PackageInstaller.STATUS_SUCCESS -> Unit // a app fecha e volta a abrir na versão nova (ver ArranqueAparelho)
            PackageInstaller.STATUS_FAILURE_ABORTED -> ActualizadorApp.ouvinte?.invoke("cancelada", "")
            PackageInstaller.STATUS_FAILURE_STORAGE -> ActualizadorApp.ouvinte?.invoke("erro", "Sem espaço livre no aparelho.")
            PackageInstaller.STATUS_FAILURE_CONFLICT, PackageInstaller.STATUS_FAILURE_INCOMPATIBLE ->
                ActualizadorApp.ouvinte?.invoke("erro", "O Android recusou a app nova por ser incompatível com a instalada.")
            else -> ActualizadorApp.ouvinte?.invoke("erro", "O Android não instalou a actualização.")
        }
    }
}
