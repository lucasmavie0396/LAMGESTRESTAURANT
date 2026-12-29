import { useCallback, useEffect, useRef, useState } from 'react'
import { api, query } from '../../api/cliente'
import { useLigacao } from '../../contexts/LigacaoContext'
import { useEvento } from '../../contexts/TempoRealContext'
import type { Categoria, ConfiguracoesPublicas, GrupoPos, Mesa, NomeClienteMesa, Pagina, Produto, Zona } from '../../types/api'
import type { ContaCopia, CopiaPos } from '../../types/vendas'
import { mesasDoPosto } from '../../utils/mesas'
import { lerTerminalLocal } from '../../utils/terminalLocal'

/** Última imagem das mesas e do menu, para consultar e anotar pedidos sem servidor. */
export interface CopiaMesas {
  geradaEmUtc: string
  mesas: Mesa[]
  zonas: Zona[]
  contas: ContaCopia[]
}
export interface CopiaMenu {
  categorias: Categoria[]
  produtos: Produto[]
  acompanhamentos: Record<number, GrupoPos[]>
  nomeCliente: NomeClienteMesa
}

const ESPERA_EVENTO_MS = 2_000
const INTERVALO_MS = 60_000
const INTERVALO_MENU_MS = 10 * 60_000
const POR_PAGINA = 200

async function lerMesas(): Promise<CopiaMesas> {
  const [copia, mesas, zonas] = await Promise.all([api.get<CopiaPos>('/api/pos/copia'), api.get<Mesa[]>('/api/mesas'), api.get<Zona[]>('/api/zonas')])
  return { geradaEmUtc: copia.geradaEmUtc, contas: copia.contas, zonas, mesas: mesasDoPosto(mesas, zonas, lerTerminalLocal()) }
}

async function lerMenu(): Promise<CopiaMenu> {
  const base = { activo: true, pos: true, terminalId: lerTerminalLocal() }
  const [categorias, publicas, grupos] = await Promise.all([
    api.get<Categoria[]>('/api/categorias' + query({ pos: true, terminalId: base.terminalId })),
    api.get<ConfiguracoesPublicas>('/api/configuracoes/publicas'),
    api.get<{ produtoId: number; grupos: GrupoPos[] }[]>('/api/pos/copia/acompanhamentos'),
  ])
  const produtos: Produto[] = []
  for (let pagina = 1; ; pagina++) {
    const r = await api.get<Pagina<Produto>>('/api/produtos' + query({ ...base, pagina, tamanho: POR_PAGINA }))
    produtos.push(...r.itens)
    if (r.itens.length === 0 || produtos.length >= r.total) break
  }
  return { categorias, produtos, acompanhamentos: Object.fromEntries(grupos.map((g) => [g.produtoId, g.grupos])), nomeCliente: publicas.pos?.nomeClienteMesa ?? 'nao' }
}

/**
 * Mantém a cópia em dia enquanto há servidor (a cada alteração e, por segurança, de minuto a minuto) e guarda a última quando ele
 * cai. Vive só na memória da app aberta: sair, trocar de utilizador ou fechar a app apaga-a.
 */
export function useCopiaMesas(activo: boolean, utilizadorId: number | undefined) {
  const { estado } = useLigacao()
  const ligado = estado === 'ligado'
  const [mesas, setMesas] = useState<CopiaMesas | null>(null)
  const [menu, setMenu] = useState<CopiaMenu | null>(null)
  /** A cópia já foi lida depois de o servidor voltar (antes disso não se decide para onde vai um pedido em espera). */
  const [actual, setActual] = useState(false)
  // Cada mudança de utilizador ou de ligação invalida as leituras em curso.
  const vez = useRef(0)

  const actualizarMesas = useCallback(async () => {
    const minha = vez.current
    try {
      const nova = await lerMesas()
      if (minha !== vez.current) return
      setMesas(nova)
      setActual(true)
    } catch { /* fica a última; o próximo aviso ou minuto volta a tentar */ }
  }, [])

  useEffect(() => { setMesas(null); setMenu(null) }, [activo, utilizadorId])

  useEffect(() => {
    vez.current++
    setActual(false)
    if (!activo || !ligado) return
    const minha = vez.current
    const actualizarMenu = async () => {
      try {
        const novo = await lerMenu()
        if (minha === vez.current) setMenu(novo)
      } catch { /* idem */ }
    }
    void actualizarMesas()
    void actualizarMenu()
    const a = window.setInterval(() => void actualizarMesas(), INTERVALO_MS)
    const b = window.setInterval(() => void actualizarMenu(), INTERVALO_MENU_MS)
    return () => {
      window.clearInterval(a)
      window.clearInterval(b)
    }
  }, [activo, ligado, utilizadorId, actualizarMesas])

  // Muitas alterações seguidas (uma conta a ser lançada) dão uma só leitura.
  const espera = useRef<number | undefined>(undefined)
  const pedir = () => {
    if (!activo || !ligado || espera.current !== undefined) return
    espera.current = window.setTimeout(() => { espera.current = undefined; void actualizarMesas() }, ESPERA_EVENTO_MS)
  }
  useEffect(() => () => window.clearTimeout(espera.current), [])
  useEvento('pedidoAlterado', pedir)
  useEvento('mesasAlteradas', pedir)
  useEvento('religado', pedir)

  return { mesas, menu, actual, actualizar: actualizarMesas }
}
