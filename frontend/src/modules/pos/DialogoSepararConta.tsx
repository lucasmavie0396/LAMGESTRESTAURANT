import { useState } from 'react'
import { Loader2 } from 'lucide-react'
import { api, novaChaveIdempotencia } from '../../api/cliente'
import { Alerta, Modal } from '../../components/ui'
import { mensagemErro, useDados } from '../../hooks/useDados'
import type { LinhaSeparar, Mesa, Pedido, PedidoItem, ResultadoSeparacao } from '../../types/api'
import { formatarMoeda } from '../../utils/formatar'
import { lerContasMesa, nomeConta, passarContaInteira, type Destino } from './contasMesa'
import { AntesDepois, EscolhaDestino } from './EscolhaDestino'
import { EscolhaProdutos } from './EscolhaProdutos'
import { valorParte } from './valorParte'


/** O que fazer com a conta separada: deixá-la na mesa, imprimi-la ou pagá-la já; «mover» = os produtos foram para outra conta ou mesa. */
export type AccaoSeparar = 'separar' | 'imprimir' | 'pagar' | 'mover'

/**
 * «Separar a conta» / «Mover» de uma mesa: escolhe-se o que sai (a linha toda ou só algumas unidades) e para onde vai:
 * uma conta separada que fica na mesa, outra conta dela, ou outra mesa, livre ou com consumo. Com tudo escolhido, passa a conta inteira.
 * O servidor valida e recalcula tudo; a chave de idempotência é a mesma enquanto o diálogo está aberto.
 */
export function DialogoSepararConta({ pedido, itens: escolhidos, mesas, podeOutraMesa, podePagar = true, aoFechar, aoSeparar }: {
  pedido: Pedido
  /** «Mover» de um produto (as suas linhas): abre com ele já escolhido e só com ele na lista. */
  itens?: PedidoItem[]
  /** Mesas do posto (para «Outra mesa»); vazio esconde a opção. */
  mesas: Mesa[] | null
  podeOutraMesa: boolean
  podePagar?: boolean
  aoFechar: () => void
  /** `origem` null: a conta passou inteira. `onde`: nome do destino, para o aviso. */
  aoSeparar: (resultado: { origem: Pedido | null; destino: Pedido }, accao: AccaoSeparar, onde: string) => void
}) {
  const itens = pedido.itens.filter((i) => !i.cancelado)
  const visiveis = escolhidos ? itens.filter((i) => escolhidos.some((e) => e.id === i.id)) : itens
  const [escolha, setEscolha] = useState<Record<number, number>>(Object.fromEntries((escolhidos ?? []).map((i) => [i.id, i.quantidade])))
  const [destino, setDestino] = useState<Destino | null>(escolhidos ? null : { tipo: 'nova' })
  const [nome, setNome] = useState('')
  const contas = useDados(() => lerContasMesa(pedido.mesaId!), [pedido.mesaId])
  const [aGravar, setAGravar] = useState(false)
  const [erro, setErro] = useState<string | null>(null)
  const [chave] = useState(novaChaveIdempotencia)

  const linhas: LinhaSeparar[] = itens.filter((i) => (escolha[i.id] ?? 0) > 0).map((i) => ({ itemId: i.id, quantidade: escolha[i.id] }))
  const valor = itens.reduce((s, i) => s + valorParte(i, escolha[i.id] ?? 0), 0)
  const tudo = itens.length > 0 && itens.every((i) => (escolha[i.id] ?? 0) === i.quantidade)
  const nova = destino?.tipo === 'nova'
  const daNome = nova || (destino?.tipo === 'mesa' && !tudo)
  const podeSeparar = linhas.length > 0 && destino !== null && !(tudo && nova) && !aGravar

  const separar = async (accao: AccaoSeparar) => {
    if (!destino) return
    setAGravar(true)
    setErro(null)
    try {
      const onde = destino.tipo === 'nova' ? '' : destino.mesa ? `mesa ${destino.mesa.nome}` : `conta ${destino.tipo === 'conta' ? nomeConta(destino.conta) : ''}`
      if (tudo) return aoSeparar({ origem: null, destino: await passarContaInteira(pedido, destino) }, accao, onde)
      const r = await api.post<ResultadoSeparacao>(`/api/pedidos/${pedido.id}/separar`,
        {
          linhas, mesaDestinoId: destino.tipo === 'mesa' ? destino.mesa.id : null, pedidoDestinoId: destino.tipo === 'conta' ? destino.conta.id : null,
          novaConta: destino.tipo === 'mesa' && destino.mesa.estado === 'Ocupada', nome: daNome ? nome.trim() || null : null, motivo: null, rowVersion: pedido.rowVersion,
        },
        { 'Idempotency-Key': chave })
      aoSeparar(r, accao, onde)
    } catch (e) {
      setErro(mensagemErro(e))
    } finally {
      setAGravar(false)
    }
  }

  return (
    <Modal titulo={escolhidos?.length ? `Mover: ${escolhidos[0].nomeProduto}` : 'Separar a conta'} aoFechar={aoFechar} largura="max-w-3xl"
      rodape={(
        <>
          <button type="button" className="btn-secundario" onClick={aoFechar}>Cancelar</button>
          {nova ? (
            <>
              <button type="button" className="btn-secundario" disabled={!podeSeparar} onClick={() => void separar('imprimir')}>Separar e imprimir</button>
              <button type="button" className={podePagar ? 'btn-secundario' : 'btn-primario'} disabled={!podeSeparar} onClick={() => void separar('separar')}>Separar</button>
              {podePagar && (
                <button type="button" className="btn-primario" disabled={!podeSeparar} onClick={() => void separar('pagar')}>
                  {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Separar e pagar
                </button>
              )}
            </>
          ) : (
            <button type="button" className="btn-primario" disabled={!podeSeparar} onClick={() => void separar('mover')}>
              {aGravar && <Loader2 className="h-4 w-4 animate-spin" aria-hidden />} Mover
            </button>
          )}
        </>
      )}>
      <div className="grid gap-4">
        <p className="text-sm text-slate-600">Escolha o que sai desta conta (toque na quantidade ou em «Tudo»).</p>
        <EscolhaProdutos itens={visiveis} escolha={escolha} aoMudar={setEscolha} verbo="separar" />

        <EscolhaDestino mesaId={pedido.mesaId} mesaNome={pedido.mesaNome} contasMesa={(contas.dados ?? []).filter((c) => c.id !== pedido.id)}
          mesas={mesas} podeOutraMesa={podeOutraMesa} permitirNova destino={destino} aoMudar={setDestino} />
        {daNome && (
          <div>
            <label htmlFor="nomeContaNova" className="rotulo">Nome da conta nova (opcional)</label>
            <input id="nomeContaNova" className="campo" maxLength={150} value={nome} onChange={(e) => setNome(e.target.value)} placeholder="Ex.: Sr. João" />
          </div>
        )}

        <div className="flex items-center justify-between rounded-lg bg-slate-50 p-3 text-sm">
          <span className="text-slate-600">Valor a separar (aproximado)</span>
          <strong className="text-lg tabular-nums">{formatarMoeda(valor)}</strong>
        </div>
        <AntesDepois destino={destino} valor={valor} />
        {pedido.desconto > 0 && <p className="text-xs text-slate-500">O desconto da conta divide-se na proporção do que sai.</p>}
        {tudo && nova && <Alerta tipo="aviso">Escolheu tudo: escolha outra mesa ou outra conta, ou pague a conta toda.</Alerta>}
        {erro && <Alerta tipo="erro">{erro}</Alerta>}
      </div>
    </Modal>
  )
}
