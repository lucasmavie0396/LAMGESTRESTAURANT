import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Loader2 } from 'lucide-react'
import { api } from '../api/cliente'
import { Alerta, ErroCampo, Modal } from '../components/ui'
import { mensagemErro } from '../hooks/useDados'

interface AdministradorRecuperavel {
  id: number
  nomeUtilizador: string
  nomeCompleto: string
  activo: boolean
}

const esquema = z.object({
  novaPalavraPasse: z.string().min(8, 'A palavra-passe deve ter pelo menos 8 caracteres.'),
  confirmacao: z.string(),
}).refine((d) => d.novaPalavraPasse === d.confirmacao, { path: ['confirmacao'], message: 'As palavras-passe não coincidem.' })
type Dados = z.infer<typeof esquema>

/**
 * Administrador que perdeu a palavra-passe: confirma-se o código de instalação e define-se uma nova.
 * Só aparece no computador do servidor (o servidor recusa o pedido dos outros).
 */
export function RecuperarAdministrador({ aoFechar, aoRecuperar }: { aoFechar: () => void; aoRecuperar: (nomeUtilizador: string) => void }) {
  const [codigo, setCodigo] = useState('')
  const [administradores, setAdministradores] = useState<AdministradorRecuperavel[] | null>(null)
  const [escolhidoId, setEscolhidoId] = useState<number | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [aVerificar, setAVerificar] = useState(false)
  const { register, handleSubmit, formState } = useForm<Dados>({ resolver: zodResolver(esquema), defaultValues: { novaPalavraPasse: '', confirmacao: '' } })
  const escolhido = administradores?.find((a) => a.id === escolhidoId) ?? null

  const verificar = async () => {
    setErro(null)
    setAVerificar(true)
    try {
      const lista = await api.post<AdministradorRecuperavel[]>('/api/auth/recuperar/codigo', { codigo })
      setAdministradores(lista)
      setEscolhidoId(lista.length === 1 ? lista[0]!.id : null)
    } catch (e) {
      setErro(mensagemErro(e, 'Não foi possível verificar o código.'))
      setCodigo('')
    } finally {
      setAVerificar(false)
    }
  }

  const recuperar = handleSubmit(async (d) => {
    if (!escolhido) return
    setErro(null)
    try {
      await api.post('/api/auth/recuperar', { codigo, utilizadorId: escolhido.id, novaPalavraPasse: d.novaPalavraPasse })
      aoRecuperar(escolhido.nomeUtilizador)
    } catch (e) {
      setErro(mensagemErro(e, 'Não foi possível recuperar o administrador.'))
    }
  })

  const ocupado = aVerificar || formState.isSubmitting
  return (
    <Modal titulo="Recuperar administrador" aoFechar={aoFechar} largura="max-w-md"
      rodape={
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          <button type="submit" form="form-recuperar" className="btn-primario" disabled={ocupado || (administradores ? !escolhido : !codigo)}>
            {ocupado && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />}
            {administradores ? 'Guardar palavra-passe' : 'Continuar'}
          </button>
        </>
      }>
      {administradores === null ? (
        <form id="form-recuperar" noValidate className="space-y-4" onSubmit={(e) => { e.preventDefault(); void verificar() }}>
          <p className="text-sm text-slate-600">Para quando o único administrador perdeu a palavra-passe. É preciso o código de instalação do LAMGest: peça-o a quem instalou o sistema.</p>
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          <div>
            <label htmlFor="codigoInstalacao" className="rotulo">Código de instalação</label>
            <input id="codigoInstalacao" type="password" autoComplete="off" maxLength={100} className="campo" value={codigo} onChange={(e) => setCodigo(e.target.value)} />
          </div>
        </form>
      ) : (
        <form id="form-recuperar" noValidate className="space-y-4" onSubmit={recuperar}>
          {erro && <Alerta tipo="erro">{erro}</Alerta>}
          {administradores.length === 0 && <Alerta tipo="aviso">Não há nenhum utilizador com o perfil Administrador.</Alerta>}
          <fieldset className="space-y-2">
            <legend className="rotulo">Administrador</legend>
            {administradores.map((a) => (
              <label key={a.id} className={`flex cursor-pointer items-center gap-3 rounded-lg border-2 p-3 ${a.id === escolhidoId ? 'border-primaria-600 bg-primaria-50' : 'border-slate-200'}`}>
                <input type="radio" name="administrador" checked={a.id === escolhidoId} onChange={() => setEscolhidoId(a.id)} />
                <span>
                  <span className="block font-medium">{a.nomeCompleto}</span>
                  <span className="block text-sm text-slate-500">{a.nomeUtilizador}</span>
                  {!a.activo && <span className="block text-sm text-amber-700">Desactivado: volta a ficar activo.</span>}
                </span>
              </label>
            ))}
          </fieldset>
          {escolhido && (
            <>
              <div>
                <label htmlFor="recuperarNova" className="rotulo">Nova palavra-passe</label>
                <input id="recuperarNova" type="password" autoComplete="new-password" className={`campo ${formState.errors.novaPalavraPasse ? 'campo-erro' : ''}`} {...register('novaPalavraPasse')} />
                <ErroCampo mensagem={formState.errors.novaPalavraPasse?.message} />
              </div>
              <div>
                <label htmlFor="recuperarConfirmacao" className="rotulo">Confirmar a nova palavra-passe</label>
                <input id="recuperarConfirmacao" type="password" autoComplete="new-password" className={`campo ${formState.errors.confirmacao ? 'campo-erro' : ''}`} {...register('confirmacao')} />
                <ErroCampo mensagem={formState.errors.confirmacao?.message} />
              </div>
              <p className="text-xs text-slate-500">A conta fica desbloqueada e as sessões abertas deste utilizador terminam em 1 minuto. A recuperação fica na auditoria e os administradores são avisados.</p>
            </>
          )}
        </form>
      )}
    </Modal>
  )
}
