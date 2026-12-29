package com.lamgest.venda

import android.annotation.SuppressLint
import android.app.Activity
import android.app.AlertDialog
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.provider.Settings

/**
 * Definições do Android que evitam cortes na venda, pedidas uma vez ao utilizador do tablet:
 *  - dispensa da optimização de bateria (senão o Android suspende a app e a rede em segundo plano);
 *  - Android 10+: «Mostrar sobre outras apps», sem a qual a app não pode abrir sozinha quando o tablet liga.
 * Pergunta no máximo uma vez por arranque da app e nunca mais se o utilizador escolher «Não voltar a perguntar».
 */
object Protecoes {
    private const val CHAVE_NAO_PERGUNTAR = "protecoesNaoPerguntar"
    @Volatile private var perguntado = false

    private fun faltaBateria(contexto: Context): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.M) return false
        val energia = contexto.getSystemService(Context.POWER_SERVICE) as PowerManager
        return !energia.isIgnoringBatteryOptimizations(contexto.packageName)
    }

    private fun faltaAbrirSozinha(contexto: Context): Boolean =
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q && !Settings.canDrawOverlays(contexto)

    fun pedirSeFaltar(actividade: Activity, config: Config) {
        if (perguntado || !config.emparelhado) return
        val prefs = actividade.getSharedPreferences("lamgest", Context.MODE_PRIVATE)
        if (prefs.getBoolean(CHAVE_NAO_PERGUNTAR, false)) return
        val bateria = faltaBateria(actividade)
        val abrir = faltaAbrirSozinha(actividade)
        if (!bateria && !abrir) return
        perguntado = true
        val passos = buildList {
            if (bateria) add("• Não limitar a bateria desta app (o Android deixa de a suspender e de cortar a rede).")
            if (abrir) add("• Permitir «Mostrar sobre outras apps», para a venda abrir sozinha quando o tablet liga (ex.: depois de um corte de energia).")
        }
        AlertDialog.Builder(actividade)
            .setTitle("Venda sem cortes de ligação")
            .setMessage("Para este tablet se manter ligado ao servidor:\n\n" + passos.joinToString("\n\n"))
            .setPositiveButton("Configurar") { _, _ -> abrirDefinicao(actividade, bateria) }
            .setNeutralButton("Não voltar a perguntar") { _, _ -> prefs.edit().putBoolean(CHAVE_NAO_PERGUNTAR, true).apply() }
            .setNegativeButton("Agora não", null)
            .show()
    }

    /** Abre a definição em falta (primeiro a bateria; a outra fica para a próxima vez que a app abrir). */
    @SuppressLint("BatteryLife")
    private fun abrirDefinicao(actividade: Activity, bateria: Boolean) {
        val pacote = Uri.parse("package:${actividade.packageName}")
        val intencao = if (bateria) Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, pacote)
            else Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, pacote)
        if (bateria) perguntado = false // ao voltar, pergunta pela outra definição se ainda faltar
        runCatching { actividade.startActivity(intencao) }
            .onFailure { runCatching { actividade.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, pacote)) } }
    }
}

/**
 * Tablet ligado (ex.: depois de um corte de energia) ou app acabada de actualizar: abre a venda sozinha, se o aparelho estiver emparelhado.
 * No Android 10+ só funciona com «Mostrar sobre outras apps» (ver [Protecoes]).
 */
class ArranqueAparelho : BroadcastReceiver() {
    override fun onReceive(contexto: Context, intencao: Intent) {
        if (intencao.action != Intent.ACTION_BOOT_COMPLETED && intencao.action != Intent.ACTION_MY_PACKAGE_REPLACED) return
        if (!Config(contexto).emparelhado) return
        runCatching {
            contexto.startActivity(Intent(contexto, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        }
    }
}
