import { useEffect, useRef, useState } from 'react'
import { FileUp, Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro } from '../../hooks/useDados'
import type { EstadoLicencaDto, LicencaDto, LicencaLidaDto } from '../../types/api'
import { MODULOS_LICENCA } from '../../utils/permissoes'

const data = (iso: string) => new Intl.DateTimeFormat('pt-MZ', { timeZone: 'UTC' }).format(new Date(`${iso}T00:00:00Z`))
const modulos = (excluidos: string[] | null | undefined) =>
  excluidos?.length ? `Sem ${MODULOS_LICENCA.filter((m) => excluidos.includes(m.codigo)).map((m) => m.nome).join(', ')}` : 'Todos'

/**
 * Retirar a licença em uso, para corrigir um erro: trocar já por outra, só retirar, ou voltar a pôr uma do histórico (`repor`).
 * Pede o código de instalação; o servidor só aceita o pedido no próprio computador do servidor.
 */
export function TrocarLicenca({ actual, repor, aoFechar, aoMudar }: {
  actual: EstadoLicencaDto | null
  repor?: LicencaDto
  aoFechar: () => void
  aoMudar: () => void
}) {
  const { estado: ligacao } = useLigacao()
  const avisos = useAvisos()
  const [trocar, setTrocar] = useState(true)
  const [texto, setTexto] = useState('')
  const [lida, setLida] = useState<LicencaLidaDto | null>(null)
  const [erroLicenca, setErroLicenca] = useState<string | null>(null)
  const [motivo, setMotivo] = useState('')
  const [codigo, setCodigo] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [aEnviar, setAEnviar] = useState(false)
  const ficheiro = useRef<HTMLInputElement>(null)
  const licencaId = repor?.licencaId ?? null
  const temActual = !!actual?.nuit

  // Mostra o que a licença nova diz assim que é colada, antes de pedir a troca.
  useEffect(() => {
    let cancelado = false
    setLida(null)
    setErroLicenca(null)
    if (!licencaId && !texto.trim()) return
    const espera = setTimeout(() => {
      api.post<LicencaLidaDto>('/api/licenca/ler', { texto: licencaId ? null : texto, licencaId })
        .then((l) => { if (!cancelado) setLida(l) })
        .catch((e: unknown) => { if (!cancelado) setErroLicenca(mensagemErro(e, 'Não foi possível ler a licença.')) })
    }, 300)
    return () => { cancelado = true; clearTimeout(espera) }
  }, [texto, licencaId])

  const lerFicheiro = async (f: File | undefined) => {
    if (!f) return
    if (f.size > 10_000) return setErroLicenca('O ficheiro não parece uma licença LAMGest.')
    setTexto((await f.text()).trim())
  }

  const enviar = async () => {
    setErro(null)
    setAEnviar(true)
    try {
      if (trocar) await api.post('/api/licenca/trocar', { codigo, motivo: motivo.trim(), texto: licencaId ? null : texto, licencaId })
      else await api.post('/api/licenca/retirar', { codigo, motivo: motivo.trim() })
      avisos.sucesso(trocar ? 'Licença trocada. Os dados do estabelecimento não foram alterados.' : 'Licença retirada. Active outra para voltar a vender.')
      aoMudar()
      aoFechar()
    } catch (e) {
      setErro(mensagemErro(e, 'Não foi possível retirar a licença.'))
      setCodigo('')
    } finally {
      setAEnviar(false)
    }
  }

  const pronto = ligacao === 'ligado' && !!codigo && motivo.trim().length >= 3 && (!trocar || !!lida)
  const linhas = lida ? [
    { nome: 'Nome', actual: actual?.nomeComercial, nova: lida.nomeComercial },
    { nome: 'NUIT', actual: actual?.nuit, nova: lida.nuit },
    { nome: 'Válida até', actual: actual?.validaAte && data(actual.validaAte), nova: data(lida.validaAte) },
    { nome: 'Módulos', actual: temActual ? modulos(actual?.modulosExcluidos) : null, nova: modulos(lida.modulosExcluidos) },
  ] : []

  return (
    <Modal titulo={repor ? 'Voltar a pôr a licença' : 'Retirar licença'} aoFechar={aoFechar}
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="submit" form="form-licenca" className={trocar ? 'btn-primario' : 'btn-perigo'} disabled={aEnviar || !pronto}>
            {aEnviar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            {repor ? 'Pôr esta licença' : trocar ? 'Trocar licença' : 'Retirar licença'}
          </button>
        </>
      }>
      <form id="form-licenca" noValidate className="space-y-4" onSubmit={(e) => { e.preventDefault(); if (pronto && !aEnviar) void enviar() }}>
        <p className="text-sm text-slate-600">Vendas, clientes, produtos, stock e utilizadores não são alterados.</p>
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
        {!repor && (
          <fieldset className="space-y-2">
            <legend className="sr-only">O que fazer</legend>
            {[{ valor: true, nome: 'Trocar já por outra licença' }, { valor: false, nome: 'Só retirar' }].map((o) => (
              <label key={o.nome} className={`flex cursor-pointer items-center gap-3 rounded-lg border-2 p-3 ${o.valor === trocar ? 'border-primaria-600 bg-primaria-50' : 'border-slate-200'}`}>
                <input type="radio" name="accaoLicenca" checked={o.valor === trocar} onChange={() => setTrocar(o.valor)} /> {o.nome}
              </label>
            ))}
          </fieldset>
        )}
        {!trocar && <Alerta tipo="aviso">As vendas e gravações ficam bloqueadas até activar outra licença. A consulta e os relatórios continuam.</Alerta>}
        {trocar && !repor && (
          <div>
            <label htmlFor="licencaNova" className="rotulo">Licença nova</label>
            <textarea id="licencaNova" className="campo min-h-20 py-2 font-mono text-xs" value={texto} onChange={(e) => setTexto(e.target.value)}
              placeholder="LAMGEST1.…" spellCheck={false} />
            <button type="button" className="btn-secundario mt-2" onClick={() => ficheiro.current?.click()}>
              <FileUp className="h-4 w-4" aria-hidden /> Carregar ficheiro .lic
            </button>
            <input ref={ficheiro} type="file" accept=".lic,.txt" className="hidden" onChange={(e) => { void lerFicheiro(e.target.files?.[0]); e.target.value = '' }} />
          </div>
        )}
        {trocar && erroLicenca && <Alerta tipo="erro">{erroLicenca}</Alerta>}
        {trocar && lida && (
          <>
            <table className="w-full text-left text-sm" aria-label="Comparação das licenças">
              <thead className="text-slate-600">
                <tr className="border-b border-slate-200">
                  <th scope="col" className="py-1.5"><span className="sr-only">Campo</span></th>
                  {temActual && <th scope="col" className="py-1.5">Actual</th>}
                  <th scope="col" className="py-1.5">Nova</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {linhas.map((l) => (
                  <tr key={l.nome}>
                    <th scope="row" className="py-1.5 pr-2 font-normal text-slate-600">{l.nome}</th>
                    {temActual && <td className="py-1.5 pr-2">{l.actual}</td>}
                    <td className={`py-1.5 ${temActual && l.actual !== l.nova ? 'font-semibold text-amber-700' : ''}`}>{l.nova}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {temActual && actual?.validaAte && lida.validaAte < actual.validaAte &&
              <Alerta tipo="aviso">A licença nova termina antes da actual.</Alerta>}
            {temActual && lida.nuit !== actual?.nuit &&
              <Alerta tipo="aviso">O NUIT é diferente: os próximos documentos saem com o nome e o NUIT da licença nova. Os já emitidos não mudam.</Alerta>}
          </>
        )}
        <div>
          <label htmlFor="motivoLicenca" className="rotulo">Motivo</label>
          <input id="motivoLicenca" className="campo" maxLength={200} value={motivo} onChange={(e) => setMotivo(e.target.value)} placeholder="Ex.: data de validade errada" />
        </div>
        <div>
          <label htmlFor="codigoLicenca" className="rotulo">Código de instalação</label>
          <input id="codigoLicenca" type="password" autoComplete="off" maxLength={100} className="campo" value={codigo} onChange={(e) => setCodigo(e.target.value)} />
          <p className="mt-1 text-xs text-slate-500">É o código da LAM Company, o mesmo da instalação.</p>
        </div>
      </form>
    </Modal>
  )
}
