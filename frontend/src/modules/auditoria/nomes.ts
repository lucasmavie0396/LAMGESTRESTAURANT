/** Nome legível de cada módulo (início do código da acção). */
export const NOMES_MODULO: Record<string, string> = {
  armazem: 'Armazéns', artigo: 'Artigos de stock', assiduidade: 'Assiduidade', caixa: 'Caixa', cartao: 'Cartões Evento', categoria: 'Categorias', cliente: 'Clientes',
  compra: 'Compras', configuracoes: 'Configurações', despesa: 'Despesas', documento: 'Facturação', estacao: 'Estações de preparação',
  fornecedor: 'Fornecedores', funcionario: 'Funcionários', imagem: 'Imagens', impressora: 'Impressoras', inventario: 'Inventários', licenca: 'Licença', loja: 'Lojas ligadas',
  lista: 'Exportações', login: 'Entradas no sistema', 'login-pin': 'Entradas no sistema (código)', logout: 'Saídas do sistema', mesa: 'Mesas', pagamento: 'Pagamentos',
  pedido: 'Pedidos', perfil: 'Perfis', promocao: 'Promoções', posto: 'Postos', produto: 'Produtos', receita: 'Fichas técnicas', reserva: 'Reservas', sistema: 'Sistema',
  marcacao: 'Marcações', agenda: 'Agenda de marcações', stock: 'Stock', 'tabela-precos': 'Tabelas de preço', taxa: 'Impostos', terminal: 'Postos (terminais)', unidade: 'Unidades', utilizador: 'Utilizadores', zona: 'Zonas',
}

/** Descrição das acções mais comuns; as outras mostram o código. */
export const NOMES_ACCAO: Record<string, string> = {
  login: 'Entrou no sistema', 'login-pin': 'Entrou com o código', 'login.falhado': 'Tentativa de entrada falhada', 'login.bloqueado': 'Conta bloqueada por tentativas',
  logout: 'Saiu do sistema',
  'pedido.criar': 'Abriu um pedido', 'pedido.cancelar': 'Cancelou um pedido', 'pedido.cancelar-item': 'Anulou um item do pedido', 'pedido.desconto': 'Aplicou um desconto',
  'pedido.fechar': 'Fechou um pedido (pago)', 'pedido.estornar': 'Estornou um pedido', 'pedido.devolver': 'Devolveu produtos de um pedido pago', 'pedido.conta': 'Pediu a conta', 'pedido.transferir-mesa': 'Transferiu de mesa',
  'pedido.reimprimir-taloes': 'Reimprimiu os talões', 'pedido.responsavel': 'Passou a mesa a outro responsável',
  'pagamento.registar': 'Registou um pagamento', 'pagamento.anular': 'Anulou um pagamento', 'pagamento.devolver': 'Passou parte de um pagamento para a devolução',
  'documento.emitir': 'Emitiu um documento', 'documento.anular': 'Anulou um documento',
  'caixa.abrir': 'Abriu o caixa', 'caixa.fechar': 'Fechou o caixa', 'caixa.entrada': 'Entrada de dinheiro no caixa', 'caixa.saida': 'Saída de dinheiro do caixa',
  'caixa.abrir-gaveta': 'Abriu a gaveta (botão)', 'caixa.dia-abrir': 'Abriu o dia', 'caixa.dia-fechar': 'Fechou o dia',
  'cartao.registar': 'Registou um Cartão Evento', 'cartao.recarregar': 'Recarregou um cartão', 'cartao.bloquear': 'Bloqueou um cartão', 'cartao.desbloquear': 'Desbloqueou um cartão',
  'cartao.descarregar': 'Descarregou saldo de cartões', 'cartao.associar-cliente': 'Associou um cartão a um cliente',
  'cartao.desassociar-cliente': 'Retirou um cartão do cliente', 'cartao.transferir': 'Transferiu saldo entre cartões',
  'reserva.sinal-receber': 'Recebeu o sinal de uma reserva', 'reserva.sinal-devolver': 'Devolveu o sinal de uma reserva', 'reserva.sinal-reter': 'Reteve o sinal de uma reserva',
  'lista.exportar': 'Exportou uma lista (Excel, CSV ou PDF)', 'sistema.limpeza': 'Limpou dados técnicos (Configurações → Sistema)',
  'produto.criar': 'Criou um produto', 'produto.editar': 'Editou um produto', 'produto.alterar-preco': 'Alterou o preço', 'produto.importar': 'Importou produtos do Excel',
  'produto.alterar-preco-tabela': 'Alterou o preço numa tabela de preço', 'tabela-precos.criar': 'Criou uma tabela de preço',
  'tabela-precos.editar': 'Editou uma tabela de preço', 'tabela-precos.desactivar': 'Desactivou uma tabela de preço', 'zona.tabela-precos': 'Mudou a tabela de preço da zona', 'categoria.postos': 'Mudou os postos onde a categoria aparece',
  'pedido.tabela-precos': 'Mudou o balcão entre preço normal e retalho',
  'pedido.preco-indicado': 'Indicou o preço de um produto de preço livre',
  'promocao.criar': 'Criou uma promoção', 'promocao.editar': 'Editou uma promoção', 'promocao.activar': 'Activou uma promoção', 'promocao.desactivar': 'Desactivou uma promoção',
  'assiduidade.leitor-novo': 'Novo leitor de impressão digital ligou-se', 'assiduidade.leitor-editar': 'Editou um leitor de impressão digital',
  'assiduidade.leitor-activar': 'Activou um leitor de impressão digital', 'assiduidade.leitor-desactivar': 'Desactivou um leitor de impressão digital',
  'assiduidade.importar': 'Importou marcações de ponto', 'assiduidade.marcar': 'Registou uma marcação de ponto à mão', 'assiduidade.anular-marcacao': 'Anulou uma marcação de ponto',
  'assiduidade.leitor-rede-criar': 'Acrescentou um leitor de impressão digital pela rede', 'assiduidade.leitor-rede-editar': 'Editou um leitor pela rede',
  'assiduidade.leitor-hora': 'Acertou a hora de um leitor de impressão digital',
  'assiduidade.horario': 'Alterou o horário de um funcionário', 'assiduidade.justificar': 'Justificou uma ausência', 'assiduidade.anular-justificacao': 'Anulou uma justificação de ausência',
  'produto.activar': 'Activou um produto', 'produto.desactivar': 'Desactivou um produto', 'produto.disponibilidade': 'Mudou a disponibilidade',
  'stock.ajuste': 'Ajuste de stock', 'stock.perda': 'Perda de stock', 'stock.transferencia': 'Transferência entre armazéns',
  'inventario.criar': 'Criou um inventário', 'inventario.acrescentar': 'Acrescentou um artigo ao inventário', 'inventario.retirar': 'Retirou um artigo do inventário', 'inventario.confirmar': 'Confirmou um inventário', 'inventario.cancelar': 'Cancelou um inventário',
  'compra.criar': 'Criou uma compra', 'compra.confirmar': 'Confirmou uma compra', 'compra.anular': 'Anulou uma compra',
  'compra.pagar': 'Pagou ao fornecedor', 'compra.anular-pagamento': 'Anulou um pagamento ao fornecedor',
  'despesa.registar': 'Registou uma despesa', 'despesa.anular': 'Anulou uma despesa',
  'cliente.criar': 'Criou um cliente', 'cliente.editar': 'Editou um cliente', 'cliente.ajustar-pontos': 'Ajustou os pontos',
  'utilizador.criar': 'Criou um utilizador', 'utilizador.postos': 'Mudou os postos de um utilizador', 'utilizador.editar': 'Editou um utilizador', 'utilizador.desactivar': 'Desactivou um utilizador',
  'administrador.recuperar': 'Recuperou um administrador com o código de instalação', 'administrador.recuperacao-codigo-certo': 'Recuperação de administrador: código certo',
  'administrador.recuperacao-codigo-errado': 'Recuperação de administrador: código errado',
  'utilizador.repor-palavra-passe': 'Repôs a palavra-passe', 'utilizador.alterar-palavra-passe': 'Alterou a palavra-passe', 'utilizador.desbloquear': 'Desbloqueou um utilizador',
  'perfil.criar': 'Criou um perfil', 'perfil.editar': 'Editou um perfil (permissões)', 'perfil.eliminar': 'Eliminou um perfil',
  'configuracoes.alterar': 'Alterou as configurações', 'impressora.criar': 'Criou uma impressora', 'impressora.editar': 'Editou uma impressora',
  'licenca.activar': 'Activou a licença', 'licenca.alterar-fim': 'Fim da licença alterado pela LAM Company',
  'licenca.retirar': 'Retirou a licença', 'licenca.trocar': 'Trocou a licença', 'licenca.desbloquear-relogio': 'Desbloqueou o relógio da licença', 'licenca.codigo-certo': 'Licença: código de instalação certo', 'licenca.codigo-errado': 'Licença: código de instalação errado', 'sistema.iniciar-producao': 'Iniciou a produção',
  'marcacao.criar': 'Registou uma marcação', 'marcacao.remarcar': 'Remarcou um cliente', 'marcacao.editar': 'Alterou uma marcação', 'marcacao.estado': 'Mudou o estado de uma marcação', 'marcacao.conta': 'Abriu a conta de uma marcação',
  'agenda.profissional-criar': 'Criou um profissional da agenda', 'agenda.profissional-editar': 'Editou um profissional da agenda',
  'agenda.profissional-activar': 'Activou um profissional da agenda', 'agenda.profissional-desactivar': 'Desactivou um profissional da agenda',
  'agenda.servico': 'Guardou um serviço da agenda', 'agenda.servico-retirar': 'Retirou um serviço da agenda',
  'agenda.ausencia': 'Registou a ausência de um profissional', 'agenda.ausencia-anular': 'Anulou a ausência de um profissional',
  'cliente.notas-saude': 'Alterou as notas de saúde de um cliente', 'zona.tipo': 'Mudou o tipo da zona (restaurante ou salão)',
  'loja.acrescentar': 'Ligou outra loja', 'loja.retirar': 'Retirou uma loja ligada',
}

export const nomeModulo = (codigo: string) => NOMES_MODULO[codigo] ?? codigo
export const descreverAccao = (accao: string) => NOMES_ACCAO[accao] ?? accao

/** Atalhos para as consultas mais pedidas pela gerência: cada um junta várias acções. */
export const ATALHOS: { id: string; titulo: string; accoes: string[] }[] = [
  {
    id: 'anulacoes', titulo: 'Anulações e estornos',
    accoes: ['pedido.cancelar', 'pedido.cancelar-item', 'pagamento.anular', 'pedido.estornar', 'pedido.devolver', 'documento.anular', 'despesa.anular', 'compra.anular', 'inventario.cancelar'],
  },
  { id: 'precos', titulo: 'Descontos e preços', accoes: ['pedido.desconto', 'produto.alterar-preco'] },
  {
    id: 'caixa', titulo: 'Dinheiro no caixa',
    accoes: ['caixa.dia-abrir', 'caixa.dia-fechar', 'caixa.abrir', 'caixa.fechar', 'caixa.entrada', 'caixa.saida', 'caixa.abrir-gaveta', 'cartao.descarregar'],
  },
  {
    id: 'seguranca', titulo: 'Segurança',
    accoes: ['login.falhado', 'login.bloqueado', 'administrador.recuperar', 'administrador.recuperacao-codigo-certo', 'administrador.recuperacao-codigo-errado', 'utilizador.repor-palavra-passe', 'utilizador.alterar-palavra-passe', 'utilizador.alterar-pin', 'utilizador.desbloquear',
      'utilizador.criar', 'utilizador.activar', 'utilizador.desactivar', 'perfil.criar', 'perfil.editar', 'perfil.eliminar'],
  },
  {
    id: 'configuracoes', titulo: 'Configurações',
    accoes: ['configuracoes.alterar', 'impressora.criar', 'impressora.editar', 'impressora.activar', 'impressora.desactivar', 'taxa.criar', 'taxa.editar',
      'taxa.activar', 'taxa.desactivar', 'licenca.activar', 'licenca.reaplicar', 'licenca.alterar-fim', 'licenca.retirar', 'licenca.trocar', 'licenca.codigo-certo', 'licenca.codigo-errado', 'sistema.iniciar-producao', 'posto.tablets-escolher', 'posto.tablets-retirar',
      'posto.tablets-codigo', 'posto.agente.registar', 'posto.agente.revogar'],
  },
]
