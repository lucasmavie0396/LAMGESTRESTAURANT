import { useEffect, useRef, useState } from 'react'
import { NavLink } from 'react-router-dom'
import { Bell } from 'lucide-react'

/** Aviso mostrado no sino do topo (modo de testes, cópias de segurança, espaço, certificado, licença a expirar…). */
export interface Notificacao {
  chave: string
  nivel: 'aviso' | 'critico'
  /** Texto completo (o mesmo que antes aparecia na faixa do topo). */
  texto: string
  ligacao?: { para: string; rotulo: string }
}

/**
 * Sino de notificações: os avisos que não impedem de trabalhar ficam aqui em vez de faixas no topo de todos os ecrãs.
 * O número fica vermelho com algum aviso crítico; sem avisos o sino fica cinzento e sem número.
 */
export function SinoNotificacoes({ notificacoes }: { notificacoes: Notificacao[] }) {
  const [aberto, setAberto] = useState(false)
  const raiz = useRef<HTMLDivElement>(null)
  const total = notificacoes.length
  const critico = notificacoes.some((n) => n.nivel === 'critico')

  useEffect(() => {
    if (!aberto) return
    const fora = (e: MouseEvent) => { if (raiz.current && !raiz.current.contains(e.target as Node)) setAberto(false) }
    const tecla = (e: KeyboardEvent) => { if (e.key === 'Escape') setAberto(false) }
    document.addEventListener('mousedown', fora)
    document.addEventListener('keydown', tecla)
    return () => {
      document.removeEventListener('mousedown', fora)
      document.removeEventListener('keydown', tecla)
    }
  }, [aberto])

  const rotulo = total === 0 ? 'Notificações (nenhuma)' : `Notificações (${total})`

  return (
    <div ref={raiz} className="relative">
      <button type="button" className="btn-icone relative" aria-label={rotulo} title={rotulo} aria-expanded={aberto} aria-haspopup="dialog"
        onClick={() => setAberto((a) => !a)}>
        <Bell className={`h-5 w-5 ${total === 0 ? 'text-slate-400' : ''}`} aria-hidden />
        {total > 0 && (
          <span aria-hidden className={`absolute -right-1 -top-1 flex h-5 min-w-5 items-center justify-center rounded-full px-1 text-[11px] font-bold ${critico ? 'bg-red-600 text-white' : 'bg-amber-400 text-amber-950'}`}>
            {total}
          </span>
        )}
      </button>
      {aberto && (
        <div role="dialog" aria-label="Notificações" className="cartao absolute right-0 top-full z-50 mt-2 w-96 max-w-[90vw] space-y-2 p-3 shadow-lg">
          <p className="text-sm font-semibold">Notificações</p>
          {total === 0 && <p className="text-sm text-slate-500">Sem notificações.</p>}
          <ul className="space-y-2">
            {notificacoes.map((n) => (
              <li key={n.chave} className={`rounded-lg border-l-4 px-3 py-2 text-sm ${n.nivel === 'critico' ? 'border-red-600 bg-red-50 text-red-900' : 'border-amber-500 bg-amber-50 text-amber-900'}`}>
                <p>{n.texto}</p>
                {n.ligacao && (
                  <NavLink to={n.ligacao.para} className="mt-1 inline-block font-medium underline" onClick={() => setAberto(false)}>{n.ligacao.rotulo}</NavLink>
                )}
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  )
}
