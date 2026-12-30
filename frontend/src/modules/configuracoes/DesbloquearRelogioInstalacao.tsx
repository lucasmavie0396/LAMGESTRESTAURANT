import { useEffect, useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro } from '../../hooks/useDados'

const dataHora = (d: Date) => new Intl.DateTimeFormat('pt-MZ', { dateStyle: 'full', timeStyle: 'short' }).format(d)

/**
 * Bloqueio «relógio atrasado» resolvido no próprio servidor com o código de instalação, sem esperar pelo código da LAM Company.
 * Só abre no computador do servidor, por isso a data deste computador é a do servidor: confirma-se antes de desbloquear.
 */
export function DesbloquearRelogioInstalacao({ aoFechar, aoDesbloquear }: { aoFechar: () => void; aoDesbloquear: () => void }) {
  const { estado: ligacao } = useLigacao()
  const avisos = useAvisos()
  const [agora, setAgora] = useState(() => new Date())
  const [dataCerta, setDataCerta] = useState(false)
  const [motivo, setMotivo] = useState('')
  const [codigo, setCodigo] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aEnviar, setAEnviar] = useState(false)

  useEffect(() => {
    const id = window.setInterval(() => setAgora(new Date()), 1000)
    return () => window.clearInterval(id)
  }, [])

  const enviar = async () => {
    setErro(null)
    setAEnviar(true)
    try {
      await api.post('/api/licenca/desbloquear-relogio/instalacao', { codigo, motivo: motivo.trim() })
      avisos.sucesso('Relógio desbloqueado: o sistema voltou ao normal.')
      aoDesbloquear()
      aoFechar()
    } catch (e) {
      setErro(mensagemErro(e, 'Não foi possível desbloquear.'))
      setCodigo('')
    } finally {
      setAEnviar(false)
    }
  }

  const pronto = ligacao === 'ligado' && dataCerta && !!codigo && motivo.trim().length >= 3

  return (
    <Modal titulo="Desbloquear relógio" aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="submit" form="form-relogio" className="btn-primario" disabled={aEnviar || !pronto}>
            {aEnviar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Desbloquear
          </button>
        </>
      }>
      <form id="form-relogio" noValidate className="space-y-4" onSubmit={(e) => { e.preventDefault(); if (pronto && !aEnviar) void enviar() }}>
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        <div className="rounded-lg border-2 border-slate-200 p-3 text-center">
          <p className="text-sm text-slate-600">Data e hora deste servidor</p>
          <p className="text-lg font-semibold" translate="no" data-testid="data-servidor">{dataHora(agora)}</p>
        </div>
        <label className="flex min-h-11 cursor-pointer items-center gap-3 text-sm">
          <input type="checkbox" className="h-5 w-5" checked={dataCerta} onChange={(e) => setDataCerta(e.target.checked)} />
          <span>Confirmo que a data, o ano e a hora estão certos</span>
        </label>
        <div>
          <label htmlFor="motivoRelogio" className="rotulo">Motivo</label>
          <input id="motivoRelogio" className="campo" maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="Ex.: o relógio esteve adiantado por engano" />
        </div>
        <div>
          <label htmlFor="codigoRelogio" className="rotulo">Código de instalação</label>
          <input id="codigoRelogio" type="password" autoComplete="off" maxLength={100} className="campo" value={codigo} onChange={(e) => setCodigo(e.target.value)} />
          <p className="mt-1 text-xs text-slate-500">É o código da LAM Company, o mesmo da instalação.</p>
        </div>
      </form>
    </Modal>
  )
}
