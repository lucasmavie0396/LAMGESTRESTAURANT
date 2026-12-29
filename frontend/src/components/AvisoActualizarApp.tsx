import { useCallback, useEffect, useState } from 'react'
import { api } from '../api/cliente'
import { useLigacao } from '../contexts/LigacaoContext'
import type { VersaoAppVenda } from '../types/api'
import { pda } from '../utils/pda'
import { usePedidosEspera } from '../utils/pedidosEspera'
import { useVendaEmCurso } from '../utils/vendaEmCurso'

/** Intervalo a que o tablet diz a sua versão ao servidor e pergunta se há uma actualização pedida. */
const INTERVALO_MS = 60_000

interface VersaoInstalada { versao: string; chaveFixa: boolean }

/** Versão da app deste tablet; null no computador e nas apps antigas, que não se actualizam daqui. */
function lerVersao(): VersaoInstalada | null {
  try {
    const p = pda()
    const v = p?.versaoApp && p.actualizarApp ? (JSON.parse(p.versaoApp()) as VersaoInstalada) : null
    return v?.versao ? { versao: v.versao, chaveFixa: v.chaveFixa === true } : null
  } catch {
    return null
  }
}

/**
 * App dos tablets: faixa com a actualização que a gestão pediu em Configurações → Postos. Só aparece sem venda aberta no ecrã e
 * sem pedidos em espera, porque a instalação fecha a app. Quem está com o tablet é que toca em «Actualizar agora».
 */
export function AvisoActualizarApp() {
  const { estado } = useLigacao()
  const vendaEmCurso = useVendaEmCurso()
  const espera = usePedidosEspera()
  const [instalada] = useState(lerVersao)
  const [nova, setNova] = useState<VersaoAppVenda | null>(null)
  const [aDescarregar, setADescarregar] = useState(false)
  const [mensagem, setMensagem] = useState('')
  const ligado = estado === 'ligado'

  const dizer = useCallback(async (erro: string | null = null) => {
    if (!instalada) return
    try {
      setNova((await api.post<{ actualizacao: VersaoAppVenda | null }>('/api/tablets/aparelho/app', { ...instalada, erro })).actualizacao)
    } catch {
      // Sem servidor ou servidor antigo: tenta-se na próxima volta.
    }
  }, [instalada])

  useEffect(() => {
    if (!instalada || !ligado) return
    void dizer()
    const id = window.setInterval(() => { if (document.visibilityState !== 'hidden') void dizer() }, INTERVALO_MS)
    return () => window.clearInterval(id)
  }, [instalada, ligado, dizer])

  useEffect(() => {
    if (!instalada) return
    const aoAndar = (e: Event) => {
      const { estado: passo, mensagem: texto } = JSON.parse((e as CustomEvent<string>).detail) as { estado: string; mensagem: string }
      setADescarregar(passo === 'a-descarregar')
      if (passo === 'a-instalar') setMensagem('Confirme «Instalar» no Android, se ele perguntar. A app fecha e volta a abrir.')
      else if (passo === 'cancelada') setMensagem('A instalação foi cancelada.')
      else setMensagem(texto)
      if (passo === 'erro') void dizer(texto)
    }
    window.addEventListener('lamgest-actualizacao', aoAndar)
    return () => window.removeEventListener('lamgest-actualizacao', aoAndar)
  }, [instalada, dizer])

  if (!nova || !ligado || vendaEmCurso || espera.length > 0) return null
  return (
    <div role="status" aria-label="Actualização da app" className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1 bg-primaria-50 px-4 py-2 text-center text-sm font-medium text-primaria-800">
      <span>Há uma versão nova da app deste tablet.{mensagem && <span className="block">{mensagem}</span>}</span>
      <button type="button" className="btn-primario min-h-11" disabled={aDescarregar}
        onClick={() => { setMensagem(''); pda()?.actualizarApp?.(JSON.stringify(nova)) }}>
        {aDescarregar ? 'A descarregar…' : 'Actualizar agora'}
      </button>
    </div>
  )
}
