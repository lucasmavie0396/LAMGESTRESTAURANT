import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { RedeServidor } from '../../types/api'
import { redeEscrita } from '../../utils/pda'

const POR_ROUTER = 'router'

/**
 * Rede em que os tablets estão, quando não é a dos postos (ex.: postos por cabo e tablets por Wi-Fi, com gamas diferentes).
 * Automática = qualquer rede do servidor. Com uma rede do servidor escolhida, o QR e a instalação da app usam só essa. Se o Wi-Fi ficar atrás de
 * outro router (o servidor só tem o cabo), indica-se a rede: os tablets usam o endereço do servidor na rede dos postos.
 */
export function RedeTablets({ aoMudar }: { aoMudar: () => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const rede = useDados(() => api.get<RedeServidor>('/api/configuracoes/postos/rede'), [])
  const [nova, setNova] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const redes = rede.dados?.redes ?? []
  const guardada = rede.dados?.redeTablets ?? ''
  const porRouter = !!rede.dados?.porRouter
  const [escrita, setEscrita] = useState<string | null>(null)
  const escolha = nova ?? (porRouter ? POR_ROUTER : guardada)
  const texto = escrita ?? (porRouter ? guardada : '')
  const valor = escolha === POR_ROUTER ? redeEscrita(texto) : escolha
  const alterada = valor !== guardada || (escolha === POR_ROUTER) !== porRouter
  const desligada = guardada !== '' && !porRouter && !redes.some((r) => r.rede === guardada)

  if (!rede.dados && !rede.erro) return null

  const guardar = async () => {
    setAGuardar(true)
    try {
      await api.put('/api/configuracoes', { valores: { 'tablets.rede': valor, 'tablets.rede-por-router': String(escolha === POR_ROUTER) } })
      await rede.recarregar()
      setNova(null)
      setEscrita(null)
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
        Os postos podem estar por cabo e os tablets por Wi-Fi, com gamas diferentes. Escolha a rede em que os tablets estão: o QR code e a instalação da app
        passam a usar o endereço do servidor que serve nessa rede.
      </p>
      {desligada && (
        <Alerta tipo="aviso">O servidor não está ligado à rede escolhida para os tablets. Ligue o cabo ou o Wi-Fi dessa rede, ou escolha outra.</Alerta>
      )}
      <div className="flex flex-wrap items-end gap-2">
        <div className="min-w-64 flex-1">
          <label htmlFor="redeTablets" className="rotulo">Rede para ligar os tablets</label>
          <select id="redeTablets" className="campo" value={escolha} disabled={!podeGravar || aGuardar} onChange={(e) => setNova(e.target.value)}>
            <option value="">Automática (qualquer rede do servidor)</option>
            {redes.map((r) => <option key={r.rede} value={r.rede} translate="no">{`${r.nome} · ${r.endereco} (${r.rede})`}</option>)}
            {desligada && <option value={guardada} translate="no">{guardada}</option>}
            <option value={POR_ROUTER}>Outra rede, atrás de um router (o servidor só tem o cabo)</option>
          </select>
        </div>
        {escolha === POR_ROUTER && (
          <div className="min-w-48">
            <label htmlFor="redeTabletsIp" className="rotulo">IP de um tablet ou rede dele</label>
            <input id="redeTabletsIp" className="campo" placeholder="192.168.50.23" maxLength={18} value={texto} disabled={!podeGravar || aGuardar}
              onChange={(e) => setEscrita(e.target.value)} />
          </div>
        )}
        <button type="button" className="btn-primario" disabled={aGuardar || !podeGravar || !alterada || (escolha === POR_ROUTER && !valor)} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </div>
      {escolha === POR_ROUTER && (
        <Alerta tipo="info">
          O router tem de deixar os tablets chegar ao servidor. Para confirmar, abra no Chrome de um tablet o endereço do servidor na rede dos postos
          {redes[0] && rede.dados && <strong translate="no">{` ${redes[0].endereco.split(', ')[0]}:${rede.dados.porta}`}</strong>}: tem de aparecer a entrada do sistema.
          Se não abrir, desligue no router o isolamento do Wi-Fi (rede de convidados) ou crie a rota entre as duas redes.
        </Alerta>
      )}
      <p className="text-xs text-slate-500">
        Os tablets já ligados continuam no endereço que têm. Para os mudar de rede, gere um código novo no posto e leia o QR code outra vez.
      </p>
    </div>
  )
}
