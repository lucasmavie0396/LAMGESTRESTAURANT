import type { ReactNode } from 'react'

/** Botões para ver só alguns (postos, zonas, tipos de pagamento). Nenhum ou todos marcados = todos (null). */
export function EscolhaGrupos({ titulo, rotulo, todos, opcoes, escolhidos, aoEscolher, textoTraduzivel }: {
  /** Nome do grupo para os leitores de ecrã, ex.: «Postos a ver». */
  titulo: string
  rotulo: string
  todos: string
  opcoes: { id: number; nome: string }[]
  /** Ids separados por vírgulas; null = todos. */
  escolhidos: string | null
  aoEscolher: (ids: string | null) => void
  /** Nomes de origem do sistema (ex.: «Dinheiro»), que têm tradução. */
  textoTraduzivel?: (o: { id: number; nome: string }) => boolean
}) {
  if (opcoes.length < 2) return null
  // Os botões seguem logo o toque, sem esperar pela resposta.
  const pedidos = new Set((escolhidos ?? '').split(','))
  const marcados = opcoes.filter((o) => pedidos.has(String(o.id))).map((o) => o.id)
  const alternar = (id: number) => {
    const novos = opcoes.filter((o) => (o.id === id ? !marcados.includes(id) : marcados.includes(o.id))).map((o) => o.id)
    aoEscolher(novos.length === 0 || novos.length === opcoes.length ? null : novos.join(','))
  }
  return (
    <div role="group" aria-label={titulo} className="flex flex-wrap items-center gap-2 print:hidden">
      <span className="text-sm text-slate-600">{rotulo}</span>
      <Escolha activo={marcados.length === 0} aoTocar={() => aoEscolher(null)}>{todos}</Escolha>
      {opcoes.map((o) => (
        <Escolha key={o.id} activo={marcados.includes(o.id)} aoTocar={() => alternar(o.id)}>
          {textoTraduzivel?.(o) ? o.nome : <span translate="no">{o.nome}</span>}
        </Escolha>
      ))}
    </div>
  )
}

function Escolha({ activo, aoTocar, children }: { activo: boolean; aoTocar: () => void; children: ReactNode }) {
  return (
    <button type="button" aria-pressed={activo} onClick={aoTocar}
      className={`min-h-11 rounded-full px-4 text-sm font-medium ${activo ? 'bg-primaria-600 text-white' : 'bg-superficie ring-1 ring-slate-300'}`}>{children}</button>
  )
}
