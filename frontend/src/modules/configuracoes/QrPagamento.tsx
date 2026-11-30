import { useState } from 'react'
import { ImageUp, Loader2, Trash2 } from 'lucide-react'
import { lerQrDaImagem, MAXIMO_QR, svgQr } from '../../utils/qrPagamento'

/**
 * Um QR code de pagamento (M-Pesa ou e-Mola): carrega-se a foto ou a captura do QR, lê-se o conteúdo e guarda-se só o conteúdo.
 * Nos documentos o QR é desenhado de novo a partir dele, nítido em qualquer impressora. A legenda (número, titular) sai por baixo.
 */
export function CampoQr({ id, nome, conteudo, legenda, aoMudarConteudo, aoMudarLegenda, desactivado }: {
  id: string
  nome: string
  conteudo: string
  legenda: string
  aoMudarConteudo: (valor: string) => void
  aoMudarLegenda: (valor: string) => void
  desactivado?: boolean
}) {
  const [aLer, setALer] = useState(false)
  const [erro, setErro] = useState<string | null>(null)

  const carregar = async (ficheiro: File | undefined) => {
    if (!ficheiro) return
    setErro(null)
    setALer(true)
    try {
      const lido = await lerQrDaImagem(ficheiro)
      if (!lido) setErro('Não foi encontrado nenhum QR code na imagem. Use uma foto nítida e de frente, ou a captura de ecrã do QR.')
      else if (lido.length > MAXIMO_QR) setErro(`Este QR tem mais de ${MAXIMO_QR} caracteres: não parece um QR de pagamento.`)
      else aoMudarConteudo(lido)
    } catch {
      setErro('Não foi possível abrir a imagem. Use uma foto JPG ou PNG.')
    } finally {
      setALer(false)
    }
  }

  return (
    <div className="rounded-lg border border-slate-200 p-3" role="group" aria-label={`QR code ${nome}`}>
      <p className="font-medium" translate="no">{nome}</p>
      <div className="mt-2 flex flex-wrap items-start gap-3">
        {conteudo ? (
          <div className="w-28 shrink-0 rounded border border-slate-200 bg-white p-1" data-testid={`${id}-imagem`}
            dangerouslySetInnerHTML={{ __html: svgQr(conteudo, '100%') }} />
        ) : (
          <div className="flex h-28 w-28 shrink-0 items-center justify-center rounded border border-dashed border-slate-300 text-center text-xs text-slate-400">Sem QR</div>
        )}
        <div className="min-w-0 flex-1 space-y-2">
          <div className="flex flex-wrap gap-2">
            <label className={`btn-secundario cursor-pointer ${desactivado || aLer ? 'pointer-events-none opacity-50' : ''}`}>
              {aLer ? <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> : <ImageUp className="h-4 w-4" aria-hidden />}
              {conteudo ? 'Trocar a foto do QR' : 'Carregar a foto do QR'}
              <input type="file" accept="image/*" className="sr-only" disabled={desactivado || aLer} aria-label={`Foto do QR code ${nome}`}
                onChange={(e) => { void carregar(e.target.files?.[0]); e.target.value = '' }} />
            </label>
            {conteudo && (
              <button type="button" className="btn-secundario" disabled={desactivado} onClick={() => { aoMudarConteudo(''); setErro(null) }}>
                <Trash2 className="h-4 w-4" aria-hidden /> Remover
              </button>
            )}
          </div>
          {conteudo && <p className="break-all font-mono text-xs text-slate-500" translate="no" title={conteudo}>{conteudo.length > 90 ? `${conteudo.slice(0, 90)}…` : conteudo}</p>}
          {erro && <p className="text-sm text-red-700" role="alert">{erro}</p>}
          <div>
            <label htmlFor={`${id}-legenda`} className="rotulo">Legenda por baixo do QR (opcional)</label>
            <input id={`${id}-legenda`} className="campo" maxLength={60} value={legenda} disabled={desactivado}
              placeholder="ex.: 84 123 4567 · Nome do titular" onChange={(e) => aoMudarLegenda(e.target.value)} />
          </div>
        </div>
      </div>
    </div>
  )
}
