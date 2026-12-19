import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api } from '../../api/cliente'
import { Alerta, Carregando, Modal } from '../../components/ui'
import { useAvisos } from '../../contexts/AvisosContext'
import { useLigacao } from '../../contexts/LigacaoContext'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { PostoEstado, UtilizadorDoPosto } from '../../types/api'

/** Quem aparece no ecrã de entrada de um posto (e dos seus tablets) e pode entrar nele. */
export function UtilizadoresPosto({ posto, aoFechar }: { posto: PostoEstado; aoFechar: (gravado?: boolean) => void }) {
  const avisos = useAvisos()
  const { podeGravar } = useLigacao()
  const lista = useDados(() => api.get<UtilizadorDoPosto[]>(`/api/utilizadores/posto/${posto.id}`), [posto.id])
  const [escolha, setEscolha] = useState<number[] | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [aGuardar, setAGuardar] = useState(false)
  const escolhidos = escolha ?? lista.dados?.filter((u) => u.aparece).map((u) => u.id) ?? []
  const alternar = (id: number) => setEscolha(escolhidos.includes(id) ? escolhidos.filter((x) => x !== id) : [...escolhidos, id])

  const guardar = async () => {
    setErro(null)
    setAGuardar(true)
    try {
      await api.put(`/api/utilizadores/posto/${posto.id}`, { utilizadores: escolhidos })
      avisos.sucesso(`Utilizadores do posto ${posto.nome} guardados.`)
      aoFechar(true)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGuardar(false)
    }
  }

  return (
    <Modal titulo={`Utilizadores do posto ${posto.nome}`} aoFechar={() => aoFechar()}
      rodape={<>
        <button type="button" className="btn-secundario" onClick={() => aoFechar()}>Cancelar</button>
        <button type="button" className="btn-primario" disabled={!podeGravar || aGuardar || escolha === null} onClick={() => void guardar()}>
          {aGuardar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Guardar
        </button>
      </>}>
      <p className="mb-3 text-sm text-slate-600">
        Só os marcados aparecem na entrada deste posto e dos tablets ligados a ele, e só eles podem entrar aqui.
        Quem gere o sistema (ex.: Administrador) entra em qualquer posto e não está nesta lista.
      </p>
      {(erro ?? lista.erro) && <div className="mb-3"><Alerta tipo="erro">{erro ?? lista.erro}</Alerta></div>}
      {!lista.dados && !lista.erro && <Carregando />}
      {lista.dados?.length === 0 && <p className="text-sm text-slate-500">Ainda não há utilizadores para escolher.</p>}
      <div className="space-y-2">
        {lista.dados?.map((u) => (
          <label key={u.id} className="flex min-h-11 items-center gap-3 rounded-lg px-2 ring-1 ring-slate-200">
            <input type="checkbox" className="h-5 w-5" checked={escolhidos.includes(u.id)} onChange={() => alternar(u.id)} />
            <span className="font-medium">{u.nome}</span>
            <span className="text-sm text-slate-500">{u.perfis.join(', ')}</span>
            {u.todosOsPostos && <span className="ml-auto text-xs text-slate-500">Todos os postos</span>}
          </label>
        ))}
      </div>
    </Modal>
  )
}
