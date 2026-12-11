import { useRef, type ReactNode } from 'react'
import type { ElementoPlanta, Mesa, PlantaZona as Planta } from '../../types/api'
import { estiloNaPlanta, estiloQuadricula, retanguloDe, TIPOS_ELEMENTO, type VistaMesas } from '../../utils/planta'

/** Desenho de um elemento (parede, balcão...) no seu lugar da planta. */
export function DesenhoElemento({ elemento, colunas, linhas, classeExtra = '' }: { elemento: ElementoPlanta; colunas: number; linhas: number; classeExtra?: string }) {
  const tipo = TIPOS_ELEMENTO[elemento.tipo]
  const texto = elemento.texto || tipo.rotulo
  return (
    <div style={estiloNaPlanta({ x: elemento.x, y: elemento.y, l: elemento.largura, a: elemento.altura }, colunas, linhas)}
      className={`pointer-events-none flex items-center justify-center overflow-hidden text-xs ${tipo.classe} ${classeExtra}`} aria-hidden>
      {texto && <span className="truncate px-0.5">{texto}</span>}
    </div>
  )
}

/** Foto ou desenho da sala por baixo da planta (esbatida, para as mesas se lerem bem). */
export function FundoPlanta({ url }: { url: string | null | undefined }) {
  return url ? <img src={url} alt="" className="pointer-events-none absolute inset-0 h-full w-full rounded-xl object-fill opacity-40" /> : null
}

/**
 * Planta de uma zona (só leitura): fundo, elementos e as mesas desenhadas no seu lugar, cada uma desenhada por <paramref name="mesa"/>.
 * A largura mínima mantém as mesas legíveis em ecrãs pequenos (desliza para o lado).
 * Com <paramref name="aoLargarSobre"/>, arrastar uma mesa para cima de outra chama-o (ex.: transferir ou juntar contas no POS).
 */
export function PlantaZona({ mesas, colunas, linhas, planta, rotulo, mesa, aoLargarSobre, podeArrastar }: {
  mesas: Mesa[]
  colunas: number
  linhas: number
  planta?: Planta | null
  rotulo: string
  mesa: (m: Mesa, redonda: boolean) => ReactNode
  aoLargarSobre?: (origem: Mesa, destino: Mesa) => void
  podeArrastar?: (m: Mesa) => boolean
}) {
  const arrasto = useRef<{ mesa: Mesa; x: number; y: number; activo: boolean; el: HTMLElement } | null>(null)
  const ignorarClique = useRef(false)

  const largar = (x: number, y: number) => {
    const a = arrasto.current
    arrasto.current = null
    if (!a) return
    a.el.style.transform = ''
    a.el.style.zIndex = ''
    if (!a.activo) return
    // Depois de arrastar, o «clique» que o navegador gera ao largar não abre a mesa.
    ignorarClique.current = true
    setTimeout(() => { ignorarClique.current = false }, 0)
    const alvo = document.elementsFromPoint?.(x, y)?.map((el) => el.closest<HTMLElement>('[data-mesa-id]'))
      .find((el) => el && el !== a.el)
    const destino = alvo ? mesas.find((m) => String(m.id) === alvo.dataset.mesaId) : undefined
    if (destino && destino.id !== a.mesa.id) aoLargarSobre?.(a.mesa, destino)
  }

  return (
    <div className="overflow-x-auto">
      <div role="group" aria-label={rotulo} className="rounded-xl bg-slate-50 ring-1 ring-slate-200"
        style={{ ...estiloQuadricula(colunas, linhas, false), minWidth: `${colunas * 30}px` }}
        onClickCapture={(e) => { if (ignorarClique.current) { e.stopPropagation(); e.preventDefault() } }}
        onPointerMove={(e) => {
          const a = arrasto.current
          if (!a) return
          const dx = e.clientX - a.x
          const dy = e.clientY - a.y
          if (!a.activo && Math.hypot(dx, dy) < 8) return
          a.activo = true
          a.el.style.transform = `translate(${dx}px, ${dy}px)`
          a.el.style.zIndex = '20'
        }}
        onPointerUp={(e) => largar(e.clientX, e.clientY)}
        onPointerCancel={() => largar(-1, -1)}
        onPointerLeave={() => largar(-1, -1)}>
        <FundoPlanta url={planta?.fundoUrl} />
        {planta?.elementos.map((e, i) => <DesenhoElemento key={e.id ?? i} elemento={e} colunas={colunas} linhas={linhas} />)}
        {mesas.map((m) => {
          const r = retanguloDe(m)
          const arrastavel = !!aoLargarSobre && (podeArrastar?.(m) ?? true)
          return r && (
            <div key={m.id} data-mesa-id={m.id} style={estiloNaPlanta(r, colunas, linhas)} className={`p-0.5 ${arrastavel ? 'touch-none' : ''}`}
              onPointerDown={arrastavel ? (e) => {
                // Sem captura explícita: um toque simples continua a ser um clique na mesa (abre-a).
                arrasto.current = { mesa: m, x: e.clientX, y: e.clientY, activo: false, el: e.currentTarget }
              } : undefined}>
              {mesa(m, !!m.plantaRedonda)}
            </div>
          )
        })}
      </div>
    </div>
  )
}

/** Escolha «Lista | Planta» das mesas. */
export function EscolhaVistaMesas({ vista, aoMudar }: { vista: VistaMesas; aoMudar: (v: VistaMesas) => void }) {
  return (
    <div className="mb-2 inline-flex rounded-lg bg-slate-100 p-0.5 text-sm" role="group" aria-label="Mostrar as mesas">
      {(['lista', 'planta'] as const).map((v) => (
        <button key={v} type="button" aria-pressed={vista === v} onClick={() => aoMudar(v)}
          className={`min-h-9 rounded-md px-3 font-medium ${vista === v ? 'bg-superficie text-primaria-700 shadow-sm' : 'text-slate-600'}`}>
          {v === 'lista' ? 'Lista' : 'Planta'}
        </button>
      ))}
    </div>
  )
}
