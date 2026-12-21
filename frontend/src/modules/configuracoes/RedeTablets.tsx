import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { RedeServidor } from '../../types/api'

/**
 * Rede do servidor por onde os tablets se ligam, quando há mais do que uma (ex.: postos por cabo e tablets por Wi-Fi, com gamas diferentes).
 * Automática = como sempre: o tablet tem de estar na rede do posto. Com uma rede escolhida, o QR e a instalação da app usam só essa.
 */
export function RedeTablets({ aoMudar }: { aoMudar: () => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const rede = useDados(() => api.get<RedeServidor>('/api/configuracoes/postos/rede'), [])
  const [nova, setNova] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const redes = rede.dados?.redes ?? []
  const guardada = rede.dados?.redeTablets ?? ''
  const valor = nova ?? guardada
  const desligada = guardada !== '' && !redes.some((r) => r.rede === guardada)

  // Com uma só rede e nada escolhido não há o que decidir.
  if (!rede.dados ? !rede.erro : redes.length < 2 && !guardada) return null

  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put('/api/configuracoes', { valores: { 'tablets.rede': valor } })
      await rede.recarregar()
      setNova(null)
      avisos.sucesso('Rede dos tablets guardada.')
      aoMudar()
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <div className="cartao space-y-3 p-4" aria-label="Rede dos tablets">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-semibold">Rede dos tablets</h3>
        {rede.dados && (!guardada ? <Etiqueta cor="cinza">Automática</Etiqueta>
          : desligada ? <Etiqueta cor="vermelho">Desligada</Etiqueta> : <Etiqueta cor="verde">Escolhida</Etiqueta>)}
      </div>
      {rede.erro && <Alerta tipo="erro">{rede.erro}</Alerta>}
      <p className="text-sm text-slate-600">
        Este servidor pode estar em mais do que uma rede, por exemplo os postos por cabo e os tablets por Wi-Fi. Escolha a rede em que os tablets se ligam:
        o QR code e a instalação da app passam a usar o endereço do servidor nessa rede.
      </p>
      {desligada && (
        <Alerta tipo="aviso">O servidor não está ligado à rede escolhida para os tablets. Ligue o cabo ou o Wi-Fi dessa rede, ou escolha outra.</Alerta>
      )}
      <div className="flex flex-wrap items-end gap-2">
        <div className="min-w-64 flex-1">
          <label htmlFor="redeTablets" className="rotulo">Rede para ligar os tablets</label>
          <select id="redeTablets" className="campo" value={valor} disabled={!podeGravar || aGuardar} onChange={(e) => setNova(e.target.value)}>
            <option value="">Automática (a rede do posto)</option>
            {redes.map((r) => <option key={r.rede} value={r.rede} translate="no">{`${r.nome} · ${r.endereco} (${r.rede})`}</option>)}
            {desligada && <option value={guardada} translate="no">{guardada}</option>}
          </select>
        </div>
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || valor === guardada} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </div>
      <p className="text-xs text-slate-500">
        Os tablets já ligados continuam no endereço que têm. Para os mudar de rede, gere um código novo no posto e leia o QR code outra vez.
      </p>
    </div>
  )
}
