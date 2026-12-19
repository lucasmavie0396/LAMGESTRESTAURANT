// Dicionário inglês, um ficheiro por módulo (comum.json: textos usados em vários; servidor.json: mensagens da API).
import type { Dicionario } from '../tradutor'
import auditoria from './auditoria.json'
import caixa from './caixa.json'
import cartoes from './cartoes.json'
import clientes from './clientes.json'
import compras from './compras.json'
import comum from './comum.json'
import configuracoes from './configuracoes.json'
import cozinha from './cozinha.json'
import delivery from './delivery.json'
import despesas from './despesas.json'
import facturacao from './facturacao.json'
import marcacoes from './marcacoes.json'
import menus from './menus.json'
import mesas from './mesas.json'
import pessoal from './pessoal.json'
import pos from './pos.json'
import produtos from './produtos.json'
import relatorios from './relatorios.json'
import reservas from './reservas.json'
import servidor from './servidor.json'
import stock from './stock.json'
import utilizadores from './utilizadores.json'
import visor from './visor.json'

export const partes: Record<string, Dicionario> = { auditoria, caixa, cartoes, clientes, compras, comum, configuracoes, cozinha, delivery, despesas, facturacao, marcacoes, menus, mesas, pessoal, pos, produtos, relatorios, reservas, servidor, stock, utilizadores, visor }

const en: Dicionario = { textos: {}, modelos: {} }
for (const p of Object.values(partes)) {
  Object.assign(en.textos, p.textos)
  Object.assign(en.modelos, p.modelos)
}

export default en
