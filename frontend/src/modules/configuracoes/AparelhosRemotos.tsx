import { useState } from 'react'
import { Check, MonitorSmartphone, UserX } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Etiqueta } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import { EVENTO_APARELHOS_REMOTOS, URL_APARELHOS_REMOTOS, type AparelhoRemoto } from '../../utils/aparelhosRemotos'
import { formatarDataHora } from '../../utils/formatar'

/** Aparelhos por onde se entrou de fora: os novos avisam no sino até alguém dizer que os conhece. */
export function AparelhosRemotos() {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const aparelhos = useDados(() => api.get<AparelhoRemoto[]>(URL_APARELHOS_REMOTOS), [])
  const [aProcessar, setAProcessar] = useState(false)

  const executar = async (a: AparelhoRemoto, accao: 'reconhecer' | 'expulsar', sucesso: string) => {
    setAProcessar(true)
    try {
      await api.post(`${URL_APARELHOS_REMOTOS}/${a.id}/${accao}`)
      await aparelhos.recarregar()
      window.dispatchEvent(new Event(EVENTO_APARELHOS_REMOTOS))
      avisos.sucesso(sucesso)
    } catch (e) {
      avisos.erro(mensagemErro(e))
    } finally {
      setAProcessar(false)
    }
  }

  const expulsar = (a: AparelhoRemoto) => {
    if (window.confirm(`Não reconhece este aparelho? As sessões abertas de ${a.utilizador} terminam em todo o lado (no prazo de 1 minuto). A seguir, reponha a palavra-passe em Utilizadores: quem a souber ainda pode tentar entrar.`))
      void executar(a, 'expulsar', 'Sessões terminadas. Reponha agora a palavra-passe em Utilizadores.')
  }

  return (
    <section className="cartao space-y-3 p-4" aria-label="Aparelhos que entraram de fora">
      <h3 className="flex items-center gap-2 font-semibold"><MonitorSmartphone className="h-5 w-5 text-primaria-700" aria-hidden /> Aparelhos que entraram de fora</h3>
      <p className="text-sm text-slate-600">Quando alguém entra num aparelho pela primeira vez, aparece um aviso no sino até dizer aqui que o conhece.</p>
      {aparelhos.erro && <Alerta tipo="erro">{aparelhos.erro}</Alerta>}
      {aparelhos.dados?.length === 0 && <p className="text-sm text-slate-500">Ainda ninguém entrou de fora.</p>}
      <ul className="divide-y divide-slate-100">
        {(aparelhos.dados ?? []).map((a) => (
          <li key={a.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-2 text-sm">
            <div className="min-w-0 flex-1">
              <p className="font-medium"><span translate="no">{a.utilizador}</span> · <span>{a.descricao}</span> {a.novo && <Etiqueta cor="amarelo">Novo</Etiqueta>}</p>
              <p className="text-xs text-slate-500">
                {`Primeira entrada ${formatarDataHora(a.primeiraEntradaUtc)} · última ${formatarDataHora(a.ultimaEntradaUtc)}`}{a.enderecoIp && <span translate="no"> · {a.enderecoIp}</span>}
              </p>
            </div>
            {a.novo && (
              <button type="button" className="btn-secundario" disabled={aProcessar || !podeGravar} onClick={() => void executar(a, 'reconhecer', 'Aparelho reconhecido.')}>
                <Check className="h-4 w-4" aria-hidden /> Conheço
              </button>
            )}
            <button type="button" className="btn-secundario text-red-700" disabled={aProcessar || !podeGravar} onClick={() => expulsar(a)}>
              <UserX className="h-4 w-4" aria-hidden /> Não reconheço
            </button>
          </li>
        ))}
      </ul>
    </section>
  )
}
