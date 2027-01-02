# Lista de tarefas por módulo

Legenda: `[x]` concluído e verificado · `[~]` em curso · `[ ]` por fazer

## Fase 1 — Inspecção e planeamento
- [x] Inspecção do ambiente (.NET 9.0.315, Node 22.23, Git 2.56, SQL Server 2022 Express `.\SYSON`)
- [x] Arquitectura e modelo de dados inicial apresentados
- [x] Pasta do projecto e servidor SQL decididos

## Fase 2 — Fundação
- [x] Solução backend (Domain, Application, Infrastructure, Api, Tests) — compila sem avisos
- [x] Frontend Vite + React + TS com dependências instaladas
- [x] CLAUDE.md, README.md, TAREFAS.md, .gitignore, .env.example
- [x] Entidades de domínio (47 tabelas) e `AppDbContext` com convenções (decimais, UTC, enums texto, rowversion, FKs sem cascata)
- [x] Connection string via user-secrets; erro claro se faltar
- [x] Identity (cookie HttpOnly SameSite=Strict, bloqueio após 5 falhas), 6 perfis, 41 permissões por claims
- [x] Endpoints `api/auth` (login, logout, me, alterar-palavra-passe) e `api/saude`
- [x] Comando `bootstrap-admin` (implementado; ainda não executado — cabe ao administrador)
- [x] Serilog (consola + ficheiro diário), tratador global de excepções com ProblemDetails em Português
- [x] Migration `Inicial` aplicada a `LAMGestRestaurantDB` (.\SYSON)
- [x] Auditoria por inserção na mesma transacção; registos imutáveis protegidos no SaveChanges
- [x] Semeador idempotente de dados de referência (perfis, métodos de pagamento, unidades, armazém, taxas, configurações)
- [x] Testes: 21 xUnit (base `LAMGestRestaurantDB_Tests`) e 3 Vitest a passar
- [x] Proxy Vite → API em desenvolvimento
- [x] Tailwind com tema azul, layout base (menu lateral filtrado por permissões, barra superior com utilizador, perfil, estado da ligação, data/hora de Maputo)
- [x] Indicador de ligação (`/api/saude` a cada 10 s; 3 s após falha) e faixa de bloqueio de gravações sem servidor/BD
- [x] Ecrã de login, alteração de palavra-passe e alteração obrigatória no primeiro acesso (imposta também pela API)
- [x] Gestão de utilizadores (API + ecrã): pesquisa, filtro, ordenação, paginação, criar, editar perfis, activar/desactivar com confirmação, repor palavra-passe, desbloquear
- [x] Gestão de perfis (API + ecrã): permissões por módulo; Administrador fixo com todas; perfis de sistema não renomeáveis nem elimináveis
- [x] Protecção: tem de existir sempre outro administrador activo; não é possível desactivar a própria conta
- [x] `bootstrap-admin` testado (cria na base vazia; recusa se já houver administrador; tolera BOM na entrada redireccionada)
- [x] Testes: 30 xUnit + 3 Vitest; verificação manual no browser (login, validações, criação de utilizador, alteração obrigatória, sem permissão, queda e recuperação da API)
- [x] Testes de componentes React (Vitest + Testing Library): protecção de erros de ecrã, ecrã de entrada, pagamento no POS e leitor de código de barras (Fase 4 do plano de melhorias)
- [x] Interface `IAppDbContext` em Application para os serviços de caso de uso (confirmado no estudo de 20/11/2026)

## Fase 3 — Fluxo principal
- [x] `IAppDbContext` em Application; serviços de caso de uso em Application (catálogo, sala, caixa)
- [x] Caixa: terminais; abrir (1 sessão por terminal e por utilizador, protegido por índice único — testada corrida de 4 aberturas simultâneas); entradas/saídas com motivo (saída não excede o esperado na gaveta); fecho com contagem por método, diferenças gravadas e relatório imprimível; histórico (cada caixa vê só as suas; `caixa.ver-todas` vê todas)
- [x] Produtos e categorias: CRUD, subcategorias sem ciclos, estações de preparação, código sugerido, código de barras único, esgotado/disponível (também pela cozinha), desactivação em vez de eliminação, alteração de preço com permissão própria e auditoria, concorrência optimista (409)
- [x] Mesas e zonas: CRUD, mapa por zona com cores e contagem por estado, Livre↔Indisponível manual (Ocupada/Reservada só por pedidos/reservas)
- [x] Validação decimal independente da cultura do servidor (corrigido bug real com cultura pt)
- [x] Testes: 47 xUnit; verificação manual no browser de categorias, produtos, mesas e ciclo completo de caixa
- [x] Pedidos Mesa/Take Away/Delivery: criação idempotente (Idempotency-Key), numeração PED-AAAA-NNNNNN sem duplicados, uma mesa = um pedido aberto (índice único), totais e impostos incluídos calculados no servidor (`CalculoPedido`, imposto por linha), alterações com RowVersion (clique repetido → 409, sem duplicar itens)
- [x] Itens: adicionar, alterar/retirar antes do envio, observações, cancelar depois do envio (permissão + motivo), desconto em valor ou % (permissão + auditoria), transferência de mesa registada, cancelamento do pedido (motivo; exige anular pagamentos antes)
- [x] Cozinha (KDS): envio em tempo real via SignalR (`/hubs/operacoes`), estados Pendente → Em preparação → Pronto → Entregue com utilizador/hora no histórico, filtro por estação e estado, alerta visual por tempo de espera, protecção contra dois postos alterarem o mesmo item (409), aviso «Pronto» no POS
- [x] Pagamentos: idempotentes (testado com 5 reenvios simultâneos), parciais/divisão por valor, troco só em Dinheiro, referência obrigatória em M-Pesa/e-Mola/Transferência/Cheque, sessão de caixa aberta do operador, dois terminais a pagar o mesmo pedido em simultâneo nunca excedem o total
- [x] Fecho automático quando o saldo chega a zero: mesa libertada, recibo interno REC-AAAA-NNNNNN, baixa de stock única pela ficha técnica (conversão de unidades, stock negativo bloqueado salvo autorização), tudo na mesma transacção
- [x] Recibo imprimível em formato de talão 80 mm (janela de impressão do Windows)
- [x] Auditoria: criar, cancelar item, desconto, transferir, cancelar pedido, pagamento, anulação, fecho
- [x] Testes: 79 xUnit (incl. corridas de concorrência e stock); verificação manual no browser do ciclo mesa → cozinha em tempo real → pagamento parcial → M-Pesa → recibo
- [x] Estorno total de pedidos pagos: reembolso pela sessão de caixa aberta do operador (movimento «Reembolso», limitado ao dinheiro na gaveta), recibo anulado, stock reposto com movimentos de estorno, pedido «Estornado» sai do KDS, auditoria; sessões fechadas nunca são alteradas
- [x] Ecrã Delivery/Take Away em colunas por estado (Recebido → Em preparação → Pronto → Saiu → Entregue), contacto e endereço, estado do pagamento, tempo real
- [x] Relatório de vendas (hoje, ontem, 7 dias, mês, mês anterior, personalizado): totais, ticket médio, impostos, margem estimada com metodologia, por dia (gráfico), método, tipo, categoria, produto (mais → menos vendido), utilizador, garçom, cancelamentos e estornos; CSV para Excel e impressão/PDF
- [x] Dashboard com dados reais: vendas de hoje vs ontem, pedidos, ticket médio, pedidos em aberto, cozinha, 7 dias, métodos, top produtos, caixas abertos (conforme permissão), stock baixo (com `stock.ver`), alertas de cancelamentos/estornos; actualiza em tempo real
- [x] Testes: 86 xUnit + 4 Vitest; verificação no browser com vendas reais (dashboard, relatório, delivery, estorno)
- [x] Estorno parcial: ver «Melhorias: devoluções, stock das facturas, cópias e estrutura (19/12/2026)»
- [x] Separar conta por produto: ver «Separar a conta e dividir em partes iguais (16/12/2026)» e «Várias contas por mesa»
- [ ] Impressão directa ESC/POS em impressoras de rede (talões de cozinha e recibos)
- [x] Relatórios financeiros (fechos de caixa e diferenças) e de stock/compras: ver «Módulo de relatórios» e «Relatórios em falta»

## Fase 4 — Restantes módulos
- [x] API de stock: artigos (CRUD, mínimo, stock negativo só com `stock.ajustar`), movimentos, ajustes/perdas com motivo, transferências entre armazéns, inventários (contagem; no fecho o saldo passa a ser o contado, mesmo com movimentos posteriores à abertura)
- [x] API de fichas técnicas versionadas (nova versão encerra a anterior; validação de unidades; custo estimado pelo custo médio)
- [x] API de fornecedores e compras: rascunho editável/eliminável, totais no servidor (custos sem IVA), confirmação única com custo médio ponderado e último custo, anulação com estorno de stock (bloqueada se já consumido), resumo por fornecedor
- [x] Testes: 93 xUnit (custo médio, anulação, versões de receita, inventário, transferências, permissões)
- [x] Ecrã de Stock: artigos (pesquisa, filtros, alerta abaixo do mínimo, saldo por armazém, valor), ajuste/perda, transferência, histórico de movimentos, criação de armazéns, inventários (folha de contagem, guardar, confirmar com aviso, cancelar), fichas técnicas (lista com custo/preço, editor com unidades compatíveis, histórico de versões, retirar)
- [x] Ecrã de Compras: lista com pesquisa e estados, formulário de linhas com pré-visualização dos totais, rascunho → confirmar (entrada no stock) → anular com motivo, eliminar rascunho; fornecedores (NUIT validado, activar/desactivar, total comprado)
- [x] Verificação no browser: artigo → fornecedor → compra 10 kg (2 204 MT, custo médio 190/kg) → ficha técnica 300 g (custo 57 MT) → inventário (−0,5 kg) com movimentos correctos
- [x] Clientes e fidelização: ficha (telefone normalizado e único, NUIT, cartão), activar/desactivar, histórico de pedidos pagos; no POS procura/cria cliente e associa-o ao pedido aberto; ao fechar o pedido acumulam pontos (1 ponto por cada N MT, configurável) e no estorno são retirados — movimentos de pontos só por inserção
- [x] Reservas: agenda por dia, duração, mesa opcional com lugares suficientes, conflito de horário na mesma mesa (409), estados Pendente → Confirmada → Chegou / Não compareceu / Cancelada com motivo
- [x] Despesas: categorias (semeadas), registo com método e referência, opção «paga com dinheiro da caixa» (cria movimento «Despesa» na sessão aberta deste terminal), anulação com motivo, totais por categoria
- [x] Funcionários: função, contactos, documento (dado pessoal), ligação a um utilizador — os pedidos abertos por esse utilizador no POS ficam atribuídos ao garçom
- [x] Configurações: dados do restaurante, regional, taxa de entrega, fidelização, taxas de imposto, métodos de pagamento e terminais; valores numéricos aceitam vírgula decimal e são guardados em formato invariante
- [x] Testes: 99 xUnit + 6 Vitest; verificação no browser: cliente associado no POS → pagamento 450,50 MT → 4 pontos e 1 pedido; reserva + conflito na mesma mesa; despesa de 1 250,75 MT pela caixa (esperado 199,75 MT); funcionário ligado a utilizador
- [ ] Resgate de pontos de fidelização (hoje só acumulam e são retirados no estorno)
- [ ] Reservas não alteram automaticamente o estado da mesa (o operador ocupa a mesa ao abrir o pedido)
- [ ] Anular uma despesa paga por uma caixa já fechada não altera esse fecho (fica registada a anulação; o acerto é manual)
- [x] Relatório financeiro (`relatorios.financeiros`): resultado estimado (vendas sem impostos − custo estimado − despesas), recebimentos por método, despesas por categoria e forma de pagamento, fechos de caixa do período com esperado/contado/diferença e totais por método; estornos e compras mostrados à parte
- [x] Relatório de stock e compras (`relatorios.stock`): valor actual do stock (por tipo e armazém), movimentos por tipo, consumo por artigo, ajustes/perdas/inventário, entradas por compra e compras por fornecedor
- [x] Ecrã de Relatórios com separadores conforme as permissões (Vendas / Financeiro e caixa / Stock e compras), período partilhado, CSV para Excel em cada secção e impressão/PDF
- [x] Testes: 102 xUnit; verificação no browser dos três separadores com os dados da base de testes (resultado 4 763,76 − 1 415 − 500 = 2 848,76; fechos com diferença −60)
- [x] Exportação nativa .xlsx: ver «Exportar listas e limpeza de dados técnicos (26/11/2026)»
- [x] Dividir o bundle do frontend por rotas (Fase 4 do plano de melhorias: 1,6 MB → 0,5 MB no carregamento inicial)

## Fase 5 — Testes e LAN
- [x] Testes de concorrência e reenvio de pagamentos (feitos nas fases 3–4: aberturas de caixa simultâneas, 5 reenvios do mesmo pagamento, dois terminais a pagar o mesmo pedido, RowVersion → 409)
- [x] Testes de permissões em cada módulo (403 por perfil) — 104 xUnit no total
- [x] Playwright E2E (`npm run e2e`): base própria `LAMGestRestaurantDB_E2E`, administrador com palavra-passe aleatória apagada no fim; login, venda à mesa com cozinha em tempo real noutro separador até ao recibo e relatório, bloqueio de gravações sem servidor — 3/3 a passar com o Edge
- [x] Serviço Windows (`UseWindowsService`, directório da aplicação como raiz), cabeçalhos de segurança (nosniff, DENY, no-referrer)
- [x] Chaves de Data Protection persistidas em `DataProtection:Pasta` e cifradas com DPAPI da máquina — testado: a sessão sobrevive a uma nova instância da aplicação
- [x] Opção `Seguranca:CookieSoHttps` e guia de HTTPS com certificado interno (Kestrel por variáveis do serviço)
- [x] `scripts/publicar.ps1` (frontend em wwwroot, `migracoes.sql` idempotente, scripts, docs) — testado: pacote publicado arrancou em Production, serviu `/pos`, `/api/saude` 200, API 401 sem sessão, Swagger desligado
- [x] `scripts/instalar-servico.ps1`: conta virtual `NT SERVICE\LAMGestRestaurant` só com leitura/escrita na base, pastas em ProgramData com ACL, variáveis do serviço, firewall Domínio/Privada, reinício automático — **não executado aqui** (altera o sistema; corre-se no servidor de produção)
- [x] Backups: `backup-sql.ps1` (CHECKSUM + VERIFYONLY + segunda cópia + retenção só dos seus ficheiros, recusa bases que não sejam LAMGestRestaurant*) e `testar-restauro.ps1` (restaura para `_Restauro`, contagens, elimina) — ambos testados com a base de testes; `registar-backup.ps1` (Agendador de Tarefas) não executado aqui
- [x] Documentação: `docs/INSTALACAO_LAN.md`, `docs/BACKUP.md`, `docs/PRODUCAO.md` (lista de verificação)
- [ ] No servidor de produção: correr `instalar-servico.ps1`, `bootstrap-admin` e `registar-backup.ps1`, e seguir `docs/PRODUCAO.md`

## Impressoras e modos de pagamento
- [x] Configurações com separadores: Geral, Impressoras, Modos de pagamento
- [x] Impressoras: função Caixa/Bar/Cozinha, impressora do Windows do servidor (lista das instaladas, validada), papel 80 mm/58 mm/A4, terminal (caixa) ou estação (bar/cozinha), activar/desactivar, página de teste e estado da última impressão; migration `ImpressorasConfiguraveis` só renomeia/acrescenta colunas
- [x] Impressão automática pelo servidor em segundo plano (fila + spooler do Windows, GDI): talões por destino ao enviar (estação → Bar → Cozinha), recibo na impressora do terminal ao fechar o pedido (configurável), reimpressão pelo POS com recurso ao navegador quando não há impressora de caixa
- [x] Modos de pagamento: criar e editar (código gerado e fixo, ordem, troco só com gaveta, referência), desactivar; nunca eliminar
- [x] Testes: 113 xUnit (6 de impressão com impressoras simuladas + desenho real para PDF pelo spooler do Windows, revisto visualmente: recibo 80 mm, talão 58 mm, teste A4); verificação no browser (criar/editar impressora com impressoras reais do Windows, criar modo de pagamento)
- [ ] Testar com as impressoras térmicas reais do restaurante (drivers de talão; corte de papel)
- [x] Abrir a gaveta de dinheiro (comando ESC/POS): ver «Impressoras térmicas: corte, margem e gaveta» (falta só o teste na impressora real)

## Categorias, subcategorias, impressoras por categoria, stock inicial e imagens
- [x] Subcategorias geridas no ecrã de categorias («+ Subcategoria» em cada categoria; herdam cor e estação; lista em árvore com o número de subcategorias)
- [x] Impressora dos pedidos na categoria (Bar/Cozinha); subcategorias herdam da principal; o produto pode escolher outra. Ordem: produto → categoria → categoria principal → regras automáticas; com impressora escolhida, imprime mesmo o que não vai ao ecrã da cozinha (ex.: cervejas ao balcão)
- [x] POS: categorias principais nos separadores e subcategorias por baixo; imagem nos botões dos produtos; a barra de categorias desliza em vez de alargar a página
- [x] Stock inicial na criação do produto (permissão `stock.ajustar`): artigo de revenda em unidades com o mesmo código, ficha técnica 1:1, entrada «Stock inicial» com custo (passa a custo médio e custo de referência), stock mínimo; tudo na mesma transacção
- [x] Imagens: pesquisa no Openverse (licença livre, sem chave, miniaturas via servidor), importação de endereço (ex.: Google Imagens) e carregamento de ficheiro; reduzidas a 640 px JPEG e guardadas na base (`ImagensProduto`, entram nos backups); autor/licença guardados; o servidor só descarrega de endereços públicos (bloqueia rede local, loopback, link-local, outros protocolos) e no máximo 8 MB
- [x] Migration `ImpressoraCategoriaProdutoEImagens` só aditiva
- [x] Testes: 136 xUnit (herança da impressora e escolha no produto, stock inicial e baixa na venda, tudo-ou-nada, permissões, imagem reduzida e protegida por sessão, 7 endereços internos recusados, 12 casos de IP público/privado); E2E 4/4; verificação no browser com pesquisa real no Openverse e importação (Flickr → 640×400, 91 KB)
- [x] Limpeza de imagens carregadas e nunca usadas: ver «Limpeza das fotos sem uso (14/12/2026)»

## Documentos impressos, logótipo e talões de produção
- [x] Relatórios em documento imprimível (talão 80 mm, 58 mm ou A4): pagamentos (por hora, referência, troco, totais por método, anulados, reembolsos, líquido), resumo de vendas, produtos vendidos por categoria, despesas, financeiro, existências em stock e fecho/ponto de situação de caixa (por método, movimentos, assinaturas); permissões por documento
- [x] Diálogo «Imprimir» em Relatórios e no Caixa: este computador (janela do Windows, escolhe-se o papel; também PDF) ou impressora do servidor (papel da impressora, sem diálogo)
- [x] Logótipo do estabelecimento (Configurações → Geral): sai nos documentos A4 e no recibo de 80 mm (servidor e navegador), nunca em 58 mm nem nos talões; o recibo pelo navegador passou a usar o mesmo documento do servidor
- [x] Talões de anulação («*** ANULAÇÃO ***», «NÃO FAZER», motivo) ao cancelar item ou pedido já enviado, no mesmo centro de produção; botão «Reimprimir talões» no POS («(REIMPRESSÃO)»)
- [x] «Outro centro de produção» (pastelaria, grelhados…): só recebe o que categorias, produtos ou estação lhe atribuem
- [x] Testes: 140 xUnit (anulação/reimpressão, centro de produção, relatório de pagamentos e fecho com permissões, logótipo por papel), 10 Vitest (HTML por papel, escape, regra do logótipo); desenho real em PDF revisto (recibo 80 mm com logótipo, anulação 58 mm); browser: logótipo carregado, relatório de pagamentos A4 com logótipo, fecho de caixa 80 mm, reimpressão no POS

## Licenças
- [x] Formato `LAMGEST1.<dados>.<assinatura>` (ECDSA P-256/SHA-256) na biblioteca `LAMGestRestaurant.Licenciamento`, partilhada pelo sistema (verifica com a chave pública embutida) e pelo gerador (assina)
- [x] Tabela `Licencas` (histórico; migration `Licencas` só aditiva); activação em Configurações → Licença (texto ou .lic, `configuracoes.gerir`), nome e NUIT do estabelecimento passam a ser os da licença e o NUIT fica preso a ela
- [x] Estados: válida, a expirar (≤ 15 dias; aviso com os contactos da LAM Company), tolerância (≤ 7 dias depois), expirada/inexistente/inválida → gravações bloqueadas (middleware: só GET, /api/auth e /api/licenca); verificação no arranque (registo) e de 5 em 5 minutos; avisos na barra e no ecrã de entrada
- [x] Protecções: texto guardado volta a ser verificado (alterar a validade na base invalida), NUIT da configuração tem de ser o da licença, relógio atrasado (> 36 h em relação à última utilização) invalida; licença mais curta do mesmo NUIT, expirada ou já substituída é recusada
- [x] Gerador `LAMGest-Licencas.exe` (WinForms, ficheiro único): estabelecimentos por NUIT, gerar, renovar +1 ano, copiar/guardar .lic, histórico; chave privada protegida por DPAPI no perfil, cópia de segurança PEM cifrada (AES-256, PBKDF2 600 000) com palavra-passe; `criar-gerador-licencas.ps1` confirma que a chave do computador é a embutida no sistema
- [x] Testes: 10 xUnit (formato, estados, bloqueio e desbloqueio, activação e recusas, NUIT preso, adulteração e relógio), 6 do gerador (emitir, renovar, validações, cópia de segurança), E2E (activar a renovação no ecrã); captura do gerador revista
- [ ] Pedir a licença também no instalador (modo Servidor), para o sistema já arrancar licenciado
- Limite conhecido: quem administra o servidor do cliente pode, com esforço técnico, alterar os ficheiros do programa; a licença é uma protecção comercial, não absoluta

## Módulo de relatórios (análise do prompt de relatórios)
- [x] Lista de vendas venda a venda (`GET /api/relatorios/lista-vendas`): estado Pago/Estornado/Cancelado (data do pagamento ou do estorno/cancelamento), tipo, operador, forma de pagamento, janela de horas locais (também a passar a meia-noite), pesquisa; recebido, troco, métodos, recibo, motivo; totais de tudo o filtrado; paginação e exportação de tudo (até 20 000)
- [x] Vendas por cliente (`/clientes`), IVA e descontos por taxa e por dia/mês (`/impostos`, arredondamentos acertados ao imposto de cada pedido), anulações e devoluções com motivo e quem (`/anulacoes`)
- [x] Resumo de vendas: código e preço médio do produto, ordenação por facturação/quantidade, produtos sem vendas, operadores com descontos e formas de pagamento, percentagens de métodos e categorias
- [x] Períodos «Esta semana» (segunda a hoje) e «Este ano»; painel com vendas do mês e comparação com o mesmo período do mês anterior, produto e forma de pagamento mais usados
- [x] Exportação Excel (.xlsx) gerada no navegador (fflate, MIT) em todas as tabelas, além do CSV; validada com o Open XML SDK (0 erros)
- [x] Documentos imprimíveis novos: lista de vendas, clientes, IVA e descontos, anulações (80/58 mm ou A4, rodapé com quem e quando)
- [x] Testes: 10 xUnit (totais iguais ao resumo, filtros, horas, IVA por taxa com isento, clientes e telefone por permissão, anulações, painel, documentos e permissões), 5 Vitest (períodos, percentagem, xlsx), E2E (lista de vendas e descarga Excel); browser: lista, IVA e anulações revistos com valores conferidos
- Fora do sistema: tipo «balcão» (é o Take Away) e desconto por produto (o desconto é ao pedido)
- [x] `publicar/LAMGest-Setup.exe` no repositório por Git LFS (passa os 100 MB do GitHub); o `criar-setup.ps1` ignora a pasta `publicar` ao decidir «+alterações»

## Ecrã de entrada táctil (PIN)
- [x] Código por utilizador (4 a 6 algarismos, sem iguais/sequências), cifrado com o hasher do Identity; migration `PinEcraTactil` só aditiva (`PinHash`, `EcraTactil`)
- [x] `GET /api/auth/tactil` (só nomes de quem tem código, está marcado e pode usá-lo), `POST /api/auth/login-pin` (bloqueio partilhado com a palavra-passe: 5 erros → 15 min; auditoria), `POST /api/auth/alterar-pin` (confirma com a palavra-passe), `POST /api/utilizadores/{id}/pin` (definir, mostrar/ocultar, retirar)
- [x] Quem tem `utilizadores.gerir`, `perfis.gerir` ou `configuracoes.gerir` (Administrador) entra só com palavra-passe — também se o perfil mudar depois de ter código
- [x] Ecrã de entrada: grelha de nomes → teclado numérico (também teclado físico), «Entrar com palavra-passe»; posto liga o modo pelo atalho (`?tactil=1`/`0`, opção no instalador) ou pelo botão no ecrã de entrada; «Trocar utilizador» na barra superior
- [x] Testes: 10 xUnit (entrada, bloqueio, códigos fracos, administrador excluído, retirar, mudar o próprio), 10 Vitest (regras, parâmetro do atalho), E2E (código errado → certo), instalador (`tactil=1`/`0` no atalho); browser: grelha e teclado revistos
- [ ] Saída automática por inactividade nos postos tácteis (opcional)

## Conta, vários pagamentos e impressão em PDF
- [x] POS: botão «Pedir conta» (pedido aberto com valor): conta com itens, total, já pago, «A PAGAR» e valor por pessoa, «não serve de recibo»; sai na impressora de caixa do terminal (directa ou PDF) ou pela janela de impressão do posto; fica no histórico e na auditoria (`pedido.conta`)
- [x] Vários pagamentos de uma vez (`POST /api/pedidos/{id}/pagamentos/multiplos`, até 10 linhas): tudo ou nada numa transacção, soma ≤ saldo, regras de troco/referência por método, uma Idempotency-Key (linhas seguintes «chave#n»); modal com «Juntar outro método de pagamento», troco total e o que fica em dívida
- [x] Modo da impressora: «Imprimir directo» ou «Abrir em PDF» (migration `ModoImpressora` só aditiva, existentes = Directo); em PDF o servidor gera o PDF (PDFsharp, mesmo layout de 58/80 mm/A4, logótipo) e envia-o por SignalR só a quem pediu; visualizador na aplicação (`X-Frame-Options: SAMEORIGIN` só nesse endpoint), PDF em memória 2 h; em PDF a impressora do Windows é opcional
- [x] Testes: 147 xUnit (vários pagamentos, tudo-ou-nada, reenvio, conta, PDF só para o dono, PDF nos 3 papéis), E2E: pagamento em 2 métodos e conta em PDF; browser: conta 80 mm em PDF revista, pagamento Dinheiro (troco) + M-Pesa (referência), recibo aberto em PDF
- [x] Correcção: conta e recibo em PDF falhavam com o logótipo («MemoryStream's internal buffer cannot be accessed» no PDFsharp); o logótipo passa a ser lido com buffer visível e uma imagem ilegível nunca impede o documento; teste com o logótipo carregado como na aplicação
- [x] Falha de impressão (directa ou PDF) avisa no posto de quem a pediu (evento `impressaoFalhou`, com a impressora e o motivo)
- [ ] Confirmar no Chrome de um posto que o PDF aparece dentro do visualizador (no navegador de testes usado a área ficou escura, sem leitor de PDF; «Abrir noutra janela» como recurso)

## Ícone LAM
- [x] Logótipo LAM («LAM company — Sistema de vendas») como ícone: `LAMGest-Setup.exe`, janela do assistente, atalhos dos postos (ambiente de trabalho, menu Iniciar, arranque — `lam.ico` copiado para a pasta de dados, em vez do ícone do navegador) e ícone do separador/janela da aplicação (`favicon.ico`, `icone-512.png`); teste do atalho verifica o ícone

## Início da venda no POS
- [x] Sem pedido nem modo escolhido, o POS mostra «Iniciar venda» (mapa de mesas por zona, Take Away, Delivery) em vez dos produtos; o modo activo fica destacado nos botões
- [x] Entrada já com o modo: `/pos?mesa=ID` (Mesas, Reservas), `/pos?tipo=TakeAway|Delivery` (ecrã Delivery → «Novo pedido no POS»), `/pos?pedido=ID`
- [x] Centro de produção: produto > categoria (herdada da categoria-mãe) > regras automáticas — coberto pelo teste `Subcategoria_herda_a_impressora_da_categoria_e_o_produto_pode_escolher_outra`
- [x] Teste E2E: o POS só mostra produtos depois de escolhida a mesa (no mapa) ou Take Away (pelo endereço)
- [x] Correcção: nos postos (http://IP:porta, contexto não seguro) não existe `crypto.randomUUID` e escolher a mesa/Take Away/Delivery falhava sem aviso; a chave de idempotência passou a usar `crypto.getRandomValues` (teste Vitest e E2E sem `randomUUID`)

## Instalador (LAMGest-Setup.exe)
- [x] Número de posto nos terminais (único, migration `NumeroPosto` só aditiva), consulta pública `GET /api/postos/{n}`, ecrã Caixa → Terminais com «N.º posto»
- [x] Frontend: atalho com `?posto=N` associa o navegador ao terminal antes de arrancar; barra superior mostra «Posto N · nome» ou «não registado»
- [x] Comando `migrar` (e `migrar --listar`) na API; ficheiro de configuração protegido indicado por `LAMGEST_CONFIG`
- [x] Assistente WinForms (administrador, ficheiro único self-contained ~100 MB): modo Servidor (instâncias locais detectadas, autenticação Windows ou SQL `sa`+palavra-passe, só bases `LAMGestRestaurant*`, análise da base vs. migrations do pacote, recusa bases de outros sistemas e versões mais recentes, cópia de segurança + confirmação antes de actualizar base com dados, primeiro administrador, serviço com conta virtual, login SQL próprio com palavra-passe aleatória, ACLs, firewall, tarefa de backup como SYSTEM com permissões mínimas, verificação de `/api/saude`) e modo Posto (teste do servidor, confirmação do número do posto, atalhos do Chrome em modo aplicação (Edge só se não houver Chrome e o utilizador confirmar), arranque automático, ecrã inteiro)
- [x] `scripts/criar-setup.ps1` gera o instalador — testado (101 MB)
- [x] Testes: 11 xUnit do instalador (base nova → migrar → administrador → cópia → API responde ao instalador do posto; base de outro sistema recusada; nomes fora do padrão recusados sem ligar; login SQL do serviço lê/escreve mas não altera estrutura; atalhos e registo do posto); E2E do `?posto=N`; capturas de todas as páginas do assistente revistas
- [ ] Executar o modo Servidor completo numa máquina de teste (cria serviço, firewall e tarefa: não foi executado aqui por alterar o sistema)
- [x] Desinstalação: opção «Remover o LAMGest deste computador» no Setup (Fase 3 do plano de melhorias)
- [ ] Assinatura digital do Setup.exe (sem ela o Windows SmartScreen pode avisar)

## Documentos oficiais (facturação)
- [x] Modelo único `Documento` + linhas + liquidações (migration `Facturacao` só aditiva: 3 tabelas novas): Venda a Dinheiro (VD), Factura (FT), Recibo (RC), Cotação (CT) e Nota de Crédito (NC); numeração por tipo e ano sem saltos (`VD-2026-000001`…); emitente e cliente copiados na emissão; linhas e liquidações só por inserção; criação idempotente
- [x] POS: cada pedido pago emite a VD (substitui o recibo interno `REC`; o número fica no recibo do pedido); cliente do pedido com NUIT ou «Consumidor final»; desconto do pedido repartido pelas linhas (IVA de cada linha sobre o valor pago); taxa de entrega como linha isenta; o estorno emite a NC total da VD; impressão/reimpressão do recibo passa a ser a VD
- [x] Factura a crédito (cliente da ficha obrigatório, vencimento pelo prazo configurado), linhas de produto (preço editável) ou livres com taxa de IVA; recibos parciais ou de várias facturas (dinheiro exige caixa aberto e entra na sessão como entrada); conta corrente do cliente (em dívida e vencido)
- [x] Nota de crédito sobre factura, total ou por linhas/quantidades, limitada ao valor em dívida (para creditar o pago anula-se o recibo, que devolve a dívida e retira o dinheiro da caixa aberta); VD só se corrige pelo estorno; facturas/VD/NC nunca se anulam
- [x] Cotação com validade e «não serve de factura»; conversão única em factura (mesmas linhas e preços)
- [x] Documento impresso (80/58 mm, A4, PDF e impressoras do servidor): NUIT do emitente e do cliente, IVA por taxa (base e imposto), motivo de isenção nas linhas a 0 % (configurável), já pago/creditado/em dívida, documento de origem, «Processado por computador»
- [x] Permissões `facturacao.ver` / `facturacao.emitir` / `facturacao.anular` (perfil Caixa novo: só consulta); configurações `facturacao.motivo-isencao`, `facturacao.prazo-dias`, `facturacao.validade-cotacao-dias`
- [x] Ecrã Facturação: lista com filtros (tipo, estado, período, pesquisa, só em dívida), detalhe com documentos relacionados, nova factura/cotação, recibo, nota de crédito, conversão, anulação e impressão
- [x] Testes: 181 xUnit (5 novos: VD com desconto repartido e NUIT, estorno → NC, factura → recibo parcial → NC → anulação do recibo → NC do resto, cotação → factura, permissões e numeração sob concorrência), 28 Vitest, 7/7 E2E; browser: fluxo completo e documentos impressos (FT A4, VD e NC 80 mm) revistos
- [ ] Confirmar com o contabilista os textos legais (motivo de isenção, taxa de entrega isenta) e se é exigida certificação do programa pela AT
- [x] Facturas fora do POS com baixa de stock: ver «Melhorias: devoluções, stock das facturas, cópias e estrutura (19/12/2026)»
- [ ] Nota de débito e guia de remessa

## Fecho de caixa cego e produtos por categoria
- [x] Fecho cego: com a sessão aberta, a API (`GET /api/caixa/sessoes/{id}`) não devolve recebimentos, entradas/saídas por método, esperado nem diferença — só o fundo, o n.º de pedidos, os movimentos manuais e os métodos a contar (`contar`); o painel deixou de mostrar o esperado dos caixas abertos; a mensagem de saída acima do disponível já não revela o valor
- [x] Ecrã do caixa e diálogo de fecho só pedem o valor contado; a confirmação mostra o que foi contado; o esperado e as diferenças aparecem no relatório depois do fecho
- [x] Documento do caixa: aberto (ponto de situação) sem valores esperados, com os métodos a contar; fechado com esperado/contado/diferença por método e os produtos vendidos por categoria (quantidades e valores, descontos, taxas de entrega e total das vendas)
- [x] Testes: 182 xUnit (novo: ponto de situação sem esperado e fecho com produtos por categoria; testes que verificavam o esperado de sessões abertas passaram a lê-lo no servidor), 28 Vitest, 7/7 E2E; browser: caixa aberto, fecho com 5 MT a menos e documento revistos

## Requisitos do servidor no Setup e guia de instalação
- [x] Setup (modo Servidor) verifica antes de instalar: SQL Server instalado (sem ele: ligação para o SQL Server Express e «Procurar de novo» sem fechar o assistente), serviço do SQL Server parado, instância inacessível (mensagem clara em vez do erro técnico), sqlcmd em falta com cópia diária escolhida (como instalar), espaço em disco (≥ 1 GB) e porta ocupada por outro programa
- [x] `backup-sql.ps1` encontra o sqlcmd fora do PATH (pastas do SQL Server/ODBC e do winget) — testado com a base E2E
- [x] `docs/INSTALACAO_LAN.md` reescrito para o Setup (requisitos, preparação, instalação, licença, postos, verificação, actualização, mudança de servidor, HTTPS, desinstalação, problemas); `docs/TESTE_INSTALACAO.md` com a lista de teste num computador limpo; SETUP.md e BACKUP.md actualizados
- [x] Testes: 16 xUnit do instalador (4 novos); capturas das páginas SQL e Aplicação revistas
- [ ] Executar `docs/TESTE_INSTALACAO.md` num computador limpo (não foi possível aqui: o servidor tem 6,4 GB livres e 4 GB de RAM, e o Hyper-V exigiria reiniciar o servidor em produção)

## Documentos impressos: logótipo em todos e nova disposição
- [x] O logótipo carregado em Configurações → Geral sai em todos os documentos e papéis (58/80 mm e A4: recibos, VD, facturas, contas, relatórios, fecho de caixa e talões); acabou a regra por papel (`UsoLogotipo`)
- [x] Motor de disposição único (`Disposicao`, em mm) usado pela impressão directa (GDI) e pelo PDF — saem iguais; o navegador segue as mesmas regras
- [x] A4: logótipo à esquerda e identificação do estabelecimento à direita; tabelas em colunas com títulos sombreados (repetidos em cada página); rodapé com o título e «Página N de M»
- [x] Talões: logótipo e identificação centrados; tabelas numa linha por registo quando cabem (ex.: resumo do IVA) e, senão, descrição numa linha e valores em colunas por baixo
- [x] Documentos com tabelas de artigos (Descrição, Qtd., Preço, IVA, Total) e resumo do IVA; valores das colunas sem moeda (vai no título)
- [x] Testes: 182 xUnit (incl. impressão real para «Microsoft Print to PDF» em 58/80 mm e A4), 29 Vitest, 7/7 E2E; revisão visual de VD (58/80 mm, A4), factura A4 de 2 páginas, talão e da impressão pelo navegador

## Stock de todos os produtos e recibos impressos pelo posto
- [x] Produtos controlam stock por omissão (`ControlaStock`, migration `ControloStockProdutos` só aditiva, existentes = sim): sem ficha técnica recebem um artigo de revenda (mesmo código e nome; se o código já for de outro artigo, «código-P») e a ficha 1:1 — aparecem no Stock, inventários e movimentos e a venda baixa-os; pratos com ficha de ingredientes continuam a baixar os ingredientes
- [x] No arranque do servidor os produtos antigos sem artigo são activados (idempotente); sem stock inicial o artigo permite stock negativo (as vendas nunca ficam bloqueadas); «Não controlar stock» no produto: a venda não mexe no stock
- [x] Recibos com impressora USB no posto: `GET /api/pedidos/recibo/destino`; sem impressora de caixa no servidor para o terminal, o POS imprime a VD no posto automaticamente ao fechar o pedido; impressão pelo navegador numa moldura escondida (sem janelas que o navegador bloqueia)
- [x] Instalador do posto: opção «Impressão directa» (Chrome/Edge com `--kiosk-printing` e perfil próprio com permissão para todos os utilizadores do posto)
- [x] Registo: recusas de regras de negócio deixaram de aparecer como «500/ERR» no log (o registo dos pedidos vê o estado final)
- [x] Testes: 185 xUnit (3 novos: produto novo no stock e venda sem bloqueio, não controlar/activar/renomear, activação dos antigos), 16 do instalador, 29 Vitest, 7/7 E2E; browser: produto vendido aparece no Stock com −2 e o recibo saiu no posto sem impressora no servidor
- [x] Papel de 58 mm nos postos: ver «QR codes do M-Pesa e do e-Mola e impressora/papel por documento (30/11/2026)»

## Impressoras de cada posto (agente de impressão)
- [x] Cada impressora fica «Ligada a» Servidor ou a um posto (`Impressora.PostoId`); migration `ImpressorasPostos` só aditiva (colunas do agente em `Terminais`, `PostoId` em `Impressoras`, tabela `TrabalhosImpressaoPosto`)
- [x] Agente de impressão (`backend/LAMGestRestaurant.Agente`, ícone junto ao relógio): envia as impressoras instaladas no Windows do posto, recebe os trabalhos por pedido longo, imprime-os com o mesmo desenho do servidor (biblioteca partilhada `LAMGestRestaurant.Desenho`) e devolve o resultado (estado da impressora e aviso a quem pediu)
- [x] API: `POST /api/postos/{n}/agente` (configuracoes.gerir) gera a chave (guardada em hash SHA-256), `DELETE /api/terminais/{id}/agente` retira-a, `api/agente/*` autenticado por posto + chave; reentrega ao fim de 2 min, trabalhos com mais de 30 min falham
- [x] Corrigido: `[AllowAnonymous]` na classe `PostosController` anulava as permissões dos outros endpoints dela (agora só na consulta pública)
- [x] Setup (modo Posto): opção «Agente de impressão» com conta de administrador; instala em Programas, `agente.json` protegido (utilizadores só lêem), arranque automático para todos os utilizadores; `criar-setup.ps1` publica e embebe o agente
- [x] Frontend: «Ligada a» e lista das impressoras do posto no formulário; estado do agente (ligado, versão, impressoras) e «Desligar o agente» em Caixa → Terminais
- [x] Testes: 189 xUnit (5 novos: registo/chave/revogação, impressoras só do próprio posto, talão da cozinha no posto, ciclo do agente contra a API), 18 do instalador (2 novos), 29 Vitest, 8/8 E2E (novo: executável real do agente ligado ao servidor de testes, posto na escolha «Ligada a» com as impressoras deste Windows e estado em Terminais)
- [ ] Impressão em papel por um posto real (aqui as impressoras são redireccionadas do Ambiente de Trabalho Remoto; não foi enviado nada para papel)

## Impressoras que imprimiam uma vez e paravam
- [x] Causa provável (não reproduzida aqui com a impressora do cliente): a fila tratava os documentos um a um; um controlador preso (impressora desligada, fila do Windows em erro, janela do controlador que o serviço não mostra) deixava tudo o resto à espera, sem erro
- [x] Servidor: uma fila por impressora (uma impressora presa não atrasa as outras; na mesma impressora mantém a ordem) e tempo máximo por impressão (`Impressao:TempoMaximoSegundos`, 60 s): ao fim dele fica o erro «A impressora não respondeu…» no estado e no aviso, e os documentos seguintes continuam
- [x] Agente do posto: o mesmo tempo máximo; o trabalho preso é dado como falhado e o agente continua
- [x] Testes: 191 xUnit (2 novos: impressora presa não pára o bar nem os envios seguintes; agente sempre a correr com 4 envios seguidos e o primeiro trabalho preso), 18 do instalador
- [ ] Confirmar no restaurante com a impressora real (estado em Configurações → Impressoras e fila do Windows dessa impressora)

## Várias sessões de caixa no mesmo terminal (uma por operador)
- [x] Cada utilizador com permissão de caixa abre a sua própria sessão no terminal (fundo, pagamentos, movimentos e fecho cego próprios); continua uma única sessão aberta por utilizador
- [x] `GET /api/caixa/terminais/{id}/sessao-aberta` devolve a sessão do próprio utilizador nesse terminal (POS, pagamentos, estornos, recibos e despesas usam-na); «Sessões abertas» lista todos os operadores do terminal
- [x] Migration `SessoesCaixaPorOperador` (só índices, sem alterar dados): sai o índice único por terminal, entra o único por utilizador com sessão aberta (criado não único se uma base antiga tiver duplicados)
- [x] Testes: 191 xUnit (reescritos: dois operadores no mesmo terminal, cada um com a sua sessão; aberturas simultâneas do mesmo operador; integridade na BD)

## Configurações «Documentos e POS», conta com dados para factura e venda ao Balcão
- [x] Aba Configurações → Documentos e POS: fecho imprime produtos; contagem cega (o fecho impresso mostra só o valor contado); logótipo nos documentos de 80 mm; cópias de 1 a 10 por documento (talão, anulação, conta, venda a dinheiro, factura, recibo, cotação, nota de crédito, fecho, relatórios), nas impressoras do servidor, dos postos e no navegador (em modo PDF abre uma vez); botões Mesa, Take Away, Delivery e Balcão (o servidor recusa o tipo desligado e fica sempre pelo menos um) e leitor de código de barras
- [x] Conta: depois do rodapé, linhas para preencher à mão o nome comercial e o NUIT
- [x] Venda ao Balcão (`TipoPedido.Balcao`, sem migration): sem mesa nem entrega; talões da cozinha/bar saem ao pagar; depois de paga, o ecrã fica pronto para a venda seguinte
- [x] Leitor de código de barras no POS (teclado rápido + Enter, leituras em fila); sem venda iniciada começa uma venda ao Balcão; Enter no campo de pesquisa também aceita o código
- [x] Avisos passaram para o topo direito (em baixo tapavam o botão Pagar)
- [x] Corrigido: um aviso em tempo real atrasado substituía a venda nova pelo pedido anterior no POS (só se aplica se o pedido ainda estiver no ecrã)
- [x] Testes: 197 xUnit (6 novos), 18 do instalador (sem alterações), 30 Vitest, 8/8 E2E (novo: Balcão com leitor no navegador e botões do POS; o do agente ignorado por haver um agente aberto neste computador); aba, POS e conta (80 mm) revistos em captura
- [ ] Confirmar com um leitor de código de barras físico e com cópias numa impressora real

## Conta paga finaliza o pedido no ecrã da cozinha
- [x] Ao ficar paga a conta (pagamento total), os itens pendentes, em preparação ou prontos passam a entregues e saem do ecrã da cozinha, com registo no histórico do pedido; pagamento parcial não altera nada
- [x] Take Away/Delivery ainda por preparar passam a «Pronto» na lista de entregas; o ecrã e o contador do painel só contam pedidos por pagar (os antigos já pagos também desaparecem)
- [x] Balcão: o talão sai na cozinha/bar ao pagar, mas o pedido não aparece no ecrã (já está pago)
- [x] Testes: 198 xUnit (1 novo: parcial mantém, total finaliza, Take Away pronto; 2 ajustados à regra nova)

## Importação de produtos por Excel
- [x] Modelo `Modelo-Importacao-Produtos.xlsx` (hoje gerado pelo servidor) (folhas Produtos, Instruções e Exemplos; listas e validações), descarregável no próprio ecrã
- [x] Produtos → Importar Excel: analisa o ficheiro e mostra os erros linha a linha sem gravar; só importa quando não há erros, tudo numa transacção (entram todos ou nenhum); até 2000 produtos por ficheiro (mil demoram cerca de 30 s)
- [x] Cada produto segue o caminho do cadastro manual (artigo, ficha técnica, stock inicial, auditoria); categorias e subcategorias em falta são criadas; códigos que já existam são recusados (reimportar não duplica nem actualiza)
- [x] Permissões: produtos.gerir para importar; stock.ajustar para lançar stock inicial
- [x] Testes: 201 xUnit (3 novos, com o modelo publicado), 18 do instalador, 30 Vitest; E2E novo da importação passou; última volta completa 9/10
- [x] E2E «venda à mesa» repetido com a máquina livre: passou (32/32 em 20/11/2026)

## Armazéns, armazém de abate, unidades e quantidade ao lançar
- [x] Stock → Armazéns: criar, renomear, tornar principal e desactivar (só vazio, não principal e sem centros/produtos associados); transferência de vários artigos numa operação (tudo ou nada) e últimas transferências
- [x] Armazém de abate: centro de produção da categoria (ou da principal) → armazém do produto → principal; o stock inicial entra nesse armazém e o estorno repõe onde saiu
- [x] Stock → Unidades (criar, editar, desactivar; a conversão fica presa quando em uso); campo Unidade no produto (artigo automático na mesma unidade; existentes em «un»; com movimentos a unidade não muda)
- [x] Produto «Ao lançar no POS»: directo ou pede a quantidade (teclado no ecrã; também com leitor de código de barras)
- [x] Importação: colunas opcionais Unidade, Armazém e Pede quantidade (o modelo anterior continua a servir)
- [x] Migration `ArmazensUnidadesProduto` só aditiva (colunas e índices; preenche a unidade dos produtos existentes)
- [x] Corrigido: a lista de vendas mostrava os métodos de pagamento por ordem indefinida (agora pela ordem em que foram registados)
- [x] Testes: 207 xUnit (6 novos), 30 Vitest; E2E: novo de quantidade/armazéns/unidades passou, última volta completa 9/11 e licença repetida com sucesso

## SQL Server 2016 ou mais recente
- [x] Consultas geradas para o nível 130 (SQL Server 2016), válidas em todas as versões suportadas; o Setup recusa versões anteriores com mensagem clara e mostra o nome comercial da versão
- [x] Testes do backend correm numa base com nível de compatibilidade 130
- [ ] Instalar num SQL Server 2016/2017/2019 real (aqui só há o 2022: o nível de compatibilidade 130 simula as regras de SQL, não o motor antigo)

## Etiquetas de produto
- [x] Configurações → Etiquetas: largura e altura (mm), dados do produto e a sua ordem (nome, categoria, código, preço, unidade, código de barras), pré-visualização desenhada pelo servidor com o motor da impressão (203 ppp)
- [x] Impressora das etiquetas (função «Etiquetas», do Windows do servidor ou de um posto com agente), só impressão directa; nunca recebe talões, recibos nem relatórios; etiqueta de teste
- [x] Produtos → botão «Imprimir etiquetas» (1 a 500); código de barras Code 128 (o do produto ou, sem ele, o código interno)
- [x] Testes: código de barras e pré-visualização lidos pelo ZXing (leitor independente); impressão, configuração e separação dos talões
- [x] Modelo Excel de importação actualizado: coluna «Impressora dos pedidos» (Bar/Cozinha; vazio = a da categoria) e GERAR na coluna do código de barras (EAN-13 interno, um diferente por linha); ficheiros antigos sem a coluna continuam válidos
- [x] Formulário do produto: botão «Gerar» preenche um código de barras EAN-13 interno (prefixo 20, dígito de controlo, nunca repetido); só fica gravado ao guardar; o campo continua opcional
- [ ] Imprimir numa impressora de etiquetas real (tamanho do rolo e legibilidade em etiquetas pequenas, ex.: 30 × 20 mm)

## Cartões Evento (pré-pagos)
- [x] Menu Cartões Evento: consultar o saldo passando o cartão (pista magnética 1 ou 2, código de barras ou QR code), registar (número lido ou gerado, titular, valor inicial), recarregar, bloquear, extrato e etiqueta com QR code + código de barras (impressora de etiquetas)
- [x] Carregamentos e recargas entram no caixa aberto de quem os faz, pelo método escolhido (Idempotency-Key); o pagamento «Cartão Evento» no POS abate o saldo e não conta na gaveta
- [x] Anular o pagamento ou estornar o pedido para o Cartão Evento devolve o valor ao cartão (estorno só se o pedido foi todo pago com cartões)
- [x] Movimentos só por inserção (carregamento, recarga, pagamento, anulação, estorno) com saldo após; saldo nunca negativo (restrição na BD) e concorrência pela rowversion
- [x] Relatórios → Cartões Evento: resumo, dinheiro por método, por operador, saldos por cartão (em circulação), movimentos; exportação CSV/Excel e documento imprimível
- [x] Permissões cartoes.ver e cartoes.gerir (Administrador e perfis novos de Caixa/Gerente); migration `CartoesEvento` só aditiva
- [x] Perfis já existentes (Caixa, Gerente): as permissões novas passam a ser dadas na actualização (plano de melhorias, Fase 2)
- [ ] Testar com um leitor de cartões magnéticos real
- [x] Etiqueta do cartão: escolhe-se código de barras (Code 128) ou QR code, com pré-visualização; com QR code o número sai em texto

## Conta corrente dos clientes
- [x] Extrato da conta corrente por período: saldo anterior, facturas (débito), recibos em vigor e notas de crédito sobre facturas (crédito), saldo acumulado linha a linha, saldo final e facturas em aberto hoje (vencidas assinaladas); VD e recibos anulados não entram
- [x] Histórico de facturas do cliente: todos os documentos (VD, FT, RC, NC, CT) com estado, origem, forma de pagamento e em dívida; totais só dos documentos em vigor
- [x] Relatório «Facturas a crédito e dívidas»: facturas do período (todas ou de um cliente) com a situação (paga, parcial, em dívida, vencida, creditada) e a dívida de hoje por cliente por antiguidade (não vencido, 1-30, 31-60, 61-90, +90 dias)
- [x] Relatórios → Contas correntes (facturacao.ver ou relatórios de vendas/financeiros), com exportação CSV/Excel; ficha do cliente mostra a dívida e atalhos para o extrato e o histórico
- [x] Os três em documento imprimível (talão 80/58 mm ou A4)

## Impressão dos relatórios
- [x] Todos os relatórios escolhem o papel (80 mm, 58 mm ou A4) também numa impressora do servidor ou de um posto (por omissão, o papel configurado nela; aviso se for diferente)
- [ ] Confirmar numa impressora térmica real que o A4 não é escolhido por engano (o rolo de 80 mm corta o A4)

## Recibo de Take Away e Delivery
- [x] Recibo de pagamento (VD) dos pedidos Take Away: bloco «TAKE AWAY» com o contacto de quem pediu (e o nome, se indicado); sem contacto escrito, o do cliente associado
- [x] Delivery: nome do cliente obrigatório no POS (ou cliente associado), guardado no pedido (migration `NomeEntrega` só aditiva); o recibo mostra «DELIVERY» com nome, contacto e endereço; o nome aparece no ecrã de Delivery e na pesquisa de pedidos

## Cartões Evento: extrato por datas ou caixa
- [x] Extrato do cartão (menu Cartões Evento): tudo, por datas (com saldo no início e no fim do período) ou por caixa (sessão onde o dinheiro entrou ou onde se pagou), com entradas e saídas do filtro
- [x] Relatórios → Cartões Evento: escolha de um caixa do período (resumo, métodos, operadores e movimentos só desse caixa); o documento imprimível segue o mesmo filtro

## Configurações → Postos
- [x] Aba «Postos»: todos os postos registados com estado online (o sistema aberto no posto envia um sinal a cada minuto; offline ao fim de 2 minutos), último utilizador e IP, caixa aberto, agente de impressão e impressoras configuradas; criar, editar (nome, número, descrição), activar/desactivar e desligar o agente
- [x] Posto de ligação dos tablets (no máximo um): código de emparelhamento de 8 caracteres guardado só em hash (mostrado ao gerar), endereço do servidor na rede e QR code `lamgest://emparelhar?servidor=…&posto=…&codigo=…`; novo código invalida o anterior; migration `PostosPresencaTablets` só aditiva
- [x] App Android de venda (`android/`, Sunmi): emparelha com o QR ou o código, abre só POS e Caixa do servidor, e o recibo e a conta saem na impressora do posto ou na do PDA; APK compilado pelo GitHub Actions (release `app-venda`)
- [ ] Testar o APK num PDA Sunmi real: emparelhamento, venda, impressão e versão do WebView
- [ ] Assinar o APK com uma chave própria (segredos `ANDROID_KEYSTORE_*`): sem ela, cada versão nova obriga a desinstalar a anterior

## Funcionamento sem internet
- [x] Firewall do servidor aberta em qualquer perfil de rede, só para a sub-rede local (sem internet o Windows classifica a rede como pública)
- [x] App Android presa ao Wi-Fi local mesmo sem internet; registo do tablet só a partir da rede do servidor e do posto; o QR code só oferece endereços locais, escolhidos pelo IP do posto
- [ ] Testar com a internet desligada, num PDA real

## Cartões Evento: descarga de saldo
- [x] Menu Cartões Evento: descarregar um cartão ou todos os que têm saldo, vendo o saldo de cada um e o acumulado antes de confirmar; devolve o dinheiro (sai do caixa de quem descarrega) ou só retira o saldo; motivo obrigatório, tudo ou nada, Idempotency-Key e recusa se o saldo mudou
- [x] Relatórios → Cartões Evento: secção «Descargas de saldo» (por datas ou caixa, com acumulado, exportação e documento 80 mm/A4); migration `DescargasCartoes` só aditiva

## Pagamentos a crédito no POS
- [x] Método «Fatura a Crédito»: cobre o pedido todo, sozinho; pede o cliente (da lista ou criado ali) e emite uma factura a crédito na conta corrente e no histórico do cliente; não entra no caixa nem no fecho; corrige-se com nota de crédito (o estorno é recusado)
- [x] POS → «Pagamento de Fatura»: escolhe-se a factura, pagamento completo ou parcial (valor pago ao lado do valor em dívida), a forma de pagamento e emite-se o recibo (impressora de caixa, PDA ou janela de impressão do posto)
- [x] Registo com saldo e recarga do Cartão Evento: recibo de 80 mm na impressora de pagamentos do terminal
- [x] App de venda: no pagamento com Cartão Evento, tocar no campo do cartão abre a câmara (QR code ou código de barras)

## Impressoras térmicas: corte, margem e gaveta
- [x] Talões de 58/80 mm desenhados na área imprimível indicada pelo driver (72/48 mm por omissão), encostados à esquerda
- [x] Corte do papel no fim de cada talão (ESC/POS GS V, enviado em RAW depois do documento), configurável por impressora; ligado por omissão
- [x] Impressora de pagamentos abre a gaveta (ESC p) em cada pagamento confirmado, recibo de factura, carregamento/recarga de Cartão Evento e devolução de saldo; botão «Abrir gaveta» no POS (auditado); migration `CortePapelGaveta` só aditiva, liga a gaveta nas impressoras de caixa existentes
- [ ] Testar numa térmica real (corte, gaveta e margem); os postos com agente de impressão precisam do Setup novo

## Modo de testes e início da produção
- [x] Depois da instalação o sistema está em modo de testes (faixa no topo para todos os utilizadores)
- [x] Configurações → Sistema: «Apagar dados de teste e iniciar produção» (palavra-passe + frase «APAGAR DADOS DE TESTE», cópia de segurança da base antes, tudo numa transacção, auditoria) ou «Iniciar produção mantendo os dados»; só uma vez
- [x] Apaga pedidos, pagamentos, documentos, caixa, despesas, clientes, cartões, reservas, compras, movimentos de stock e inventários; saldos a zero; numeração recomeça; mesas livres. Fica: configurações, produtos, utilizadores, funcionários, mesas, impressoras, postos, fornecedores, licença
- [ ] Instalações que já vendem a sério: escolher «Iniciar produção mantendo os dados» logo após a actualização

## Auditoria
- [x] Menu Administração → Auditoria (permissão auditoria.ver: Administrador e Gerente): registos por período, módulo, utilizador e texto (procura também nos detalhes), mais recentes primeiro, detalhes de cada registo, exportação CSV/Excel; só consulta (regra 10)
- [x] Atalhos da Auditoria: Anulações e estornos, Descontos e preços, Dinheiro no caixa, Segurança e Configurações (várias acções de uma vez)

## Dia de operação: Abrir Dia / Fechar Dia
- [x] Menu Caixa: barra do dia com «Abrir Dia» e «Fechar Dia» (permissão caixa.dia); separador «Dias de operação» com o histórico e a reimpressão
- [x] Sem dia aberto os caixas não abrem (configuração «Exigir Abrir Dia», ligada por omissão, em Configurações → Documentos e POS); cada sessão de caixa fica no dia aberto
- [x] Um só dia aberto; cada data uma vez; dia futuro recusado; um dia fechado não se reabre
- [x] Fechar Dia só com todos os caixas do dia fechados (avisa dos pedidos em aberto); resumo calculado no servidor e gravado no fecho, com número FD (série própria) e auditoria
- [x] Documento de fecho do dia em 80/58 mm ou A4: resumo, caixas (recebido, esperado, contado, diferença), meios de pagamento por caixa, outros movimentos, controlo e produtos vendidos por categoria
- [x] Migration `AbrirFecharDia` só aditiva (tabela DiasOperacao e coluna opcional SessoesCaixa.DiaOperacaoId)
- [x] Instalações existentes: o perfil Gerente recebe «Abrir e fechar o dia» na actualização (Fase 2)

## Responsável da mesa e mesas de outros utilizadores
- [x] Cada pedido guarda o utilizador responsável (quem abriu a mesa); migration `ResponsavelPedido` só aditiva, preenche os pedidos existentes com quem os criou
- [x] Mapa de mesas, escolha de mesa no POS e painel do pedido mostram «Aberta por …»
- [x] Permissão pos.mesas-outros («Ver e lançar em mesas abertas por outros utilizadores»): sem ela vê quem abriu, mas não o total nem o conteúdo; o servidor recusa ver, lançar, enviar, pedir a conta, reimprimir e transferir; os pedidos abertos de outros não aparecem na lista
- [x] Perfis novos: Administrador, Gerente e Caixa com a permissão; Garçom sem ela. Pagar não depende do responsável; pedidos já pagos consultam-se sempre
- [x] «Passar mesa» no POS (com a permissão): muda o responsável, fica no histórico e na auditoria
- [x] App dos tablets: abre o POS do servidor, por isso já tem o responsável e a regra (sem APK novo)
- [x] Instalações existentes: os perfis Gerente e Caixa recebem «Ver e lançar em mesas de outros» na actualização (Fase 2)

## Ecrã táctil, comentários e stock no POS
- [x] Teclado no ecrã próprio (letras com acentos, símbolos e teclado numérico nos campos de valores) ao tocar num campo de texto: pesquisa, motivos, comentários, nomes…; não tira o foco ao campo e os diálogos sobem acima dele
- [x] Modo por posto no topo do ecrã (Teclado: Automático — só ecrãs tácteis; Sempre; Nunca), guardado no navegador; nos tablets/PDA por omissão Nunca (o aparelho já tem teclado)
- [x] Comentário livre por produto («Comentário», ex.: «sem batata»), com sugestões configuráveis em Configurações → Documentos e POS (uma por linha)
- [x] Comentário depois do envio: grava, fica no histórico e sai um talão de ALTERAÇÃO nos centros de produção desse produto
- [x] Comentário do pedido inteiro no POS (sai no fim dos talões seguintes)
- [x] Configurações → Documentos e POS → Ecrã POS: «Mostrar o stock nos botões dos produtos» (desligado por omissão); stock do armazém do produto (ou do principal) em unidades vendidas, laranja no mínimo, vermelho a zero; actualiza-se a cada venda

## Impressão automática dos fechos
- [x] Configurações → Documentos e POS: «Imprimir o fecho automaticamente ao fechar» (ligado por omissão)
- [x] Ao confirmar o fecho de caixa ou o Fechar Dia, o documento sai na impressora de caixa do terminal (papel e cópias do fecho); sem impressora de caixa no servidor, abre a janela de impressão do navegador (80 mm no caixa, A4 no dia); uma falha só avisa, o fecho fica feito e o botão «Imprimir» continua

## Folha de contagem do inventário
- [x] Stock → Inventários → inventário: «Imprimir folha de contagem» (80/58 mm ou A4, navegador ou impressora do servidor): artigos por ordem alfabética, unidade e espaço para a quantidade contada, data e assinaturas
- [x] Contagem cega por omissão (sem o saldo do sistema); opção «Mostrar o saldo do sistema»

## Tablets fora do restaurante (VPN)
- [x] Configurações → Postos: «Tablets fora do restaurante (dados móveis)» com o endereço do servidor na VPN (detecta endereços Tailscale 100.64.0.0/10); configuração validada e auditada
- [x] App de venda: guarda o endereço externo quando abre no Wi-Fi do restaurante (GET /api/tablets/ligacao, sem sessão); usa a rede local e, se não responder, a VPN (solta-se do Wi-Fi para o tráfego seguir pela VPN)
- [x] Emparelhamento continua só na rede do restaurante; firewall do Setup aceita a rede local e a VPN (nunca a internet)
- [x] Guia: docs/ACESSO_EXTERNO.md
- [ ] Testar num tablet real com Tailscale e dados móveis (APK nova)

## Várias lojas (seletor de lojas)
- [x] Cada servidor tem identidade própria (identificador, nome, NUIT, cor): GET /api/loja sem sessão
- [x] Configurações → Lojas: acrescentar outra loja pelo endereço da VPN (confirma a identidade; recusa a própria loja e repetidas), importar a lista de outra loja, retirar, cor desta loja; auditado; migration `LojasLigadas` só aditiva
- [x] Seletor «Loja» no ecrã de entrada (todas as lojas conhecidas) e no topo (permissão «Mudar de loja»; sem ela só o nome da loja)
- [x] App Android: várias lojas no aparelho (as antigas passam a primeira loja), «Aparelho de gestor» recebe as lojas ligadas, seletor no ecrã de entrada pela ponte da app, botão «Mudar de loja» quando uma loja não responde
- [ ] Testar com dois servidores reais na mesma VPN e a APK nova num telemóvel de gestor

## App Android completa e responsividade
- [x] A app mostra os mesmos menus do computador, conforme as permissões de quem entra (garçom: POS/Mesas; gerente/administrador: também a administração); deixou de limitar a POS e Caixa
- [x] Botão «Ler com a câmara» (só na app): código de barras na ficha do produto, pesquisa de produtos, pesquisa e código dos artigos de stock e pesquisa do POS (lança o produto como o leitor)
- [x] Topo compacto em telemóvel e tablet (estado da ligação, tempo real e data só em ecrãs largos; nome truncado; sem o seletor de teclado na app)
- [x] Auditoria de responsividade (telemóvel 412 px e tablet 800 px, 23 ecrãs): nada sai da largura do ecrã; tabelas largas deslizam dentro do cartão
- [ ] Versão iPhone (PWA com HTTPS ou app iOS): adiada

## Folha de contagem: ordem e opções
- [x] Artigo de stock com categoria (ou subcategoria) do catálogo e localização no armazém; os artigos dos produtos herdam a categoria do produto (os existentes recebem-na da receita de um só artigo); migration `ArtigoCategoriaLocalizacao` só aditiva
- [x] Ordem da folha: alfabética, por código, por categoria e subcategoria, por tipo de artigo, por localização (títulos por grupo; «sem categoria/localização» no fim); a última ordem fica lembrada no posto
- [x] Opções: mostrar o saldo do sistema (cega por omissão), só algumas categorias (com as subcategorias), esconder os de saldo zero, uma página por grupo em A4 (com «Contado por» em cada folha)
- [x] Ecrã do inventário com filtro por categoria e a mesma ordem da folha (títulos dos grupos)

## Conta, recibo e licença
- [x] Configurações → Documentos e POS → «Conta e recibo»: imprimir ou não os dados para factura (nome comercial e NUIT a preencher) no pedido de conta (ligado por omissão)
- [x] Linha do provedor do sistema («Provedor do sistema: LAM Company» e contactos) no fim da conta e da venda a dinheiro, só nos talões de 58 e 80 mm (não sai em A4); pode desligar-se na mesma secção
- [x] Aviso de renovação da licença a 15 dias do fim (antes 30), com os contactos da LAM Company nas mensagens de aviso, tolerância e expirada

## Visor do cliente
- [x] Configurações → Postos → «Visor do cliente» por posto: sem visor, visor de poste (porta COM, comandos ESC/POS, CD5220 ou texto simples, velocidade, 16/20/40 caracteres) ou segundo monitor; «Guardar e testar» mostra uma mensagem de teste; migration `VisorCliente` só aditiva
- [x] Detecção automática pelo agente do posto: portas COM com o nome do aparelho do Windows e ecrãs ligados (enviados com as impressoras); o tipo e a porta ficam sugeridos quando há só um
- [x] O POS avisa o servidor do pedido no ecrã e do valor recebido no pagamento; o servidor compõe o conteúdo a partir do pedido gravado (artigos, total, recebido e troco, depois o troco e o agradecimento durante 10 s)
- [x] Agente: pedido longo ao servidor (`/api/agente/visor`), escreve as 2 linhas na porta COM ou abre a página do visor no Microsoft Edge em ecrã inteiro no segundo monitor (volta a abri-la se a fecharem; ligar o monitor mais tarde também serve)
- [x] Página do visor (`/visor?terminal=…&chave=…`) sem sessão, só com a chave do endereço (pode trocar-se); serve também num tablet virado para o cliente
- [x] Mensagens de boas-vindas e de agradecimento (iguais em todos os postos), no fim da página Postos
- [ ] Verificar com um visor de poste real (ESC/POS e CD5220) e um segundo monitor num posto com o agente instalado

## Ecrãs tácteis de 15" (1024x768)
- [x] Menu lateral recolhível (só ícones): botão no cabeçalho, escolha guardada no computador; recolhido por omissão em ecrãs com menos de 1280 px
- [x] POS: painel do pedido mais estreito em 1024 (320 px; 384 px a partir de 1280), grelha de produtos com colunas pelo espaço real (4 colunas a 1024x768 em vez de 3); cabeçalho mais baixo; o botão Pagar fica à vista mesmo com as faixas de aviso
- [x] Configurações → Postos → «Ecrã» por posto: modo ecrã táctil (botões, campos e produtos maiores) e tamanho do sistema 90/100/110/125%; chega ao navegador do posto no sinal de presença e fica guardado para a abertura seguinte (antes do login); migration `EcraPosto` só aditiva
- [x] POS, painel do pedido compacto: responsável da mesa (e cliente, garçom e comentário, se houver) no topo junto do número; Associar cliente, Comentário do pedido, Reimprimir talões, Desconto, Transferir, Passar mesa e Cancelar pedido no menu «⋯» (com as mesmas permissões); à vista só Enviar, Pedir conta e Pagar
- [ ] Verificar num monitor táctil de 15" real e afinar o tamanho recomendado

## Balança
- [x] Produto: «Código na balança (PLU)», único; vendido a peso = unidade kg e «Pede a quantidade»; migration `Balanca` só aditiva
- [x] Etiquetas da balança (EAN-13 com peso em gramas ou preço): formato em Configurações → Documentos e POS (prefixos, algarismos do código, peso/preço, decimais do preço); o servidor descodifica, confere o algarismo de controlo e escolhe o produto; o POS lança-o com a quantidade (leitor, pesquisa ou câmara do PDA)
- [x] Balança ligada ao posto (porta COM) em Configurações → Postos → «Balança»: contínua, a pedido ENQ (Toledo/Prix) ou a pedido «W» (CAS, Dibal…), velocidade e 8N1/7E1; o agente só abre a porta enquanto o POS pede o peso; leitura de teste ao vivo
- [x] POS: produtos em kg/g mostram o peso ao vivo, «A estabilizar…» e «Usar peso» só com o peso estável; avisos (sem resposta, porta, sobrecarga, peso negativo); escrever à mão continua possível
- [x] Visor do cliente durante a pesagem: produto, peso, preço por kg e valor (calculado no servidor)
- [ ] Verificar com balanças reais (etiquetadora e balança ligada ao posto) e afinar os modos de leitura pelas marcas usadas

## Matérias-primas e categorias só de stock
- [x] Categoria «Não mostrar no POS (só para os artigos de stock)»: a categoria, as subcategorias e os produtos dela não aparecem no POS (filtro no servidor); etiqueta «Só stock» na lista; migration `CategoriaOcultaNoPos` só aditiva
- [x] Stock → Artigos: filtro por categoria (com as subcategorias; «Sem categoria»); compras e fichas técnicas com os artigos agrupados por categoria
- [x] Pedido no POS: quantidades com vírgula decimal (0,485 kg)

## Acompanhamentos dos pratos
- [x] Produtos → Acompanhamentos: grupos (ex.: «Acompanhamento», escolher 1 a 2) com opções (Arroz, Batata, Salada fria), artigos de stock gastos por prato e os pratos que os pedem; opções retiradas ficam inactivas; migration `Acompanhamentos` só aditiva
- [x] POS: ao tocar no prato abre a escolha (botões grandes; mínimo e máximo validados também no servidor); o preço não muda; linha do pedido com «+ Arroz»
- [x] Talão da cozinha, ecrã da cozinha, conta e recibo com os acompanhamentos por baixo do prato; factura com «Prato (Arroz, Salada fria)» na descrição
- [x] Stock: no fecho, os artigos dos acompanhamentos somam-se aos da ficha técnica (um movimento por artigo e item); estorno devolve tudo

## Fichas de produto e de artigo
- [x] Produto: mudar a unidade com stock já movimentado — mesma natureza (kg → g) a ficha converte; natureza diferente (un → kg) com stock a zero cria um artigo novo (o antigo fica inactivo com o histórico); com stock é recusado com a quantidade e o caminho (Ajuste)
- [x] Artigo: código automático A0001, A0002… (só leitura na ficha); armazém escolhido entre os armazéns do sistema (proposto nos ajustes e nas transferências; botão de transferir sempre visível); migration `ArmazemDoArtigo` só aditiva
- [x] Erros: o servidor indica o campo («errors») e as fichas de produto e de artigo põem o cursor nesse campo

## Modo claro / escuro
- [x] Botão ☀/☾ na barra de cima alterna o tema; a escolha fica em cada computador (na primeira vez segue o Windows)
- [x] Cores do Tailwind (cinzentos, superfícies, azul, vermelho, verde, âmbar) em variáveis CSS (`src/tema.css`): todos os ecrãs mudam; visor do cliente e barra lateral com as suas cores; impressão do ecrã sempre clara; gráficos com cores de cada tema

## Stock inicial do artigo e armazém dos ingredientes
- [x] Ficha do artigo (só ao criar): stock inicial com quantidade, custo (passa a custo médio) e armazém onde entra; movimento «Stock inicial»; exige a permissão de ajustes; ao editar é recusado
- [x] Ficha técnica e acompanhamentos: «Sai do armazém» em cada ingrediente (Automático = regra actual) e «Aplicar a todos»; a baixa da venda usa o armazém da linha (inactivo → automático); stock no POS idem; migration `ArmazemDasFichas` só aditiva

## Revisão dos relatórios e fecho do dia com contas abertas
- [x] Configurações → Documentos e POS: «Permitir fechar o dia com contas abertas» (ligada por omissão); desligada, «Fechar Dia» é recusado e lista as contas; ligada, as contas transitam e saem no fecho (ecrã e documento)
- [x] Vendas: quantidades com a unidade (kg…) no ecrã, no Excel e nos documentos; ordenar por quantidade dentro de cada unidade; produtos das categorias só de stock fora de «sem vendas»
- [x] Anulações: itens anulados com os acompanhamentos
- [x] Stock e compras: filtro por armazém (URL ?armazem=, também no documento), armazém em consumo/ajustes/entradas, stock inicial nas entradas
- [x] Novos: Acompanhamentos (por opção, por prato, artigos estimados), Existências por armazém (filtro por armazém e categoria), Transferências entre armazéns (percursos); com documento imprimível

## Relatórios impressos em grelha
- [x] A4 (navegador, impressão directa e PDF iguais): título à esquerda com o período à direita, quadros de resumo no topo, uma grelha por secção com faixa escura (título e resumo), títulos das colunas repetidos em cada página, linhas alternadas, subtotal e total num quadro
- [x] Alertas a vermelho (abaixo do mínimo, diferenças de caixa, facturas vencidas…) com legenda; a faixa nunca fica sozinha no fim da página; grelhas da mesma forma com as mesmas larguras de colunas
- [x] Os 21 relatórios convertidos (vendas, produtos, pagamentos, despesas, financeiro, stock, existências, transferências, acompanhamentos, lista de vendas, clientes, IVA, anulações, fecho de caixa, fecho do dia, folha de contagem, cartões, descargas, facturas a crédito, histórico e extrato do cliente)
- [x] Talões de 58/80 mm e PDA continuam compactos e a preto: colunas de texto juntas na descrição, alertas com «(!)», sem as linhas só de A4

## Idioma Português / Inglês
- [x] Seletor PT | EN no ecrã de entrada e na barra de cima; a escolha fica em cada computador (como o tema) e a página recarrega no idioma escolhido
- [x] Tradutor do ecrã (`src/i18n/tradutor.ts`) com o dicionário `src/i18n/en/` (um ficheiro por módulo desde 19/12/2026) (≈2600 textos e ≈330 modelos com partes variáveis), carregado só em inglês; as páginas continuam escritas em Português
- [x] Mensagens da API (erros, validações, avisos), confirmações (confirm/alert) e dicas (title, placeholder) também traduzidas; datas com nomes de dias/meses em inglês; números e moeda mantêm o formato de Moçambique
- [x] Não se traduzem: dados escritos pelos utilizadores (nomes, produtos, categorias), zonas marcadas com translate="no" e os documentos impressos (ficam em Português, idioma fiscal da empresa)
- [ ] App do PDA (Android) em inglês: fica para uma segunda fase

## Configurador da base de dados (LAMGest-Configurar.exe)
- [x] Programa próprio (.NET Framework 4.7.2, ≈200 KB) instalado pelo Setup no servidor (pasta da aplicação) e nos postos, com atalho no menu Iniciar
- [x] Entrada com o código de acesso do LAMGest (mesma derivação PBKDF2 do Setup; o código não está no repositório) e bloqueio de 5 min após 5 erros
- [x] Servidor: lista só bases `LAMGestRestaurant…` com a situação (actualizada, antiga, mais recente, vazia, não LAMGest); actualiza bases antigas só com confirmação e cópia de segurança; dá acesso à conta do serviço; muda servidor.json e a tarefa das cópias; reinicia e verifica /api/saude, repondo a configuração anterior se falhar; auditoria nas duas bases
- [x] Posto: muda servidor, porta e número (atalhos e posto.json) e regista de novo o agente de impressão
- [x] Testes automáticos (configurador 19, instalador +1) e capturas das janelas
- [ ] Verificar uma troca real de base num servidor de teste (não feito na máquina de desenvolvimento, para não reiniciar o serviço em uso)

## Plano de melhorias — Fase 1: proteger o cliente (ver PLANO_MELHORIAS.md)
- [x] Dependências do frontend sem vulnerabilidades conhecidas (`react-router` 7.18, `zod` 4, `fflate` 0.8.3; `npm audit` limpo)
- [x] Limite de tentativas de entrada por computador (20 por minuto em `/api/auth/login` e `/api/auth/login-pin`, configurável em `Seguranca:EntradasPorMinuto`; resposta 429 com mensagem)
- [x] Estado do servidor (Configurações → Sistema) e faixa de avisos para quem gere as configurações: cópia falhada ou antiga, base perto dos 10 GB do Express, disco com pouco espaço
- [x] O script de cópias escreve `backup-estado-<Base>.json`; o servidor lê-o e também o `msdb` (cópias do Setup e do configurador)
- [x] Manutenção semanal da base no mesmo script (domingo): índices fragmentados e estatísticas; o Setup e o configurador dão à conta SYSTEM `db_ddladmin` e `VIEW DATABASE STATE`
- [x] Protecção contra erros de ecrã: a página mostra «Ocorreu um erro neste ecrã» com «Recarregar o ecrã» em vez de ficar em branco; os erros (também os fora dos componentes) vão para o log do servidor (`/api/sistema/erros-cliente`, limitado por computador)
- [ ] Decisão legal: confirmar com o contabilista se a AT exige certificação do programa de facturação (item 1 do plano)
- [ ] Instalações existentes: voltar a correr o Setup em modo Servidor para a conta SYSTEM receber as permissões da manutenção semanal

## Plano de melhorias — Fase 2: verificação automática e actualizações sem surpresas
- [x] Verificação no GitHub Actions (`.github/workflows/verificacao.yml`): em cada push para main, frontend (lint, testes, tipos, build, `npm audit`) e, em Windows com SQL Server LocalDB, os testes do backend, do instalador e do configurador; E2E todas as noites e a pedido
- [x] Verificação no GitHub a passar (22/11/2026, commit ec9b7c2): acertos para o LocalDB (pasta de cópias) e para servidores lentos (chave do pagamento); os testes falhados aparecem como anotações
- [ ] Confirmar a primeira execução nocturna dos E2E no GitHub (Edge e LocalDB no runner)
- [x] Permissões novas: o registo `seguranca.permissoes-distribuidas` guarda as permissões já distribuídas; numa actualização, as novas são dadas aos perfis padrão que as têm por omissão (as escolhas do administrador nas outras mantêm-se) e ficam na auditoria (`perfis.permissoes-novas`); bases antigas recebem uma vez as permissões criadas depois da primeira versão (facturação, cartões, dia, mesas de outros, lojas)
- [x] Teste das traduções (`src/i18n/traducoes.test.ts`): falha quando um texto de ecrã não tem tradução em `src/i18n/en/`; corrigidas 12 frases que ficavam em português no modo inglês
- [x] TAREFAS.md arrumado (itens já feitos marcados, E2E repetido removido)

## Plano de melhorias — Fase 3: instalação e distribuição
- [x] Desinstalação no Setup («Remover o LAMGest deste computador», com o código de instalação): serviço, tarefa, firewall, aplicação, atalhos, agente, configurador, registo do posto e autoridade local; nunca a base de dados, as cópias, a configuração nem os logs
- [x] HTTPS na rede local: autoridade local por servidor (criada pelo Setup, reutilizada nas actualizações) e certificado para o nome e todos os IP (3 anos); serviço em HTTP 8080 + HTTPS 8443; `/api/sistema/certificado` (e `.cer`) para postos e tablets; opção «Só HTTPS» (reencaminhamento 308 e cookie só em HTTPS)
- [x] Postos em HTTPS: o Setup e o configurador descarregam a autoridade, mostram a impressão digital, instalam-na nas raízes do computador e passam atalhos e agente para https; registo do agente já cifrado
- [x] Configurações → Sistema: estado do HTTPS, validade do certificado e avisos (a expirar, expirado, endereço do servidor que o certificado não cobre)
- [x] App LAMGest Venda: guarda a autoridade de cada loja e passa sozinha para HTTPS; só aceita certificados assinados por ela (WebView e pedidos da app)
- [ ] Compilar e testar a app Android com HTTPS num PDA real (a compilação corre no GitHub depois do push)
- [x] Assinatura de código no `criar-setup.ps1` (Setup, aplicação, agente e configurador) quando há certificado (`LAMGEST_ASSINATURA_PFX`/`_IMPRESSAO`)
- [ ] Comprar o certificado de assinatura de código (OV ou EV) e gerar um Setup assinado
- [x] `scripts/criar-chave-apk.ps1`: cria a chave da app Android fora do repositório e prepara os segredos do GitHub
- [ ] Criar a chave do APK e gravar os segredos no GitHub (o utilizador, com a sua palavra-passe)
- [x] `scripts/verificar-instalacao.ps1` (vai no pacote): verificação só de leitura do servidor e do posto, com OK/AVISO/FALHA; `TESTE_INSTALACAO.md` com os passos de HTTPS, tablets e remoção
- [ ] Seguir `TESTE_INSTALACAO.md` numa máquina virtual limpa (servidor, posto, HTTPS, «Só HTTPS» e remoção)
- [x] Revisão da pasta instalada (23/11/2026): a pasta do programa (`C:\LAMGestRestaurant`) herdava da raiz do disco a permissão de qualquer utilizador criar ficheiros (uma DLL que o serviço carregaria, uma página servida pelo sistema). O Setup passa a substituir as permissões (só SYSTEM e Administradores alteram; Utilizadores e o serviço lêem) e os logs ficam só para administradores e o serviço; a API publica-se sem `.pdb` e sem o caminho da máquina de compilação, e o `criar-setup.ps1` recusa um pacote com ficheiros de desenvolvimento; `verificar-instalacao.ps1` verifica as permissões e os ficheiros (`PermissoesTests`)
- [ ] Correr o Setup novo no servidor e confirmar com `verificar-instalacao.ps1` (hoje: 3 falhas de permissões e os `.pdb`)
- [ ] Decidir se o repositório no GitHub deve passar a privado (hoje é público: qualquer pessoa vê o código)

## Plano de melhorias — Fase 4: desempenho e manutenção do código
- [x] Frontend carregado por módulo (`React.lazy` em `src/paginasApp.ts`): o ficheiro inicial passou de 1,6 MB para 0,5 MB; o POS descarrega-se em segundo plano logo depois de entrar; um módulo que falha depois de uma actualização do servidor recarrega a página uma vez; o visor do cliente também é carregado à parte
- [x] Teste de volume (`VolumeRelatoriosTests`, só a pedido com `LAMGEST_TESTES_VOLUME=1`): um ano de vendas DEMO numa base de testes e o tempo de 15 relatórios e documentos; todos abaixo de 10 s
- [x] Relatório de vendas agrupado por produto no SQL e dois índices de cobertura para os relatórios (migration `IndicesRelatorios`, só índices: o índice simples das linhas por pedido é substituído pelo novo, que tem a mesma coluna)
- [x] Regras SQL comuns ao instalador e ao configurador num só ficheiro (`instalador/Comum/RegrasSql.cs`, compilado nos dois)
- [x] Ficheiros grandes divididos por assunto: `ServicoDocumentosRelatorio` (6 ficheiros), `ServicoPedidos` (5), tipos do frontend (`src/types/*.ts`, reexportados por `api.ts`) e o POS (`InicioVenda`, `ListaPedidos`, `useLeitorCodigos`, `tiposPos`)
- [x] Contrato frontend/API: `ContratoFrontendTests` compara os campos dos tipos do frontend com o OpenAPI da API (95 tipos) e falha se o ecrã esperar um campo que o servidor não envia (em vez de gerar `api.ts`, que obrigaria a mudar todos os ecrãs)
- [x] Testes de componentes: pagamento no POS (troco, referência, divisão, idempotência ao repetir, caixa fechado), ecrã de entrada e leitor de código de barras (fila, etiquetas da balança, campos e diálogos); servidor falso comum em `src/testes/servidorFalso.tsx`
- [x] E2E divididos em 4 grupos (`01-entrada`, `02-vendas`, `03-gestao`, `99-producao`) com auxiliares em `e2e/ajudas.ts`; sem esperas fixas (o leitor do POS assinala `data-leitor-codigos="activo"`)
- [ ] O documento «Pagamentos» de um ano inteiro tem cerca de 19 MB (uma linha por pagamento): avaliar se deve pedir um período menor, como a lista de vendas

## Plano de melhorias — Fase 5: verificação no restaurante
- [x] Lista única para a visita em `docs/VERIFICACAO_RESTAURANTE.md` (impressoras e gaveta, etiquetas e balanças, leitores, visor e monitores, PDA, HTTPS e cópias), com o passo, o resultado esperado e a tarefa de `TAREFAS.md` que cada verificação fecha
- [ ] Fazer a visita com o equipamento real e passar os resultados para este ficheiro

## APK para Android 5.0+ e programa do posto sem navegador (23/11/2026)
- [x] Análise da APK que não instalava («Erro de análise do pacote»): o ficheiro está íntegro e bem assinado (v2), mas exigia Android 7.0 (`minSdk 24`)
- [x] APK para Android 5.0+ (`minSdk 21`, desugaring para o leitor de QR, alternativas das funções de rede e do WebView das versões antigas); o ecrã de venda continua a exigir o Android System WebView 70+ (a app avisa)
- [ ] Compilar no GitHub e instalar num tablet/telemóvel com Android 5 ou 6 e num com Android 7+ (emparelhar, vender, imprimir no PDA)
- [x] Programa do posto sem navegador: `LAMGest-Agente.exe --app=…` abre o sistema numa janela própria (WebView2) com os mesmos argumentos dos atalhos do Chrome; ecrã inteiro (F11), impressão directa sem janela (documentos numa vista escondida aberta no servidor, com o logótipo; se falhar, janela de impressão), visor do cliente noutra janela (ecrã inteiro no segundo monitor), PDF, páginas de fora no navegador do Windows, página «Sem ligação ao servidor» com nova tentativa a cada 5 s; sem WebView2 abre o Chrome/Edge como antes
- [x] Setup: com o WebView2, os atalhos do posto abrem o programa; o executável só fecha os programas que correm da pasta que vai substituir (os testes deixaram de fechar o agente do computador); `verificar-instalacao.ps1` verifica o programa e o WebView2
- [ ] Verificar no restaurante: impressão directa de recibo e talão de 80/58 mm pelo programa, visor no segundo monitor e ecrã táctil (`VERIFICACAO_RESTAURANTE.md`, D6–D8)

## Inventário a zero (23/11/2026)
- [x] Stock → Inventários → Novo inventário → «Inventário a zero»: todas as contagens começam em 0 (com os artigos inactivos que ainda têm saldo), pede para escrever ZERAR; ao confirmar, o stock do armazém fica a zero com movimentos de inventário e auditoria (nada é apagado); um por armazém

## App de venda descarregada do servidor (23/11/2026)
- [x] Nova análise da APK (Samsung A14, One UI 7 = Android 15): igual à do GitHub, manifesto, alinhamento e assinaturas correctos; o erro vem de abrir o ficheiro dentro do WhatsApp
- [x] O servidor serve a APK na rede local (`/api/app-venda/LAMGest-Venda.apk`, sem sessão, sempre em HTTP mesmo com «só HTTPS»); o Setup inclui-a (`android\` na instalação) e falha se faltar em `publicar\`; `verificar-instalacao.ps1` confirma-a
- [x] Configurações → Postos → «Instalar a app de venda»: QR e endereço de descarga (escolha da placa de rede), tamanho e versão, passos de instalação; sem APK pede o Setup novo
- [x] Instalar no Samsung A14 pelo QR do servidor (depois do Setup novo no servidor): instalou (confirmado pelo utilizador, 23/11/2026)

## App de venda pela VPN e Radmin VPN (25/11/2026)
- [ ] (código feito, falta compilar e testar a APK) Ecrã branco pela VPN: a app só avisava quando falhava a página principal; agora mostra o erro (endereço e ficheiro) se o sistema não aparecer em 40 s ou faltar um ficheiro .js/.css do servidor, com o teste no Chrome sugerido
- [ ] (código feito, falta compilar e testar a APK) Com «Só HTTPS», o reencaminhamento 8080 → 8443 do mesmo servidor deixou de ser bloqueado na app; o endereço da VPN em HTTP passa para HTTPS se a autoridade for a da loja
- [x] Radmin VPN: a placa Radmin (26.x) aparece como VPN em Configurações → Postos, com aviso de que não há app oficial para Android; o Setup abre a firewall a 26.0.0.0/8 quando a Radmin está instalada; `docs/ACESSO_EXTERNO.md`
- [ ] Compilar a APK nova no GitHub, pô-la no Setup e testar num telemóvel pela VPN (Tailscale; e o cliente «OpenRAD VPN» se o utilizador o mantiver)

## Licenças mensais e cobrança (25/11/2026)
- [x] Gerador com base SQL Server do fabricante (`LAMGestLicencas`, autenticação do Windows): clientes (plano, valor por mês, estado), pagamentos (anulação com motivo, nada se apaga), licenças emitidas e histórico só de inserção (trigger)
- [x] Registar pagamento emite logo a licença até ao fim do período pago (continua do período anterior se pago até 7 dias depois; senão conta da data) e copia a mensagem para o cliente; suspender/reactivar/cancelar com motivo; licença sem pagamento com motivo
- [x] Painel: situação de cada cliente (em dia, a vencer em 7 dias, em atraso, suspenso), filtros, receita mensal; importação do `registo.json`; cópia de segurança da base; `docs/LICENCAS.md`
- [x] Sistema: licenças de até 45 dias avisam só nos últimos 5 dias (as longas continuam com 15)
- [x] Testes do gerador (regras e base de testes) e passo novo no CI
- [x] Ligação à base: lista as instâncias do SQL Server deste computador e permite entrar com utilizador do SQL Server (ex.: sa), com a palavra-passe cifrada pelo Windows (DPAPI); erros explicados (sem permissão para criar a base, login recusado, instância não encontrada)
- [ ] Abrir o gerador novo no computador do fabricante (com o sa, se for preciso) e preencher o plano e o valor de cada cliente importado

## Data do servidor errada (25/11/2026)
- [x] Abrir Dia mostra a data em grande e, se a hora do servidor diferir da do posto em mais de 10 min, se a data não for a do posto ou se passaram vários dias desde o último dia, pede «Confirmo que a data está certa»
- [x] Anular um dia aberto por engano (permissão `caixa.dia-anular`, só sem caixas, com motivo e auditoria): fica «Anulado», não ocupa a data nem impede as datas seguintes (migration `DiaAnulado`: só colunas novas e o índice da data filtrado)
- [x] Código de desbloqueio do relógio (`LAMGESTR1.…`): o sistema mostra o pedido `NUIT-AAAAMMDDHHmm` no bloqueio «relógio atrasado»; o gerador emite o código (só para esse pedido, 3 dias, fica no histórico); Configurações → Licença → «Desbloquear»; `docs/LICENCAS.md`
- [x] Cópia diária guarda sempre as 7 mais recentes (`-MinimoCopias`): um relógio adiantado já não apaga as cópias anteriores
- [x] Configurações → Sistema avisa quando a hora do servidor difere da deste computador em mais de 10 min
- [ ] Verificar no restaurante: abrir o dia com a data do servidor adiantada (aviso), anular o dia e, depois de acertar a data, desbloquear o relógio com o código do gerador

## Cartões Evento lidos pelo telemóvel (26/11/2026)
- [x] Registar cartão e Consultar saldo: botões «Câmara» (código de barras ou QR) e «NFC» na app LAMGest Venda; no computador não aparecem
- [x] Pagamento com Cartão Evento no POS da app: também lê por NFC
- [x] App Android: lê o número do chip dos cartões sem contacto (NFC: MIFARE, NTAG…), em hexadecimal (ex.: `04A1B2C3D4E580`); NFC desligado → abre as definições; telemóveis sem NFC instalam a app na mesma
- [x] Cartão lido que já está registado: mostra-o (saldo, «Abrir cartão») em vez de dar erro ao gravar
- [x] Uma leitura cancelada (câmara ou NFC) já não apanha o cartão seguinte
- Banda magnética: nenhum telemóvel a lê; usar um leitor USB-OTG ou Bluetooth em modo teclado (escreve no campo). Cartões de proximidade de 125 kHz também precisam de leitor externo
- O cartão tem de ser registado da mesma forma que é lido no pagamento (chip, banda e código impresso podem ter números diferentes). Um leitor NFC de secretária deve estar configurado para escrever o UID em hexadecimal (muitos escrevem em decimal por defeito)
- [ ] Verificar no restaurante: `VERIFICACAO_RESTAURANTE.md` C4 e C5 com os cartões do evento

## Instalador em Windows noutro idioma (26/11/2026)
- [x] Erro «Windows NT user or group 'NT AUTHORITY\SYSTEM' not found» num Windows em Português (a conta chama-se «AUTORIDADE NT\SISTEMA»): as permissões das cópias diárias procuram o login e o utilizador pelo SID S-1-5-18 e, se faltarem, criam-nos com o nome que o Windows dá à conta (instalador e configurador)
- [ ] Verificar no servidor do cliente (Windows em Português): voltar a correr o Setup novo em modo Servidor

## Servidor é também o primeiro posto (26/11/2026)
- [x] Setup do servidor: página «Posto deste computador» (marcada por omissão) com o número, o ecrã a abrir e as opções do modo Posto
- [x] Comando `posto-servidor --numero N [--agente]` da aplicação: cria «Posto N — Servidor» (ou reutiliza o posto com esse número, e reactiva-o), guarda-o em `postos.servidor`, regista na auditoria e gera a chave do agente — só com a ligação à base, sem rede nem palavra-passe; correr de novo não duplica
- [x] Atalhos, programa do posto e agente de impressão do servidor em `localhost` (HTTPS `https://localhost:8443` quando o servidor o tem): não dependem do IP
- [x] Configurações → Postos: etiqueta «Este servidor (localhost)»
- [ ] Verificar no restaurante: instalar o servidor com o Setup novo e abrir o atalho «LAMGest Restaurant» do servidor (posto 1, sem IP); imprimir um talão pelo agente do servidor

## Adiantamentos de clientes com Cartões Evento (26/11/2026)
- [x] Cartão Evento associado a um cliente (permissão nova `cartoes.cliente`, auditada): ao registar (ficha do cliente → «Cartão novo»), na ficha («Associar cartão», lendo o cartão pelo leitor, câmara ou NFC) ou no cartão («Associar a cliente» / «Mudar cliente» / «Retirar do cliente»); um cliente pode ter vários cartões
- [x] Conta de adiantamentos do cliente = soma dos movimentos dos cartões com o cliente do momento (cada movimento guarda o cliente); mudar o cliente de um cartão com saldo tira o saldo da conta do anterior e põe na do novo (o saldo do cartão não muda); migration `AdiantamentosClientes` só aditiva (colunas `ClienteId` no cartão e no movimento)
- [x] Recarga continua a entrar no caixa (método, Idempotency-Key, transacção); o recibo de 80 mm mostra o cliente. A recarga não é venda: a VD sai no consumo
- [x] POS: ao ler o cartão mostra o cliente e o saldo; o pedido sem cliente fica com o cliente do cartão (VD com nome/NUIT, pontos de fidelização)
- [x] Transferir saldo para outro cartão do mesmo cliente (cartão perdido): o cartão novo sem cliente e sem saldo passa a ser do cliente; o antigo fica bloqueado; nunca passa saldo entre clientes diferentes; Idempotency-Key
- [x] Ficha do cliente: secção «Adiantamentos» com os cartões e saldos, recarga, saldo por consumir, posição global (adiantamentos − dívida em facturas a crédito) e extrato por datas, imprimível (80 mm/A4/PDF)
- [x] Relatórios → Adiantamentos: por cliente (saldo inicial, recargas, consumos, outros, saldo final, último consumo), filtro de saldos parados (30/60/90 dias), ordenação, recargas por método e por operador, exportação; com um cliente escolhido mostra o extrato dele; documentos «Adiantamentos de clientes» e «Extrato de adiantamentos do cliente»
- [x] Descarga de todos os saldos deixa de fora os cartões de clientes (mostra quantos e quanto), salvo se marcar «Incluir os cartões de clientes»
- Fiscal: confirmar com o contabilista se querem documento de adiantamento (IVA no recebimento); hoje o IVA sai na VD do consumo
- [ ] Verificar no restaurante: `VERIFICACAO_RESTAURANTE.md` C6 (cliente com cartão: recarga, consumo, extrato, cartão perdido)

## Exportar listas e limpeza de dados técnicos (26/11/2026)
- [x] Botão «Exportar» (Excel, CSV, PDF A4 pela janela de impressão) com os filtros do ecrã e todas as páginas (até 20 000 linhas): produtos, categorias, artigos de stock, movimentos de stock, inventários, unidades, fichas técnicas, fornecedores, compras, clientes, Cartões Evento, documentos, despesas, sessões de caixa, dias, reservas, mesas, delivery, utilizadores, funcionários (documento de identificação só com `funcionarios.dados-pessoais`) e perfis com a matriz de permissões
- [x] Cada exportação fica na auditoria (`lista.exportar`: lista, formato, filtros, linhas); os dados vêm dos endpoints de cada lista, com as permissões de cada um
- [x] Configurações → Sistema → «Limpeza e espaço»: tamanho da base e do registo de transacções, tabelas que mais ocupam e, para cada limpeza, quanto apaga e liberta antes de confirmar
  - trabalhos de impressão dos postos já impressos há mais de N dias (mínimo 7)
  - ficheiros de log do servidor com mais de N dias (mínimo 7; o de hoje nunca)
  - cópias .bak antigas do script diário, ficando sempre as N mais recentes (mínimo 7)
  - reduzir o registo de transacções (.ldf) para 64 MB, só em modo de recuperação simples e com uma cópia bem feita nas últimas 24 h
- [x] Permissão de configurações; cada limpeza na auditoria (`sistema.limpeza`); excepção escrita na regra 8 do `CLAUDE.md`
- [ ] Verificar no restaurante: `VERIFICACAO_RESTAURANTE.md` F5 (exportar Produtos em PDF e Excel; limpar trabalhos de impressão antigos)
- Para depois: limpeza automática semanal com as mesmas regras; arquivo de anos antigos

## Relatórios em falta e pagamentos a fornecedores (27/11/2026)
- [x] Pagamentos a fornecedores: Compras → abrir a compra confirmada → «Pagamentos ao fornecedor» (valor até ao que falta pagar, método, referência, data ou «pago pela caixa» — sai da gaveta e abre-a); anular com motivo (volta ao caixa se a sessão estiver aberta); compra com pagamentos não se anula; Idempotency-Key; auditoria `compra.pagar` / `compra.anular-pagamento`; migration `PagamentosCompras` só aditiva (tabela nova)
- [x] Relatórios → «Contas a pagar»: dívida aos fornecedores por antiguidade (pelo vencimento), compras por pagar e pagamentos do período
- [x] Relatórios → «Cotações»: emitidas, convertidas (com a factura), em aberto, expiradas e anuladas; taxa de conversão e dias médios até converter
- [x] Relatórios → «Operação»: vendas por hora e dia da semana (mapa de calor), tempos da cozinha (por estação, por prato, itens mais lentos, limite de atraso escolhido), mesas (por zona e mesa: contas, pessoas, tempo médio, valor por pessoa), delivery e take away (por tipo e por estafeta, tempo até entregar) e reservas (compareceram, faltaram, canceladas, por dia da semana)
- [x] Relatórios → «Pontos»: ganhos, usados, ajustes e estornos do período; saldo de hoje por cliente
- [x] Documentos imprimíveis (talão, A4, PDF) e exportação Excel/CSV de todos; exportação das compras com vencimento, pago e em dívida
- [ ] Verificar no restaurante: `VERIFICACAO_RESTAURANTE.md` F6 (pagar uma compra e ver as contas a pagar; relatórios de operação com dados reais)

## Dia comercial para quem fecha de madrugada (27/11/2026)
- [x] Configurações → Geral → «O dia comercial termina às» (00:00 a 08:00 do dia seguinte; por omissão meia-noite, como antes)
- [x] Com 06:00, cada dia vai das 06:00 às 06:00 do dia seguinte em todos os relatórios por período, no gráfico por dia, no dia da semana (vendas por hora e reservas), no início (vendas de hoje e de ontem) e no período «Hoje» dos relatórios
- [x] Os documentos fiscais (VD, facturas, recibos) mantêm a data e hora reais; o fecho de caixa e o Fecho do Dia já contavam por caixa/dia de abertura e não mudam; Abrir Dia continua a propor a data do calendário
- [ ] Verificar no restaurante: com 06:00, uma venda depois da meia-noite aparece no relatório de Vendas do dia anterior

## Tabelas de preço: por zona e retalho no balcão (27/11/2026)
- [x] Produtos → «Tabelas de preço» (criar, editar, desactivar; não se desactiva a que está numa zona ou é o retalho); preço de cada produto por tabela na ficha do produto (vazio = preço normal; mudar exige `produtos.alterar-preco`, auditado)
- [x] Mesas → Gerir mesas e zonas: tabela de preço de cada zona; a mesa vende com a tabela da sua zona; ao transferir a mesa, os itens lançados mantêm o preço e os novos usam a zona de destino
- [x] Balcão: botão «Normal / Retalho» (Configurações → Documentos e POS escolhe a tabela do retalho; permissão nova `pos.tabela-precos`, dada ao Caixa): recalcula o carrinho no servidor, só sem pagamentos; histórico do pedido e auditoria
- [x] POS mostra nos botões o preço da tabela activa; conta, recibo, VD e visor usam o preço gravado em cada item
- [x] Exportar produtos com uma coluna por tabela; importar do Excel com as colunas «Preço <tabela> (MT)»; Relatórios → Vendas e documento: «Por tabela de preço»
- [x] Migration `TabelasPreco` só aditiva (tabelas novas e colunas opcionais na zona e no pedido)
- [ ] Verificar no restaurante: zona com tabela própria (preço diferente na mesa) e venda ao balcão em retalho

## Promoções por datas e horas (30/11/2026)
- [x] Produtos → «Promoções» (permissão nova `promocoes.gerir`): nome, tipo (preço especial, desconto %, desconto em valor, leve X pague Y), de um dia a outro, de uma hora a outra (pode passar da meia-noite: conta no dia em que começou), dias da semana, modos de venda (mesa, balcão, take away, delivery) e zonas; produtos e/ou categorias; activar e desactivar com auditoria
- [x] O servidor aplica a promoção ao lançar o item (fica gravada no item); vale o preço mais baixo, sem acumular; leve X pague Y conta as quantidades do mesmo produto no pedido; o desconto passa à VD e à factura
- [x] POS: etiqueta «Promo» e preço com promoção nos botões; no pedido, «Promo: nome (−valor)»
- [x] Relatórios → Vendas e documento: «Por promoção» (itens, quantidade, desconto, total)
- [x] Migration `Promocoes` só aditiva
- [ ] Verificar no restaurante: «happy hour» das 17:00 às 19:00 com desconto de 20% nas bebidas e um leve 3 pague 2

## Assiduidade por impressão digital (30/11/2026)
- [x] Leitores ZKTeco pelo protocolo ADMS («Cloud Server»/Push, `/iclock`, também em HTTP no modo «Só HTTPS»): o leitor liga-se, fica inactivo até ser activado em Funcionários → Assiduidade → Leitores; só contam as marcações de leitores activados
- [x] Importar o ficheiro exportado do leitor (CSV, TXT ou attlog.dat por USB); repetidas não entram
- [x] Por funcionário: número no leitor, tolerância de atraso e horário por dia da semana (turno da noite fica no dia em que começou)
- [x] Hoje (presentes, atrasados, em falta), folha de ponto por período (horas trabalhadas, atrasos, saídas antecipadas, extras, faltas) com exportação; marcação manual, anulação e justificação de ausências com motivo e auditoria
- [x] Permissões novas `assiduidade.ver` e `assiduidade.corrigir`; activar leitores exige `configuracoes.gerir`
- [x] Migration `Assiduidade` só aditiva
- [ ] Verificar no restaurante: no leitor, Menu → Comunicação → Cloud Server: endereço IP do servidor, porta 8080 (a do LAMGest em HTTP); activar o leitor e ver as marcações chegarem

## Leitores de impressão digital pela rede (30/11/2026)
- [x] Assiduidade → Leitores → «Adicionar leitor por IP»: nome, IP, porta (4370) e palavra-passe de comunicação (Comm Key, cifrada na base de dados com a protecção de dados do servidor); o servidor liga-se logo e guarda o n.º de série e o modelo (sem resposta: fica guardado com o erro)
- [x] Protocolo ZKTeco por TCP (ligar, autenticar, opções, tamanhos, hora, marcações em registos de 40/16/8 bytes, leitura por blocos); só lê: nunca apaga marcações nem utilizadores do leitor
- [x] Leitura automática a cada 2 minutos (`Assiduidade:MinutosLeitura`; `Assiduidade:LeituraAutomatica=false` desliga), só das marcações novas; um leitor desligado mostra o erro e não atrasa os outros
- [x] Botões «Ler agora», «Testar ligação» (modelo, série, registos e se o relógio está certo), «Acertar hora» (pela do servidor) e «Editar»; o modo ADMS continua para os leitores que enviam sozinhos
- [x] Testes contra um leitor ZKTeco simulado; migration `LeitoresRede` só aditiva
- [ ] Verificar no restaurante: leitor com IP fixo, «Adicionar leitor por IP», «Testar ligação» e ver as marcações chegarem sozinhas (modelos antigos só por UDP não são suportados)

## Talões de 80/58 mm sem cortes nas laterais (30/11/2026)
- [x] Impressão pelo navegador: o texto fica na parte que a térmica imprime (70 mm no rolo de 80, 46 mm no de 58), centrado; antes usava 76/54 mm e cortava dos dois lados
- [x] PDF e pré-visualização do servidor com a mesma margem (5 mm no 80, 6 mm no 58)
- [x] Impressão directa (Windows): drivers que indicam quase a largura do papel ficam limitados a 72/48 mm e centrados
- [x] Rótulo e valor que não cabem lado a lado: o valor passa para a linha de baixo; palavras muito compridas partem
- [ ] Verificar no restaurante com a térmica real (linha A3 de `VERIFICACAO_RESTAURANTE.md`)

## Mudar a unidade dos produtos e dos artigos quando se quiser (30/11/2026)
- [x] Produto e artigo de stock mudam de unidade a qualquer momento, com ou sem stock; o histórico nunca muda
- [x] Com movimentos: nasce um artigo novo na unidade nova com o mesmo código; o antigo fica inactivo com o código arquivado («A0003-UN») e os movimentos na unidade dele; o stock de cada armazém passa para o novo, convertido e com o mesmo valor (movimentos «Mudança de unidade»)
- [x] Conversão automática no mesmo tipo (kg ↔ g, l ↔ ml); entre tipos diferentes (un → kg) o ecrã pede «1 un equivale a … kg», só obrigatória quando há stock, movimentos ou fichas a converter
- [x] Fichas técnicas activas passam ao artigo novo numa versão nova, com as quantidades convertidas; acompanhamentos também; compras por confirmar e inventários abertos com o artigo impedem a mudança (mensagem clara)
- [x] Ficha do artigo mostra o artigo anterior e o seguinte; auditoria «artigo.mudar-unidade»
- [x] Cada linha vendida guarda a unidade da venda; o relatório de vendas separa o produto por unidade; vendas antigas preenchidas com a unidade actual (migration `MudancaUnidade` só aditiva)
- [x] «Unidade» é a unidade padrão: proposta nos produtos e nos artigos novos (os artigos começavam em kg), na importação sem coluna de unidade; assinalada em Stock → Unidades, não se desactiva nem muda de tipo; o arranque reactiva-a
- [ ] Verificar no restaurante: mudar a unidade de um produto com stock e ver o stock convertido e o histórico no artigo anterior

## QR codes do M-Pesa e do e-Mola e impressora/papel por documento (30/11/2026)
- [x] Configurações → Documentos e POS → «QR codes de pagamento»: carrega-se a foto ou a captura do QR do M-Pesa e do e-Mola; o navegador lê o QR (jsQR) e guarda só o conteúdo (máx. 300 caracteres), com uma legenda opcional (número, titular)
- [x] O QR é desenhado de novo a partir do conteúdo (nítido nas térmicas) no rodapé, antes da linha do provedor: «Pague por M-Pesa ou e-Mola», lado a lado em 80 mm e A4, um por baixo do outro em 58 mm; servidor, PDF, agente dos postos e impressão pelo navegador
- [x] Escolhe-se em que documentos saem: conta (ligado por omissão), venda a dinheiro e factura
- [x] Tabela «Cópias, impressora e papel por documento»: impressora «Automática» (a de caixa do terminal, como antes) ou uma escolhida, e papel «Da impressora», 80 mm, 58 mm ou A4; talões de pedido e de anulação continuam pela impressora do produto/categoria/estação
- [x] O servidor recusa A4 numa térmica (e 80 mm numa de 58 mm); se a impressora mudar depois, usa o papel dela. Conta, venda a dinheiro, documentos fiscais e fecho automático seguem a escolha; as janelas de impressão já vêm com a impressora e o papel escolhidos; a impressão pelo navegador usa o papel escolhido
- [x] Configurações só aditivas (chaves novas semeadas), alterações na auditoria «configuracoes.alterar»
- [ ] QR na impressora do PDA (app Android): não sai
- [ ] Verificar no restaurante: ler o QR impresso com a app M-Pesa e e-Mola num talão de 80 mm e de 58 mm

## Instalador: porta ocupada por outro programa (01/12/2026)
- [x] O instalador identifica o programa que está à escuta na porta HTTP/HTTPS (tabela TCP do Windows, IPv4 e IPv6) e recusa a porta se não for o próprio LAMGest, também numa actualização (antes, o Apache do XAMPP na 8443 passava sem aviso e o serviço deixava de arrancar)
- [x] A mensagem diz o nome do programa (ex.: «httpd») e sugere outra porta ou mudar a porta desse programa; testes do instalador (51) a passar

## Foto de fundo do ecrã de entrada (01/12/2026)
- [x] Configurações → Geral (Estabelecimento): «Foto de fundo do ecrã de entrada», com carregar, substituir e retirar (grava logo, como o logótipo); sem foto fica o fundo azul
- [x] A foto é guardada com até 1920 píxeis (`/api/imagens/carregar?uso=fundo`, só com a permissão das configurações); as imagens dos produtos continuam com 640
- [x] O ecrã de entrada lê `/api/entrada/aparencia` sem sessão; só a foto escolhida é servida sem sessão (`/api/entrada/fundo/{id}`), as outras imagens continuam a pedir sessão; véu escuro por cima para o quadro de entrada continuar legível
- [x] Configuração nova só aditiva (`estabelecimento.fundo-entrada`, semeada vazia); testes do servidor e do site; verificado no ambiente E2E

## Talões mais compactos: logótipo, dados para factura e QR (02/12/2026)
- [x] Logótipo nos talões de 58 e 80 mm mais pequeno: metade da largura, até 12 mm (58) e 15 mm (80) de altura (antes 75%, 18 e 23 mm); em A4 sem alteração
- [x] Conta: «Dados para factura» com a linha à frente da designação («Nome comercial: ____», mais uma linha para nomes compridos, «NUIT: ____»), em vez de linhas separadas por traços
- [x] Tamanho dos QR de pagamento nos talões escolhido em Configurações → Documentos e POS (18, 22, 26 ou 32 mm; por omissão 22, antes 32); em A4 sempre 35 mm
- [x] Igual na impressão directa, no PDF, na impressão pelo navegador e no PDA (campo com «____»); configuração nova só aditiva (`impressao.qr-tamanho`, semeada com 22)
- [ ] Confirmar no restaurante que os QR de 22 mm (ou 18 mm) se lêem bem com os telemóveis dos clientes

## Zonas por posto, vendas por posto/zona e caixa por posto (03/12/2026)
- [x] Mesas → Gerir → zona → «Postos»: a zona só aparece nos postos escolhidos (nenhum = todos); o POS e o mapa de mesas filtram pelo posto; o servidor recusa abrir conta numa mesa de zona de outro posto (sem posto indicado, ex.: tablets, não verifica)
- [x] O pedido grava a zona ao abrir e ao transferir (`Pedidos.ZonaId`, migration `ZonasPorPosto` só aditiva; pedidos antigos preenchidos com a zona actual da mesa)
- [x] Relatório de vendas (ecrã e PDF): quadros «Por posto» (terminal do caixa onde a conta foi paga) e «Por zona» («Sem mesa» para balcão, take away e delivery)
- [x] Documentos e POS → Fecho: «Mostrar as vendas por posto no fecho do dia» e «Mostrar as vendas por zona nos fechos» (dia e caixa), desligadas por omissão; ficam gravadas no resumo do fecho
- [x] Documentos e POS → «Um caixa por posto, partilhado pelos operadores»: o primeiro abre o caixa do posto, os outros recebem e fecham nele (pagamentos, cartões, despesas, compras, recibos); só se muda com todos os caixas fechados; desligado por omissão (como antes)
- [x] Testes: `PostosZonasCaixaTests` (3), fecho do dia com as opções, contagem do semeador (86); frontend `mesas.test.ts`
- [ ] Confirmar no restaurante: zonas por posto nos tablets (hoje vêem todas as zonas) e o caixa partilhado com vários operadores no mesmo posto

## Menus do restaurante: modelos, categorias e QR (07/12/2026)
- [x] Produtos → Menus: vários menus guardados (ex.: Jantar, Bar), cada um com modelo (Clássico, Escuro elegante, Com fotografias, Café, Ecrã/TV), tamanho (A4, A5, A3, ecrã 16:9), título, nota no fim e preços normais ou de uma tabela de preço
- [x] Árvore de categorias com caixas: marcar uma categoria marca as subcategorias (e as de cima); desmarcar tira as de baixo; dentro de cada categoria desmarca-se o produto que fica de fora; opção «Esconder os esgotados»; produtos inactivos nunca aparecem
- [x] Logotipo e nome do estabelecimento (Configurações → Geral) no cabeçalho; pré-visualização ao lado, gerada pelo servidor com os preços de agora, sem gravar (`/api/menus/pre-visualizar`)
- [x] Imprimir ou guardar em PDF em `/menu/imprimir/{id}` (com sessão, folha do tamanho escolhido); «Página pública» opcional (desligada por omissão): `/menu/{chave}` sem sessão para o QR das mesas (uma coluna no telemóvel) e `?tv=1` para um televisor (actualiza a cada minuto); QR no fim do menu e janela «QR» para imprimir; «Trocar endereço» invalida os QR antigos
- [x] Sem sessão só se serve o menu público e activo, o logotipo e as fotografias dos produtos desse menu; com sessão: ver com produtos.ver, gerir com produtos.gerir; auditoria `menu.*`; não se apagam (desactivam-se)
- [x] Migration `MenusRestaurante` só aditiva (tabelas Menus, MenusCategorias, MenusProdutosOcultos); testes `MenusTests` (2), `menus.test.ts`, `modelos.test.ts` e E2E `04-menus.spec.ts` (criar no ecrã, imprimir, abrir sem sessão)
- [ ] Confirmar no restaurante: impressão a cores (ligar «Gráficos de fundo»), leitura do QR pelos telemóveis na Wi-Fi do restaurante e o televisor do balcão

## Ficha do produto aberta ao criar e Caps Lock no teclado do ecrã (07/12/2026)
- [x] Produto novo: «Guardar» grava e a ficha fica aberta para o seguinte, com a categoria, o tipo, o imposto, a impressora, a unidade, o armazém e as opções; limpa o nome, a descrição, os códigos (sugere outro código interno), os preços, a imagem e o stock inicial; cursor no nome; a lista actualiza-se por trás e «Cancelar» passa a «Fechar». Editar um produto existente continua a fechar ao gravar. Sem mudança de aspecto da ficha
- [x] Teclado do ecrã: tecla «Caps» (Caps Lock, com luz) à esquerda da fila «a s d f…»: tudo em maiúsculas (também os acentos) até se desligar, de campo para campo; desliga-se ao fechar o teclado; a seta continua a ser só para a próxima letra e dois toques seguidos nela ligam o Caps Lock
- [x] Testes: `FormularioProduto.test.tsx`, `TecladoEcra.test.tsx`

## Mesas em série por zona (08/12/2026)
- [x] Mesas → Gerir → «Nova mesa» abre «Novas mesas» com «Várias mesas» (por omissão) e «Uma mesa» (a ficha de sempre): zona, prefixo do nome (ex.: V → V1, V2…; «Mesa » guarda o espaço), começar no número, quantidade (1 a 100) e lugares; pré-visualização com os nomes; os já existentes ficam riscados, bloqueiam a gravação e há o atalho «Começar no N»
- [x] Cada zona guarda o prefixo e o último número usados (`Zonas.PrefixoMesas`, `Zonas.UltimoNumeroMesa`); a sugestão é o maior entre o guardado e a maior mesa existente com o prefixo (contando as criadas à mão e as inactivas); na primeira vez deduz o prefixo das mesas da zona
- [x] Outra zona: cada zona com o seu prefixo; aviso se o prefixo já é usado noutra zona; sem prefixo = só números, seguindo a numeração geral do restaurante (os nomes das mesas são únicos em todas as zonas)
- [x] Servidor: `GET /api/mesas/serie/sugestao` e `POST /api/mesas/serie` (mesas.gerir), tudo ou nada numa transacção, 409 com os nomes repetidos; auditoria `mesa.criar` por mesa e `zona.mesas-serie`
- [x] Migration `MesasEmSerie` só aditiva (duas colunas em Zonas); testes `MesasSerieTests`, `MesasEmSerie.test.tsx` e E2E `05-mesas.spec.ts`

## Menus: mais modelos para imprimir, cor, letra maior e prato do dia (08/12/2026)
- [x] Seis modelos novos: Minimalista (branco, letras espaçadas, pouca tinta), Quadro de giz, Costa / tropical (faixa azul no topo e areia no fim), Rústico (kraft, pontilhado), Jornal (título de jornal, colunas com réguas, data) e Tríptico (folha deitada em três partes com capa à direita; imprime em A4/A5/A3 horizontal; no telemóvel fica uma lista normal)
- [x] Para todos os modelos: «Cor de destaque» (substitui a do modelo; «Cor do modelo» repõe), «Letra maior» (+20 %) e «Prato do dia» (caixa no topo, ou na capa do tríptico, com o preço da tabela do menu; some se o produto ficar inactivo ou esgotado com «Esconder os esgotados»)
- [x] Migration `MenusMaisModelos` só aditiva (Menus.CorDestaque, LetraGrande, PratoDoDiaId); testes `MenusTests` (3), `modelos.test.ts` e E2E `04-menus.spec.ts` (abre os seis modelos novos com o prato do dia)
- [ ] Confirmar no restaurante: impressão do tríptico (dobra) e da letra «Quadro de giz» na impressora

## Menus: vários pratos do dia (10/12/2026)
- [x] Na ficha do menu, «Pratos do dia (opcional)»: lista dos escolhidos (subir, descer, tirar) e «+ Acrescentar prato», até 6 por menu
- [x] No menu: com um prato a caixa fica como antes; com vários, o título passa a «Pratos do dia» e cada prato tem a sua linha (no topo, ou na capa do tríptico), pela ordem escolhida e com o preço da tabela do menu; os inactivos e (com «Esconder os esgotados») os esgotados ficam de fora
- [x] Migration `VariosPratosDoDia` só aditiva: tabela `MenusPratosDoDia` (menu, produto, ordem), com o prato do dia que cada menu já tinha copiado para lá; `Menus.PratoDoDiaId` fica com o primeiro e o pedido antigo (só `pratoDoDiaId`) continua a ser aceite
- [x] Testes: `MenusTests` (ordem, repetidos, limite, produto inexistente, pedido antigo, lista vazia, pré-visualização) e E2E `04-menus.spec.ts` (caixa com dois pratos no Clássico e no tríptico; subir, tirar e acrescentar na ficha)

## Bip da impressora ao imprimir um pedido (09/12/2026)
- [x] Configurações → Impressoras, nas de Cozinha, Bar e Outro centro em impressão directa (talão de 58/80 mm): «Bip ao imprimir um pedido», com «Tipo de bip» (Normal: Epson, Xprinter e compatíveis, `ESC B`; Campainha ligada na ficha da gaveta, `ESC p`; Star, `BEL`), «Número de bips» (1 a 9, 3 por omissão) e «Testar bip» (só o bip, sem papel, com o que está escolhido na ficha)
- [x] Apita nos talões de pedido novo, anulação e alteração; não nas reimpressões; só na primeira cópia; nunca em PDF nem nas impressoras de caixa/etiquetas. O comando segue junto com o corte do papel (servidor e agentes dos postos; agentes antigos ignoram-no até serem actualizados)
- [x] Servidor: `POST /api/configuracoes/impressoras/{id}/bip` (configurações); 422 fora de 1 a 9 ou impressora que não apita; auditoria com os campos do bip
- [x] Migration `BipImpressoraPedidos` só aditiva (Impressoras.BipPedido, TipoBip, VezesBip; desligado nas existentes); testes `ImpressoraComandosTests` (comandos de cada tipo; bip no pedido e não na reimpressão; testar bip; validações)
- [ ] Confirmar no restaurante: «Testar bip» na impressora da cozinha (se não apitar com «Normal», experimentar «Campainha na ficha da gaveta» ou o modelo da impressora)

## Acesso remoto pelo navegador: link do restaurante por túnel Cloudflare (09/12/2026)
- [x] Configurações → **Acesso remoto**: endereço do restaurante, token do túnel (cifrado, nunca devolvido), «Ligar» / «Guardar» / «Desligar acesso remoto», link com «Copiar», estado do túnel (a ligar, ligado, erro, falta o cloudflared, falta o token) e passo a passo da Cloudflare; o resto do ecrã sem mudanças
- [x] O serviço LAMGest corre o cloudflared da pasta da instalação, o do instalador oficial (Program Files) ou `AcessoRemoto:Cloudflared` com o token em variável de ambiente, volta a arrancá-lo se parar e pára-o ao desligar; nunca descarrega programas
- [x] Pedidos de fora (cabeçalho `Cf-Connecting-IP` ou o endereço do restaurante): recusados com o acesso desligado; endereço real para auditoria e limite de tentativas; contam como HTTPS (cookie só cifrado); recusados agentes, leitores de ponto, tablets, app de venda, entrada com código, visor, balança e Swagger; uma sessão aberta no restaurante não serve de fora e vice-versa
- [x] Permissão nova «Entrar pelo acesso remoto» (`acesso.remoto`): Administrador sim, Gerente e restantes não; a sessão remota perde as permissões de vender, cobrar, caixa, cozinha e Cartões Evento; sessão de 4 horas no máximo; auditoria `login` com «acesso remoto», `acesso-remoto.ligar/desligar/configurar`
- [x] No ecrã aberto pelo link, com o acesso desligado: «Acesso remoto desligado pelo restaurante» em vez de «Base de dados indisponível»
- [x] Testes `AcessoRemotoTests` (endereço, token, regras de fora, auditoria, túnel com programa simulado) e E2E `06-acesso-remoto.spec.ts`
- [x] Gerador de licenças: menu Acesso remoto → Conta Cloudflare (domínio, conta, token da API cifrado por DPAPI, porta; verificado na Cloudflare) e separador «Acesso remoto» por cliente: criar o túnel `lamgest-<NUIT>` + endereço no DNS pela API (repetível; nunca substitui DNS alheio), copiar a mensagem com o código `LAMGEST-REMOTO:`, abrir o link e apagar (com motivo); tabela `AcessosRemotos` (só acrescenta; o token não fica guardado) e histórico
- [x] LAMGest: campo «Código de acesso remoto» + «Usar código» (guarda endereço e token e liga); o formato do código é partilhado (`LAMGestRestaurant.Licenciamento/CodigoAcessoRemoto`)
- [x] Setup: `criar-setup.ps1` põe `publicar\cloudflared.exe` (descarregado à mão, só com assinatura válida da Cloudflare) na pasta `cloudflared` da instalação
- [x] Testes: gerador (API da Cloudflare simulada, conta, subdomínio, código, base) e backend (código aceite/recusado)
- [x] Descarregar o cloudflared para `publicar\cloudflared.exe` antes do próximo Setup
- [ ] Criar o domínio e o token da API na Cloudflare, configurar no gerador e experimentar num restaurante real

## Gorjetas nos pagamentos (10/12/2026)
- [x] Configurações → Modos de pagamento: «Aceitar gorjetas nos pagamentos» (`pagamentos.gorjetas`, desligado por omissão); desligadas, o servidor recusa qualquer gorjeta
- [x] POS, numerário com troco: «O troco de X MT é gorjeta?» com «Não», «Sim, todo» e «Só uma parte» (valor da gorjeta até ao troco, mostra «Devolver ao cliente»); sem resposta não confirma
- [x] POS, M-Pesa, cartão e transferência: campo «Gorjeta (MT, opcional)»; cobra-se a conta mais a gorjeta. Cartão Evento e Fatura a Crédito não aceitam gorjeta
- [x] A gorjeta não entra no total do pedido, no IVA nem nas facturas; conta no esperado do fecho de caixa (coluna «Gorjetas» quando há); visor do cliente desconta-a do troco; recibo e VD com a linha «Gorjeta»
- [x] Anular o pagamento anula a gorjeta; o estorno devolve a conta e a gorjeta; auditoria com a gorjeta
- [x] Relatório novo **Gorjetas** (ecrã e documento imprimível): total, por empregado (a entregar, com assinatura no documento), por método, por dia e gorjeta a gorjeta; empregado = garçom, responsável da conta ou quem recebeu
- [x] Revisão dos relatórios: gorjetas à parte em Vendas, Lista de vendas (coluna e total), Pagamentos (líquido inclui gorjetas), Anulações, Financeiro, fecho de caixa e fecho do dia («Gorjetas por empregado»)
- [x] Migration `GorjetasPagamentos` só aditiva (Pagamentos.Gorjeta, 0 nos existentes)
- [x] Testes `GorjetasTests`, `ModalPagamento.test.tsx` e E2E em `02-vendas.spec.ts`

## Consumo interno (10/12/2026)
- [x] POS, menu «⋯» do pedido → **Consumo interno**: Refeição do pessoal (funcionário obrigatório), Oferta a cliente (motivo obrigatório), Consumo da gerência, Degustação / prova e Outro (motivo); para quem e motivo opcionais nos restantes
- [x] O pedido fecha sem pagamento (estado «Consumo interno»): liberta a mesa, sai na cozinha como uma venda (ao balcão os talões saem ao fechar) e o stock sai pela ficha técnica (movimento «Saída (consumo interno)»); não entra nas vendas, no caixa, no IVA nem na facturação. Guarda o valor de venda e o custo do momento (ficha técnica pelo custo médio, ou custo de referência do produto)
- [x] Permissão nova «Fechar pedidos como consumo interno» (`pos.consumo-interno`): Administrador e Gerente; bloqueada no acesso remoto. Não se aplica a pedidos com pagamentos. Idempotency-Key obrigatório
- [x] Configurações → Geral: «Limite diário da refeição do pessoal por funcionário (MT)» (`consumo-interno.limite-funcionario-dia`, 0 = sem limite)
- [x] «Anular consumo interno» no próprio dia comercial: repõe o stock («Consumo interno anulado») e o pedido fica cancelado com o registo do consumo; auditoria `pedido.consumo-interno` e `pedido.anular-consumo-interno`
- [x] Relatório novo **Consumo interno** (ecrã, exportação e documento imprimível): valor de venda, custo, por tipo, por pessoa (com assinatura no documento), por produto, por dia, pedido a pedido e anulados
- [x] Fecho do dia com «Consumo interno (não é venda)» por tipo; Financeiro com o custo do consumo interno descontado do resultado estimado; Lista de vendas com o filtro «Consumo interno»
- [x] Migration `ConsumoInterno` só aditiva (colunas novas em Pedidos); testes `ConsumoInternoTests`, `ModalConsumoInterno.test.tsx` e E2E em `02-vendas.spec.ts`

## Registo dos tablets (10/12/2026)
- [x] Cada tablet/telemóvel com a app de venda fica registado no emparelhamento (tabela `Aparelhos`, migration `AparelhosTablets` só aditiva): nome escolhido no aparelho, modelo, versão da app e token próprio (guardado só em hash). A app envia o token em todos os pedidos (cabeçalho `X-LAMGest-Aparelho` e cookie `lamgest_aparelho` no WebView)
- [x] Configurações → Postos → «Tablets emparelhados»: estado (online/offline/bloqueado), último sinal, operador e IP, zonas; mudar o nome e as zonas, bloquear (com motivo), desbloquear, retirar da lista; «Bloquear todos» do posto; máximo de tablets activos por posto (0 = sem limite). Tudo auditado (`aparelho.*`, `posto.tablets-maximo`)
- [x] Aparelho bloqueado ou retirado: o servidor recusa todos os pedidos dele (403 `aparelho-bloqueado`, também com a sessão aberta); a app mostra o motivo. Os outros tablets e os postos (navegadores sem token) não são afectados
- [x] Zonas por tablet: o tablet só vê e abre contas nas mesas das suas zonas; sem zonas próprias, as zonas do posto a que está ligado (antes os tablets viam todas)
- [x] App de venda: nome do aparelho no emparelhamento, reaproveita o registo ao emparelhar de novo (aparelho bloqueado não se desbloqueia assim); tablets emparelhados com a app antiga pedem para emparelhar uma vez; a app antiga deixa de poder emparelhar (pede a actualização)
- [x] Testes `AparelhosTests`, `TabletsAparelhos.test.tsx` e E2E em `03-gestao.spec.ts`
- [ ] Testar a APK nova num tablet real: emparelhar, bloquear e desbloquear em Configurações → Postos, zonas do tablet
- [x] Máximo de tablets em cada posto: «Tablets emparelhados» tem uma linha por posto que aceita tablets (máximo, activos e «Bloquear todos»)

## Dia comercial nas vendas e contas sem pedido (10/12/2026)
- [x] Dia comercial com a hora de fim do dia (`geral.fim-dia-comercial`): «hoje» ao abrir o dia passa a ser o dia comercial (às 03:00 com o fim às 06:00 ainda é o dia anterior); o aviso de data do «Abrir Dia» conta o mesmo
- [x] Vendas só no dia em curso (`DiaVenda`): com o dia de operação aberto de outra data (ou, sem «Abrir Dia», o caixa do posto aberto noutro dia) o servidor recusa abrir contas, juntar produtos e aumentar quantidades; enviar o que já está na conta, retirar produtos e receber as contas abertas continuam (no caixa antigo, antes de o fechar). `GET api/caixa/dias/venda` e faixa vermelha no POS com a razão
- [x] «Fechar sem pedido» (menu ⋯ do pedido): conta sem nada enviado nem pago fica `Descartado` (não se apaga), sem motivo, permissão nem talão de anulação, fora das anulações e do relatório de delivery; a mesa fica livre. Com produtos enviados continua «Cancelar pedido»
- [x] Retirar o último produto por enviar descarta a conta e liberta a mesa; cancelar o último produto enviado (com motivo) cancela a conta (com anulação) e liberta a mesa
- [x] Enviar ao sair do pedido (Configurações → Documentos e POS → «Enviar automaticamente ao sair do pedido», ligado por omissão; desligado pergunta): trocar de mesa ou de venda, fechar o pedido no ecrã, mudar de menu e terminar sessão enviam o que está por enviar; se o envio falhar, fica no pedido (terminar sessão também)
- [x] Testes `ContaDiaVendaTests` e E2E em `02-vendas.spec.ts`

## Suspensão da licença pela internet e código do gerador (11/12/2026)
- [x] Estado do cliente assinado (`LAMGESTS1.`, `DadosEstadoCliente`: NUIT, suspenso, sequência sempre crescente) publicado pelo gerador num TXT `<hash do NUIT>._lamgest.<domínio>` da conta Cloudflare ao «Suspender»/«Reactivar» (e «Publicar de novo o estado do cliente»), com histórico
- [x] Licenças emitidas com a conta Cloudflare levam o domínio (`Verificacao`, omitido quando vazio: as outras licenças ficam iguais)
- [x] Sistema do cliente: `VerificacaoLicencaRemota` de hora a hora por DNS sobre HTTPS (Cloudflare/Google); estado «Suspensa» bloqueia como a expirada; guardado em `licenca.estado-remoto`; só aceita publicações assinadas, do NUIT e mais recentes; sem internet ou com o registo apagado mantém-se; auditoria `licenca.suspensa`/`licenca.reactivada`
- [x] Configurações → Licença: última verificação e «Verificar agora» (`POST api/licenca/verificar`)
- [x] Gerador abre só com o código de acesso (o do instalador, só PBKDF2 no programa; 5 tentativas); `--emitir` e `--criar-chaves` também o pedem
- [x] Testes `LicencaSuspensaoTests`, `FormatoEstadoClienteTests` e do gerador (`GeradorTests`)

## Planta da sala por zonas — fase 1 (11/12/2026)
- [x] Migration aditiva `PlantaSala`: zona com quadrícula (`PlantaColunas` 24 × `PlantaLinhas` 16 por omissão, `PlantaVersao`); mesa com posição (`PlantaX`/`PlantaY`, vazio = por desenhar), tamanho em casas (2 × 2) e `PlantaRedonda`
- [x] `PUT api/zonas/{id}/planta` (mesas.gerir): recusa mesas de outra zona, fora da quadrícula, sobrepostas (diz quais) ou com uma só coordenada; versão antiga → 409; só altera as mesas que mudaram; auditoria `zona.planta`; avisa os postos (`mesasAlteradas`). Mudar a mesa de zona tira-a da planta
- [x] Mesas → «Gerir mesas e zonas» → «Desenhar sala»: zona, tamanho da quadrícula, mesas «por desenhar» (tocar põe no primeiro lugar livre), arrastar ou setas para mover, largura/altura, redonda, «Retirar da planta», «Desfazer alterações»; sobreposições e mesas fora a vermelho bloqueiam a gravação
- [x] POS «Iniciar venda»: escolha «Lista | Planta» (só aparece com mesas desenhadas; a lista continua por omissão; a escolha fica no aparelho); na planta, as mesas mantêm as cores do estado, o total e o responsável; as não desenhadas aparecem por baixo
- [x] Testes `PlantaSalaTests` (xUnit) e `PlantaSala.test.tsx` (Vitest)

## Planta da sala — fase 2: elementos e foto de fundo (11/12/2026)
- [x] Migration aditiva `PlantaElementos`: tabela `ElementosPlanta` (parede, balcão, porta, janela, casa de banho, cozinha, planta/vaso, texto; posição e tamanho em casas, texto até 60) e `Zona.PlantaFundoUrl`
- [x] `PUT api/zonas/{id}/planta` também grava os elementos (substituem os anteriores; sem lista ficam os que estão) e o fundo (só imagens carregadas no sistema); recusa elementos fora da planta, por cima de mesas, «Texto» sem texto e mais de 300; `GET api/zonas/plantas` para o POS, Mesas, Reservas e editor
- [x] Foto de fundo: `POST api/imagens/carregar?uso=planta` com a permissão de gerir mesas (até 1920 píxeis)
- [x] Editor: «Acrescentar» cada elemento no primeiro lugar livre, arrastar/setas, largura, altura, texto, «Rodar 90°» (também nas mesas), «Apagar»; «Foto de fundo», «Trocar foto de fundo», «Retirar foto»; elementos por cima de mesas a vermelho bloqueiam
- [x] Planta (com fundo e elementos) também na página Mesas, com a mesma escolha «Lista | Planta»; tocar numa mesa abre-a no POS

## Planta da sala — fase 3: acções na planta (11/12/2026)
- [x] POS (planta): arrastar uma mesa ocupada (própria, ou de outros com pos.mesas-outros; com pos.transferir-mesa) para uma mesa livre transfere a conta; para uma ocupada, «Juntar contas», com confirmação e motivo opcional
- [x] `POST api/pedidos/{id}/juntar` (pos.transferir-mesa): versões lidas das duas contas (409); só contas de mesa abertas e sem pagamentos válidos; os produtos (também os cancelados), o desconto da conta e as pessoas passam para a conta de destino; a origem fica no estado novo `Junto` (não se apaga, não é venda nem anulação) e a mesa livre; histórico nas duas contas e auditoria `pedido.juntar`
- [x] Reservas: escolha «Lista | Planta»; a planta mostra as mesas reservadas à hora escolhida (cliente e hora) e as livres; tocar numa livre abre «Nova reserva» com a mesa e a hora
- [x] Testes `PlantaSalaTests` (elementos/fundo, juntar contas) e `PlantaSala.test.tsx` (editor de elementos, arrastar para juntar, planta das reservas)
- [ ] Verificação manual no browser e no tablet (arrastar com o dedo no editor e no POS)

## Zonas primeiro e apagar a planta (11/12/2026)
- [x] POS («Iniciar venda» e diálogo «Mesa»/«Transferir») e página Mesas (fora da gestão): com mais de uma zona, primeiro os cartões das zonas (mesas, livres, ocupadas, reservadas; em Mesas também o total em aberto); escolhida a zona, só as mesas dela, com «← Zonas» e as outras zonas para mudar com um toque; com uma só zona, as mesas aparecem logo
- [x] O POS lembra a zona entre vendas (voltar ao «Iniciar venda» continua na mesma zona); ao entrar de novo no POS começa nas zonas
- [x] «Desenhar sala» → «Apagar planta» (com confirmação): mesas todas por desenhar (não se apagam), sem elementos nem fundo, quadrícula 24 × 16; só fica apagada ao gravar («Desfazer alterações» antes); auditoria `zona.planta-apagada`
- [x] Testes Vitest (zonas primeiro, apagar planta), xUnit (auditoria da planta apagada) e E2E ajustados (`escolherMesaNaZona`)

## Tamanho do sistema 75% e 80% (11/12/2026)
- [x] Configurações → Postos → Ecrã: «Tamanho do sistema» também com 80% (bem mais pequeno) e 75% (muito mais pequeno), também em modo táctil; validado no servidor (`ServicoPostos.Escalas`)

## Apagar mesas e zonas, editar zona (11/12/2026)
- [x] «Gerir mesas e zonas»: botão «Apagar» na mesa (livre, indisponível ou inactiva, sem pedido em aberto nem reserva por cumprir) e «Editar» (nome e ordem) e «Apagar» na zona (só sem mesas), com confirmação
- [x] Nunca usada: sai da base (`mesa.apagar` / `zona.apagar`); já usada (pedidos, reservas, mesas antigas, promoções): fica retirada só para o histórico, não aparece em lado nenhum (`mesa.retirar` / `zona.retirar`); a zona sai também das zonas escolhidas nos aparelhos
- [x] Nome único só entre mesas e zonas não retiradas: o nome de uma apagada pode voltar a ser usado (migração aditiva `MesasZonasRetiradas`: colunas `Retirada` e índices filtrados)
- [x] Testes xUnit (`ApagarMesasZonasTests`) e Vitest (`GestaoMesas.test.tsx`)

## Inventário em branco (14/12/2026)
- [x] Stock → Inventários → Novo inventário: a lista abre vazia por omissão; «Trazer todos os artigos activos» abre a folha completa como antes (o inventário a zero continua com tudo)
- [x] Na folha aberta: «Acrescentar artigo» (nome ou código, quantidade contada, Enter acrescenta e volta à pesquisa), com o saldo do sistema desse momento; artigo repetido recusado (o cursor vai à linha dele); botão para retirar da lista, com confirmação; auditoria `inventario.acrescentar` / `inventario.retirar`
- [x] Ao confirmar, só os artigos da lista são acertados; lista vazia não se confirma
- [x] Testes xUnit (`Inventario_em_branco_so_acerta_os_artigos_acrescentados`) e Vitest (`Inventarios.test.tsx`); E2E da folha de contagem ajustado (marca «Trazer todos os artigos activos»)

## Limpeza das fotos sem uso (14/12/2026)
- [x] Configurações → Sistema → Limpeza e espaço → «Fotos que já não são usadas»: apaga as fotos guardadas na base há mais de N dias (mínimo 7, por omissão 30) que nenhum registo usa (produto, logótipo, fundo do ecrã de entrada, planta, menus…); mostra quantas e o espaço antes de confirmar; auditoria `sistema.limpeza`
- [x] O uso procura «/api/imagens/{id}» em todas as colunas de texto de todas as tabelas, excepto a das fotos e a auditoria; os dias de margem protegem uma foto acabada de carregar num formulário ainda por gravar
- [x] Testes xUnit (`Apaga_so_as_fotos_antigas_que_nada_usa`) e Vitest (`LimpezaSistema.test.tsx`)

## Categorias por posto (14/12/2026)
- [x] Ficha da categoria (Catálogo → Categorias): «Postos onde aparece no POS»; sem nenhum marcado aparece em todos (como antes); a lista mostra «Só em: …»; as subcategorias respeitam os postos da principal; auditoria `categoria.postos`
- [x] POS: categorias e produtos (grelha, pesquisa e leitor de códigos) filtrados pelo posto (`pos=true&terminalId`, ou o posto do tablet); a gestão continua a ver tudo
- [x] Servidor recusa (422) abrir um pedido ou acrescentar itens com produtos de categorias escondidas nesse posto; a conta que já os tem paga-se em qualquer posto
- [x] Migration aditiva `CategoriasPorPosto` (tabela `CategoriasPostos`); `GET /api/terminais` também com a permissão de gerir produtos
- [x] Testes xUnit (`Categoria_so_aparece_e_so_se_vende_nos_postos_escolhidos`) e Vitest (`Categorias.test.tsx`)

## POS abre com a grelha vazia (14/12/2026)
- [x] Ao abrir o POS nenhuma categoria está escolhida e a grelha fica vazia («Escolha uma categoria (ou pesquise) para ver os produtos.»); os produtos aparecem ao escolher uma categoria, «Todas» ou ao pesquisar; o leitor de códigos continua a funcionar
- [ ] E2E: `mostrarTodosProdutos` antes do primeiro produto em `02-vendas.spec.ts` (por correr)

## Tablets em vários postos e botão para baixar a app (14/12/2026)
- [x] Vários postos podem ligar tablets ao mesmo tempo, cada um com o seu código e QR (ligar um posto já não retira o outro); o tablet fica no posto cujo código leu e vê as zonas de mesas desse posto (ou as escolhidas no próprio tablet); códigos nunca repetidos entre postos
- [x] Migration `TabletsVariosPostos`: retira o índice único `UX_Terminais_LigacaoTablets` e cria `UX_Terminais_TabletsCodigoHash` (só índices, sem tocar em dados; aprovada pelo utilizador)
- [x] Configurações → Postos → «Instalar a app de venda»: botão «Baixar a app (APK)» (descarga directa de `/api/app-venda/LAMGest-Venda.apk`), além do QR
- [x] Testes xUnit (`Varios_postos_ligam_tablets_cada_um_com_codigo_de_emparelhamento_guardado_em_hash`) e Vitest (`InstalarAppVenda.test.tsx`)

## Sino de notificações (14/12/2026)
- [x] Os avisos que não impedem de trabalhar saem das faixas do topo para um sino na barra de cima (`SinoNotificacoes`): modo de testes, avisos do servidor (cópias de segurança, espaço, certificado/endereço) e licença a expirar; o número fica vermelho com um aviso crítico, amarelo sem ele, e o sino fica cinzento sem avisos; a lista abre ao carregar, com os mesmos links, e fecha ao carregar fora ou com Esc
- [x] Continuam em faixa só a falta de ligação ao servidor e a licença bloqueada ou em tolerância; quem vê cada aviso não muda
- [x] Teste Vitest (`SinoNotificacoes.test.tsx`); E2E `99-producao.spec.ts` abre o sino antes de procurar o aviso do modo de testes
- [ ] E2E por correr; ver no browser

## Margens da impressão e botão Retalho por configurar (14/12/2026)
- [x] Ficha da impressora (Configurações → Impressoras): «Margem esquerda (mm)» e «Margem direita (mm)», de 0 a 20 (juntas até 20), uma casa decimal; vazio = automática; não nas etiquetas; auditoria em `impressora.criar`/`impressora.editar`
- [x] As margens vão dentro do documento (`DocumentoImpressao.MargemEsquerdaMm/MargemDireitaMm`): aplicadas pelo servidor, pelo agente dos postos (depois de actualizado com o Setup) e no PDF; nos talões contam a partir da área que a impressora imprime, no A4 da borda da folha; nunca menos de 20 mm de texto
- [x] Página de teste («Testar») mostra as margens e as marcas «|< esquerda» / «direita >|»
- [x] Documentos e POS: margens da impressão pelo navegador (`impressao.navegador-margem-esquerda/direita`, nas configurações públicas)
- [x] Migration aditiva `MargensImpressora` (duas colunas `decimal(5,1)` em `Impressoras`)
- [x] POS: com a permissão de retalho mas sem tabela escolhida, o botão aparece no Balcão (cinzento) e ao carregar diz onde se configura
- [x] Testes xUnit (`MargensImpressaoTests`) e Vitest (`impressaoDocumento.test.ts`)
- [ ] Afinar numa impressora real (térmica e A4) e ver no browser

## Preço ao lançar e módulos na licença (14/12/2026)
- [x] Ficha do produto: «Ao lançar no POS» → «Preço da ficha» / «Pede o preço ao lançar» (`Produto.PedePreco`)
- [x] Permissão `pos.preco-livre` («Indicar o preço ao lançar produtos de preço livre»): Administrador e Gerente; nunca no acesso remoto
- [x] POS: janela «Preço de venda» com o preço da ficha/tabela como sugestão (e o total quando a quantidade não é 1); sem permissão, aviso; a linha não se junta a outra do mesmo produto
- [x] Servidor: só aceita o preço em produtos de preço livre e com a permissão (0,01 a 9 999 999,99); `PedidoItem.PrecoIndicado`; sem promoções; o retalho não lhe muda o preço; auditoria `pedido.preco-indicado` (produto, preço da ficha, preço usado)
- [x] Migration aditiva `PrecoLivre` (`Produtos.PedePreco`, `PedidoItens.PrecoIndicado`)
- [x] Licença: lista assinada `ModulosExcluidos` (Cartões Evento, Reservas, Delivery, Cozinha, Stock e Compras, Despesas, Funcionários e Assiduidade, Promoções, Lojas ligadas, Acesso remoto; a Facturação vem sempre, como o POS); sem lista = todos, com os mesmos bytes das licenças antigas
- [x] Sistema: as permissões dos módulos excluídos ficam desligadas para todos (também o Administrador) em cada pedido e no início de sessão; menus somem; Perfis mostra o módulo a cinzento «(não incluído na licença)»; Configurações → Licença lista os módulos; nada é apagado
- [x] Gerador: «Módulos incluídos» na ficha do cliente (todos marcados por omissão), guardados na base (coluna aditiva `Clientes.ModulosExcluidos`) e postos em todas as licenças emitidas para ele; mudança no histórico; `publicar/LAMGest-Licencas.exe` recompilado
- [x] Testes xUnit (`PrecoLivreModulosTests`), gerador (`CobrancaTests`) e Vitest (`DialogoPreco.test.tsx`)
- [x] Facturação sempre incluída (decisão do utilizador): o POS emite sempre facturas
- [ ] E2E por correr; ver no browser e emitir uma licença com módulos no gerador

## ESC/POS directo para impressoras «Generic / Text Only» (15/12/2026)
- [x] Ficha da impressora (talões de 58/80 mm em impressão directa): «Envio» → Pelo driver do Windows (padrão) / ESC/POS directo – imagem / ESC/POS directo – texto, e «Caracteres por linha» (24 a 64; vazio = 32 em 58 mm, 48 em 80 mm)
- [x] Imagem: o mesmo desenho do driver (acentos, logótipo com pontilhado, QR, margens) em `GS v 0`, em bandas de 240 linhas, enviado em bruto (RAW) ao spooler
- [x] Texto: a mesma disposição medida em caracteres fixos (fonte A, 1,5 mm), página de código PC850, negrito (`ESC E`), letra grande (`GS ! 0x11`), traços «-»; logótipo e QR como imagem; gaveta, bip e corte no mesmo trabalho
- [x] Servidor e agente dos postos (o documento leva `Envio`/`Colunas`); A4, PDF e etiquetas vão sempre pelo driver; página de teste mostra o envio
- [x] Migration aditiva `EnvioEscPos` (`Impressoras.Envio` = «Driver» nas existentes, `Impressoras.Colunas`); auditoria na criação/edição
- [x] Testes xUnit (`EnvioEscPosTests`), Vitest e traduções
- [ ] Experimentar numa impressora real com «Generic / Text Only» (imagem e texto)

## Instalador: causa e «Resolver e continuar» quando o serviço não responde (15/12/2026)
- [x] A mensagem diz a causa: sem ligação à base (com o SQL Server parado ou não), porta HTTP/HTTPS ocupada por outro programa (com o nome), serviço que parou, ou ainda a arrancar; junta o último erro do log escrito desde o arranque (ou manda ao Visualizador de Eventos se não houver log)
- [x] «Resolver e continuar»: arrancar o SQL Server local (arranque automático) e voltar a dar acesso; voltar a dar acesso à base; passar para a primeira porta livre (8090…/8453…) com serviço, configuração e firewall (fecha a regra da porta antiga; nunca mexe no outro programa); esperar mais. «Tentar de novo» sem correcção
- [x] Continua a partir de «A iniciar o serviço…», sem repetir os passos anteriores; o assistente fica com a porta nova e avisa os postos/tablets
- [x] Testes (`DiagnosticoArranqueTests`)
- [ ] Ver o ecrã numa falha real (SQL parado, porta ocupada)

## Tablets voltam sozinhos depois de um corte de energia (16/12/2026)
- [x] Causa: depois do corte o SQL Server recupera a base antes de aceitar ligações; `/api/saude` responde 503 e a app dizia «Não foi possível ligar ao servidor… Verifique a rede Wi-Fi» e não voltava a tentar
- [x] App de venda: com 503 diz que o servidor está ligado e a base de dados ainda não está pronta (e não vai pela VPN); sem servidor volta a tentar sozinha de 10 em 10 segundos (pára ao abrir «Ligação ao servidor»)
- [x] Setup: o serviço LAMGest depende do SQL Server local (arranca depois dele; sem dependência se o SQL Server for noutro computador) e o SQL Server fica em arranque automático
- [x] INSTALACAO_LAN.md: IP fixo fora da gama do DHCP, servidor por cabo ou Wi-Fi para todos os utilizadores, BIOS «Restore on AC power loss», UPS
- [x] Testes do instalador (`DiagnosticoArranqueTests`)
- [ ] Compilar a app (GitHub Actions, depois do push) e experimentar num corte real

## App de venda: ligação estável dos tablets (16/12/2026)
- [x] Com a venda aberta, o ecrã não se apaga e o Wi-Fi não adormece (WifiLock de baixa latência; largado quando a app sai da frente)
- [x] Servidor noutro IP: sem resposta no endereço guardado (e sem 503), a app procura-o nas redes /24 privadas do Wi-Fi do tablet e do endereço guardado, na mesma porta e esquema; só aceita o mesmo identificador de /api/loja e, em HTTPS, certificados da autoridade local da loja (o IP novo pode não constar do certificado); não envia o token na procura; guarda o endereço novo e avisa
- [x] Abre sozinha quando o tablet liga (BOOT_COMPLETED; Android 10+ precisa de «Mostrar sobre outras apps»)
- [x] Pede uma vez (por arranque da app, com «Não voltar a perguntar») a dispensa da optimização de bateria e «Mostrar sobre outras apps»
- [ ] Compilar a app (GitHub Actions, depois do push) e experimentar: mudar o IP do servidor, desligar e ligar o tablet, deixar o tablet parado

## Cópia antes de «Apagar dados de teste» sem permissão (16/12/2026)
- [x] Causa: a conta do serviço (login `lamgest_servico` ou conta virtual) só tinha `db_datareader`/`db_datawriter`; o `BACKUP DATABASE` do `ServicoProducao` falhava com «BACKUP DATABASE permission denied» e nada era apagado
- [x] Setup e configurador dão também `db_backupoperator` à conta do serviço (em cada instalação/actualização); servidores já instalados ficam certos ao correr o Setup novo
- [x] Neste servidor: `db_backupoperator` dado ao `lamgest_servico` e verificado com uma cópia COPY_ONLY para NUL em nome dele

## Relatórios de análise: comparação, engenharia do menu e custo teórico × real (16/12/2026)
- [x] Comparação: vendas, contas, valor médio, média por dia, descontos, receita sem IVA, custo, margem (variação em pontos), gorjetas e estornos contra o período anterior (mesmo número de dias) ou as mesmas datas do ano anterior; por categoria, tipo de venda, método de pagamento e os 30 produtos mais vendidos de cada período
- [x] Engenharia do menu: cada prato pago classificado dentro da sua categoria (popular = mix ≥ 70% da parte igual; margem alta = margem por unidade ≥ média da categoria) em Estrela, Cavalo de batalha, Quebra-cabeça e Cão, com o que fazer; pratos sem custo ficam fora e com aviso; filtros por categoria e classe
- [x] Custo teórico e real (relatórios de stock): por artigo, o que as fichas técnicas mandaram sair (vendas e consumo interno) contra o que saiu (perdas, acertos dos inventários e ajustes), em quantidade e valor, com o desvio e a percentagem da receita; aviso sem inventário no período; filtro por armazém
- [x] Documentos imprimíveis (talão e A4) dos três (a comparação em duas versões: período anterior e ano anterior), exportação CSV/Excel e traduções inglesas
- [x] Testes: backend (`RelatoriosAnaliseTests`), Vitest (`RelatoriosAnaliseVista.test.tsx`) e E2E (`03-gestao`)

## Separar a conta e dividir em partes iguais (16/12/2026)
- [x] «Separar a conta» (menu «⋯» da conta de mesa): escolhem-se os produtos e a quantidade (a linha toda ou só algumas unidades) e o destino
  - conta à parte, sem mesa (tipo Balcão, «Separada da mesa X (conta N)»), que abre logo o pagamento; depois de paga, o POS volta à mesa com o resto
  - outra mesa (permissão «Transferir pedidos entre mesas»): livre, abre-se lá uma conta nova; ocupada, os produtos entram na conta dela
- [x] Regras no servidor (`POST /api/pedidos/{id}/separar`, Idempotency-Key, RowVersion, transacção): produtos mantêm preço, promoção, acompanhamentos e estado na cozinha; totais recalculados nas duas contas; desconto da conta dividido na proporção do que sai; recusa separar tudo ou deixar a conta com menos do que já foi pago; histórico das duas contas e auditoria `pedido.separar`; o stock não muda (só sai no pagamento)
- [x] Cada mesa continua com uma só conta aberta (índice único sem alteração, sem migration)
- [x] «Dividir em partes iguais» no pagamento: número de partes (começa nas pessoas da mesa), valor de cada parte com os cêntimos que sobram na última, «Pagar uma parte»; o posto lembra quantas partes faltam
- [x] «Pedidos abertos» mostra de que mesa veio a conta à parte
- [x] Testes: backend (`SepararContaTests`), Vitest (`DialogoSepararConta`, `ModalPagamento`, `divisao`) e E2E (`02-vendas`)
- [x] App dos tablets: abre o mesmo POS do servidor, por isso tem as duas funções sem nova versão da app

## Testes E2E em dia e duas correcções encontradas por eles (17/12/2026)
- [x] POS: ao trocar de mesa com produtos por enviar, o produto tocado logo a seguir já não pode entrar na conta da mesa anterior (a actualização em tempo real do envio trazia-a de volta ao ecrã)
- [x] Ficha do produto: ao mudar a unidade de um produto com stock, o cursor vai para «1 un equivale a» (o campo do erro)
- [x] Testes E2E actualizados às mudanças de ecrã (grelha do POS com «Todas», textos repetidos no ecrã, artigo novo em «un», conversão de unidade, espera pelo estado da mesa); a suite completa passou duas vezes seguidas (40/40)

## Aviso do caixa antigo, fechar o dia em atraso e reabrir dia (17/12/2026)
- [x] Aviso do POS com caixa de outro dia: diz quem abriu o caixa, só fala de contas quando há contas abertas de dias anteriores e tem «Ir para o Caixa»
- [x] «Fechar o dia em atraso» (menu Caixa): caixa esquecido aberto desde um dia anterior, fora de qualquer dia de operação (aberto antes do «Abrir Dia» ou sem ele)
  - aviso no topo do Caixa com o posto, quem o abriu e desde quando; botão «Fechar o dia dd/mm» (permissão «Abrir e fechar o dia»)
  - contagem cega como no fecho normal; o caixa fecha e o servidor cria o dia dessa data já fechado (número FD, resumo), tudo numa transacção
  - outros caixas esquecidos da mesma data entram no mesmo dia (os ainda abertos fecham-se antes); se o dia dessa data já existe, fecha-se o caixa normalmente
  - registo «fechado em atraso» no dia, no resumo, no documento (com o período do caixa) e na auditoria (`caixa.dia-fechar-atraso`)
- [x] «Reabrir dia fechado por engano» (Configurações → Sistema): permissão nova `caixa.dia-reabrir`, por omissão só do Administrador (o Gerente não a recebe)
  - só o último dia fechado, sem nenhum dia aberto, com motivo obrigatório
  - o fecho anterior (número, resumo, quem fechou) fica guardado (`FechosDiaAnteriores`, só inserção) e na auditoria (`caixa.dia-reabrir`); o novo fecho tem número novo e diz que substitui o anterior
- [x] Migration `DiaFechadoEmAtrasoReaberto` só com acréscimos (colunas no dia e tabela nova)
- [x] Testes: backend (`DiaAtrasoReaberturaTests`, `ContaDiaVendaTests`), Vitest (`DiaOperacao.test.tsx`, `ReabrirDia.test.tsx`) e traduções inglesas

## Serviço arranca logo com o Windows (17/12/2026)
- [x] Setup e `scripts/instalar-servico.ps1`: serviço em «Automático» (sem o atraso de ~2 minutos do «Automático (atraso)»); a marca `DelayedAutostart` das instalações antigas é retirada
- [x] `scripts/instalar-servico.ps1`: com o SQL Server neste computador, o serviço depende dele (arranca depois da base; antes arrancava sem base de dados) e o SQL Server fica em arranque automático, como no Setup
- [x] `scripts/verificar-instalacao.ps1` avisa quando o serviço ainda está com atraso
- [x] Teste no CI: o número de posto ao acaso volta a tentar se outro teste já o usou (`CaixaTests`)

## Apagar categorias e subcategorias (17/12/2026)
- [x] Produtos → Categorias: botão «Apagar» em cada categoria e subcategoria (permissão «Gerir produtos»)
  - com subcategorias: apagam-se primeiro; numa promoção: retira-se da promoção primeiro (a mensagem diz qual)
  - com produtos (activos e inactivos): escolhe-se a categoria para onde passam; os artigos de stock passam também (ou ficam sem categoria)
  - sai dos menus e dos postos; as vendas já feitas não mudam (guardam o produto, não a categoria); numa transacção, com auditoria (`categoria.apagar`)
- [x] Testes: backend (`CategoriasApagarTests`), Vitest (`Categorias.test.tsx`) e traduções inglesas

## Acompanhamentos por categoria e subcategoria (17/12/2026)
- [x] Produtos → Acompanhamentos: no grupo, «Categorias que pedem estes acompanhamentos» (categoria principal inclui as subcategorias) e «Excepto estes pratos»; os pratos escolhidos um a um continuam e somam-se
- [x] Regra no servidor (diálogo do POS, «tem acompanhamentos» e validação ao lançar): pratos do grupo, ou categoria do prato (ou a principal dela) nas categorias do grupo e o prato fora das excepções; pratos criados depois na categoria pedem logo
- [x] Cartão do grupo: «Categorias: X (n pratos) · Pratos: … · Excepto: …»; um prato não pode estar nos pratos e nas excepções; auditoria com as categorias e excepções
- [x] Apagar uma categoria tira-a dos grupos de acompanhamentos
- [x] Migration `AcompanhamentosPorCategoria` só com acréscimos (tabelas `CategoriasGruposAcompanhamentos` e `ExcepcoesGruposAcompanhamentos`)
- [x] Testes: backend (`AcompanhamentosCategoriaTests`), Vitest (`Acompanhamentos.test.tsx`) e traduções inglesas

## Menus em PDF no papel escolhido (17/12/2026)
- [x] Página de impressão do menu: «Papel» (A3, A4, A5; e Ecrã nos menus de ecrã) muda só a folha, sem alterar o menu gravado
- [x] «Descarregar PDF»: o servidor gera o PDF com o Microsoft Edge sem janela (`NavegadorPdfEdge`), sem depender da impressora predefinida do Windows (que gravava em OXPS); cores, fotografias e texto seleccionável
- [x] O navegador do servidor abre a página de impressão com uma ficha de 2 minutos que só serve para esse menu (`/api/menus/{id}/gerado-pdf`), com as fotografias dentro do menu
- [x] «Imprimir» continua, já com o papel escolhido; as cores de fundo saem sem ligar «Gráficos de fundo»
- [x] Sem Edge ou se falhar: aviso na barra a explicar a alternativa («Guardar como PDF» na impressora)
- [x] Verificado com o servidor E2E: PDF A5 e A3 com o tamanho certo, fundo escuro e texto
- [ ] Verificar no servidor instalado (o serviço corre com a conta «NT SERVICE\LAMGestRestaurant»)
- [x] Testes: backend (`MenusPdfTests`) e Vitest (`PaginaMenu.test.tsx`)

## Menus em páginas e 6 modelos novos (17/12/2026)
- [x] Menu impresso (impressão, PDF e pré-visualização) montado em páginas com o tamanho exacto da folha (`paginacao.ts`): cabeçalho em todas as páginas (completo na primeira, compacto nas outras), «Página 1 de 2», rodapé e QR no fim da última
- [x] Colunas cheias de cima a baixo; categoria comprida continua na coluna ou página seguinte com «(cont.)»; título nunca fica sozinho no fim da coluna (vai com 2 produtos); última página equilibrada (um resto pequeno fica numa coluna)
- [x] Categoria principal uma vez como título e as subcategorias como subtítulos (em vez de «Pratos · Grelhados»)
- [x] Alinhamento: preços à direita com algarismos da mesma largura e separador de milhares («1 250,00»), nome comprido quebra sem empurrar o preço, descrições por baixo do nome, espaços iguais; cartões das fotografias com a mesma altura
- [x] «Ajustar à página» (migration `MenusAjustarPagina`, só acréscimo): encolhe a letra até 80 % para poupar uma página, ou aumenta até 160 % quando sobra espaço
- [x] Modelos novos: Barra lateral, Lista de preços, Fotos em lista, Gourmet, Capulana, Bistrô em caixas
- [x] Telemóvel e televisor continuam numa página contínua, com os mesmos títulos e alinhamentos
- [x] Verificado com o servidor E2E: 40 produtos em 5 categorias e 8 subcategorias, A4, A5 e A3, PDF com o mesmo número de páginas que o ecrã
- [x] Testes: `paginacao.test.ts`, `MenusModelosTests`

## Serviço arranca sem esperar pelo SQL Server (18/12/2026)
- [x] Diagnóstico: depois de reiniciar o servidor o SQL Server levou ~3 minutos a aceitar ligações; o serviço esperava por ele antes de avisar o Windows, que o parou ao fim de 30 segundos («tempo limite de 30000 ms», eventos 7009/7000) e não o voltou a arrancar (a recuperação automática só vale para quedas depois do arranque)
- [x] Como serviço do Windows, a API arranca logo e prepara a base em segundo plano (`PreparacaoBaseDados`), com nova tentativa de 10 em 10 segundos até o SQL Server responder; na consola e nos testes continua antes do arranque
- [x] Testes: `ArranqueSemBaseDadosTests` (arranque em menos de 10 s com o SQL Server sem responder; sem a correcção levava 23 s)

## Nome do cliente ao abrir a mesa e relatório de descontos (18/12/2026)
- [x] Configurações → Documentos e POS → «Nome do cliente ao abrir a mesa»: Não pedir / Pedir (pode ficar em branco) / Obrigatório (`pos.nome-cliente-mesa`, validada no servidor)
- [x] Ao abrir uma mesa no POS aparece o campo «Nome do cliente», com o nome da reserva da mesa (4 horas antes ou depois) já escrito; obrigatório: o servidor recusa abrir sem nome (salvo com cliente associado)
- [x] O nome fica no pedido (mesmo campo do nome de Take Away/Delivery, sem coluna nova) e sai no cabeçalho do POS («Mesa 4 · Sr. João»), nos cartões das mesas (página Mesas e escolha de mesa no POS), nos talões da cozinha/bar e na conta; procura-se na lista de pedidos
- [x] Menu ⋯ do pedido → «Escrever/Corrigir o nome do cliente» (`POST /api/pedidos/{id}/nome-cliente`, com versão e histórico)
- [x] Relatórios → Descontos: descontos dados no POS nos pedidos pagos (pela data do fecho), por quem os deu e pedido a pedido (antes, desconto, %, total, cliente, mesa), com o das promoções à parte; documento para imprimir e exportação
- [x] Correcção: comentário do pedido ou do produto com mais de 30 caracteres dava erro ao gravar (o histórico só levava 30); passa a ficar nos detalhes do histórico
- [x] Testes: `NomeClienteMesaTests`, `DialogoNomeCliente.test.tsx`; traduções inglesas

## Fechar o sistema termina a sessão (18/12/2026)
- [x] Ao voltar a abrir o sistema pede-se sempre a entrada, mesmo que o navegador tenha guardado o cookie (visor do cliente ou outro separador aberto, navegador em segundo plano, «Continuar onde parei»): a janela nova termina a sessão antiga no servidor (`utils/janelaSistema.ts`, `SessaoContext`)
- [x] Recarregar (F5) e abrir uma segunda janela com o sistema ainda aberto mantêm a sessão
- [x] Testes: `SessaoContext.test.tsx` e E2E em `01-entrada.spec.ts`
- [x] Correcção: ao começar um Take Away ou Delivery com outro pedido aberto, a actualização em tempo real podia trazer o pedido anterior de volta ao ecrã (e os produtos seguintes iam para ele)

## Instalar um posto com o servidor «Só HTTPS» (18/12/2026)
- [x] Correcção: com «Só HTTPS» no servidor, o instalador do posto e o configurador perguntavam pelo posto em HTTP, eram reencaminhados para HTTPS e falhavam («The SSL connection could not be established»), porque o computador ainda não confia na autoridade local do servidor. Agora lêem primeiro a autoridade local e perguntam já em HTTPS, a confiar só nela
- [x] Certificado que não serve para o endereço (ou porta fechada) num servidor «Só HTTPS»: pára com a explicação do que fazer, em vez de dizer que o posto fica em HTTP; a opção «Ligação cifrada (HTTPS)» não se pode desligar nesse caso
- [x] Testes: `PostoSoHttpsTests` (instalador e configurador, com `ServidorCifradoFalso`) e `ServidorTests` com a API verdadeira em «Só HTTPS»

## Várias contas por mesa e «Mover» (19/12/2026)
- [x] Separar a conta deixa a conta nova na mesma mesa, com nome opcional (`Pedido.ContaMesa`: 0 = a conta da mesa, 1, 2… = separadas; migration `ContasPorMesa`, só acréscimo e índice único por mesa e conta); a mesa só fica livre sem nenhuma conta aberta. Antes ficava fora da mesa, como Balcão (as que já estavam abertas continuam assim até serem pagas)
- [x] «Mover» em cada produto da conta, com a quantidade e o destino: conta nova na mesa, outra conta da mesa, ou outra mesa, livre ou com consumo (entra numa conta dela à escolha, ou numa separada nova); mostra o total da conta de destino antes e depois. Com o último produto, passa a conta inteira
- [x] «Transferir» aceita mesas com consumo (juntar a uma conta dela ou manter separada) e, com várias contas, passa só esta ou a mesa inteira (`POST /api/pedidos/mover-mesa`, tudo ou nada, com as versões de todas as contas); o mesmo ao arrastar mesas na planta
- [x] Juntar contas da mesma mesa não exige «Transferir pedidos entre mesas»; mudar de mesa exige. Contas com pagamentos não se juntam
- [x] As contas da mesa aparecem no topo do pedido (tocar muda de conta); cartões das mesas com «2 contas» e o total
- [x] Impressão: «Separar e imprimir», cada conta separada com a mesa e o nome, e «Imprimir todas as contas» no menu ⋯
- [x] Cozinha: talão «MUDOU DE MESA» (já pedido, não repetir) com os produtos enviados e ainda por entregar que mudam de mesa
- [x] Testes: `ContasMesaTests`, `SepararContaTests`, `DialogoSepararConta.test.tsx`, `PlantaSala.test.tsx` e E2E em `02-vendas.spec.ts`; traduções inglesas

## Melhorias: devoluções, stock das facturas, cópias e estrutura (19/12/2026)
- [x] Estorno parcial: «Estornar pedido» → «Só alguns produtos», com quantidades e «Repor o stock». Os produtos passam para um pedido novo já estornado (`Pedido.PedidoOrigemId`, `PedidoItem.ItemOrigemId`), por isso os relatórios contam o resto como venda sem regras à parte. Emite a nota de crédito (é ela que dá o valor, com a parte do desconto), tira o dinheiro do caixa aberto e acerta os pontos. Não se aplica a Fatura a Crédito nem a pedidos sem venda a dinheiro
- [x] O método de reembolso Cartão Evento credita o cartão que pagou; com o dinheiro, o valor não pode passar o que há na gaveta
- [x] Facturas fora do POS: «Dar baixa do stock» ao emitir a factura ou converter a cotação (ligado quando há produtos do catálogo; na API é preciso pedir) e «Repor o stock» na nota de crédito dessas facturas. Sem stock suficiente, a factura não é emitida
- [x] Migration `EstornoParcialStockFacturas` (só acréscimo)
- [x] Cópias de segurança: aviso quando não há segunda cópia ou está no mesmo disco; teste de restauro automático de 30 em 30 dias, com aviso se falhar (`docs/BACKUP.md`). O Setup passa a dar à conta SYSTEM `db_owner` só na base do LAMGest (sem isso conseguia restaurar, mas não ler nem eliminar a base temporária); até o Setup novo correr no servidor, o teste não se faz
- [x] Página do POS dividida sem mudar o aspecto: `BarraVenda`, `GrelhaProdutos`, `DialogosPedido`, `EscolhaProdutos` e `useImpressaoPos` (888 → 564 linhas)
- [x] Traduções inglesas por módulo em `src/i18n/en/` (`comum.json`, `servidor.json` e um por módulo), com teste contra textos repetidos
- [x] Testes: `DevolucaoParcialTests`, `EstadoSistemaTests`, `DialogoEstorno.test.tsx` e E2E «estorno parcial» em `02-vendas.spec.ts`
- [ ] Dividir outros ficheiros grandes quando se mexer neles: `Assistente.cs` (instalador), `DiaOperacao.tsx`, `PaginaCartoes.tsx`
- [ ] Instalador nas «Releases» do GitHub em vez do histórico do repositório (precisa das credenciais do utilizador)

## Marcações para salão ou spa, fase 1 (19/12/2026)
- [x] Zonas com tipo: Restaurante (como sempre) ou Salão ou spa; as mesas da zona de salão são os lugares da agenda, não se reservam como mesas, e o menu «Marcações» só aparece quando há uma zona dessas
- [x] Serviços da agenda = produtos com duração e, se for preciso, só em certos lugares; profissionais com os serviços que fazem, horário da semana, pausa, e folgas, férias e ausências
- [x] Agenda por dia (uma coluna por profissional), semana e lista (com exportação); tocar numa hora livre começa a marcação
- [x] Marcação com vários serviços seguidos, cada um com o profissional escolhido ou com quem estiver livre (primeiro quem já está com o cliente, depois quem tem menos trabalho nesse dia); horas livres à vista; o mesmo profissional e o mesmo lugar nunca se sobrepõem, mesmo com dois postos a marcar ao mesmo tempo; fora do horário só com confirmação
- [x] Confirmar, «Chegou: abrir conta» (conta no POS com o cliente e os serviços, uma só mesmo que se repita), «Só chegou», remarcar, cancelar com motivo e «Faltou» (só depois da hora); tudo na auditoria. Conta paga = marcação concluída
- [x] Ficha do cliente: histórico de marcações e notas de saúde (permissão `clientes.notas-saude`, por omissão só o Administrador; o conteúdo não vai para a auditoria). Permissões novas `marcacoes.gerir` (Gerente e Caixa) e `marcacoes.preparar` (Gerente), no módulo «Reservas» da licença
- [x] Relatórios → Operação → Marcações: comparência, faltas e canceladas, receita e ocupação por profissional, por serviço, por cliente, marcação a marcação, e clientes que não voltam há 30 a 365 dias; documento para imprimir e exportação
- [x] Migration `AgendaMarcacoes` (só acréscimo); a limpeza dos dados de teste apaga as marcações e mantém serviços e profissionais
- [x] Testes: `MarcacoesTests`, `marcacoes.test.tsx` e E2E `07-marcacoes.spec.ts`; traduções inglesas
- [ ] Fase 2 (por decidir): sinal na marcação, comissões dos profissionais, pacotes pré-pagos e lembretes por SMS ou WhatsApp

## Botões − e + nos produtos já enviados (19/12/2026)
- [x] O «+» fica no produto mesmo depois de enviado: acrescenta uma unidade por enviar, com os mesmos acompanhamentos e comentário (ao preço actual), e «Enviar» leva só a diferença (`POST /api/pedidos/{id}/itens/{itemId}/mais`)
- [x] O «−» tira primeiro o que está por enviar; com tudo enviado, abre a anulação com a quantidade e o motivo (motivos prontos a tocar), com a permissão «Cancelar itens já enviados» (`POST /api/pedidos/{id}/itens/anular`, tudo ou nada). A parte anulada fica numa linha cancelada, com auditoria, e a cozinha/bar recebe a anulação só dessa quantidade; nunca abaixo do que já foi pago
- [x] No ecrã do pedido, as linhas iguais juntam-se numa só, com a quantidade em cada estado («2 · Pendente», «1 · Por enviar»); no servidor e nos talões continuam por envio
- [x] Testes: `DocumentosImpressaoTests`, `AcompanhamentosTests`, `maisMenos.test.tsx` e E2E em `02-vendas.spec.ts`; traduções inglesas

## Conta com produtos iguais juntos, utilizadores por posto e código directo (19/12/2026)
- [x] Conta, recibo e venda a dinheiro impressos: o mesmo produto pedido em vários envios sai numa só linha (mesmo preço, promoção e acompanhamentos). É só na apresentação: as linhas guardadas da VD continuam uma por item, porque a devolução parcial depende delas
- [x] Utilizadores por posto (`UtilizadoresPostos`; sem nenhum = todos): escolhem-se na ficha do utilizador ou em Configurações → Postos → Utilizadores. O ecrã de entrada mostra só os do posto; num tablet manda o posto do aparelho. O servidor recusa a entrada noutro posto (código ou palavra-passe), com auditoria; quem gere o sistema entra em qualquer posto
- [x] Ecrã táctil: o código é verificado ao último algarismo, sem carregar em «Entrar»; errado, mostra o erro e limpa. O tamanho do código fica guardado (`PinTamanho`); nos códigos antigos aprende-se na primeira entrada (até lá, verifica 0,9 s depois da última tecla)
- [x] Migração `UtilizadoresPostos` (só acrescenta uma tabela e uma coluna)
- [x] Testes: `UtilizadoresPostosTests`, `DevolucaoParcialTests`, `Login.test.tsx` e E2E em `01-entrada.spec.ts`; traduções inglesas

## Rede dos tablets: postos por cabo, tablets por Wi-Fi (21/12/2026)
- [x] Configurações → Postos → «Rede dos tablets»: com o servidor em mais do que uma rede, escolhe-se a dos tablets (configuração `tablets.rede`, em CIDR; vazio = automática, como antes). O quadro só aparece com duas ou mais redes, ou com uma já escolhida
- [x] Com uma rede escolhida, o QR do posto e o da instalação da app usam só o endereço dessa rede, e o emparelhamento exige que o tablet esteja nela, mesmo que o posto esteja noutra. Aviso se o servidor não estiver ligado a essa rede
- [x] Sem migração (é uma configuração) e sem mudar a app dos tablets
- [x] Testes: `PostosTests`, `RedeTablets.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas; `docs/INSTALACAO_LAN.md`
- [x] Revisão depois de falhar num cliente: em **Automática** o tablet no Wi-Fi era recusado com o posto no cabo (agora serve qualquer rede do servidor); com várias redes, o código do posto avisa e mostra o nome de cada rede; Wi-Fi atrás de outro router com o servidor só no cabo («Outra rede, atrás de um router», configuração `tablets.rede-por-router`), com a firewall do Setup aberta às redes privadas; mensagens de recusa com o IP do tablet; redes e gateways no `verificar-instalacao.ps1`
- [ ] Experimentar no restaurante com as duas redes e um tablet real

## Reforço do acesso remoto (21/12/2026)
- [x] Código do telemóvel (TOTP, apps de autenticação) ao entrar de fora: activa-se só dentro do restaurante, com QR code e 8 códigos de reserva; segredo cifrado, cada código serve uma vez, códigos errados contam para o bloqueio da conta. O administrador pode retirá-lo (telemóvel perdido)
- [x] Opção «Exigir o código do telemóvel» (`acesso-remoto.exigir-codigo`): ligada em configurações novas; onde o link já existia fica desligada até a ligarem
- [x] «Só consulta» por utilizador: de fora só ficam as permissões de ver (`Permissoes.DeConsulta`) e o servidor recusa as gravações
- [x] Aviso no sino da primeira entrada em cada aparelho; «Conheço» e «Não reconheço» (termina as sessões) em Configurações → Acesso remoto
- [x] Migração `ReforcoAcessoRemoto` (só acrescenta as tabelas `UtilizadoresRemotos` e `AparelhosRemotos`)
- [x] Testes: `ReforcoAcessoRemotoTests`, `Login.test.tsx` e E2E `06-acesso-remoto.spec.ts`; traduções inglesas; `docs/ACESSO_EXTERNO.md`
- [ ] Experimentar com uma app de autenticação e o link reais

## Fecho do dia nunca com mesas abertas (21/12/2026)
- [x] «Fechar Dia» e o fecho em atraso são sempre recusados com mesas abertas, e a janela lista as contas a receber (antes dos caixas por fechar). No fecho em atraso só contam as mesas abertas até esse dia
- [x] A opção «Permitir fechar o dia com contas abertas» passou a valer só para pedidos sem mesa (take away, entregas); mesma chave, sem migração
- [x] Com «Exigir "Abrir Dia"» ligado, sem dia aberto (por abrir ou já fechado) não se abrem mesas nem outros pedidos, nem se juntam produtos (`DiaVenda`); receber contas não muda. O POS mostra a razão e actualiza-se de minuto a minuto
- [x] Testes: `DiaOperacaoTests`, `DiaAtrasoReaberturaTests` e E2E em `03-gestao.spec.ts`; traduções inglesas

## Fechar os caixas abertos dentro de «Fechar Dia» (22/12/2026)
- [x] Sem mesas por receber, a janela «Fechar Dia» lista os caixas ainda abertos e cada um conta-se e fecha-se ali («Fechar este caixa»), com a contagem cega e a impressão do fecho normal; só depois se fecha o dia. Nenhum caixa fecha sem contagem
- [x] Com mesas por receber (ou pedidos sem mesa, se a opção os impedir de transitar) nem os caixas nem o dia se fecham nessa janela. Actualiza-se de 15 em 15 segundos e o servidor volta a verificar ao confirmar
- [x] Mesmas permissões do fecho de caixa: sem elas, a janela diz quem o deve fechar. Sem migração
- [x] Testes: `DiaOperacaoTests`, `DiaOperacao.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas

## Recuperar o administrador com o código de instalação (22/12/2026)
- [x] «Recuperar administrador» no ecrã de entrada, só no computador do servidor: código de instalação, escolher o administrador e definir a palavra-passe nova. Desbloqueia e reactiva a conta; as sessões abertas desse utilizador terminam em 1 minuto
- [x] Recusado nos outros postos, nos tablets, pelo link externo e por qualquer intermediário (proxy), mesmo com o código certo
- [x] 5 códigos errados bloqueiam a recuperação 15 minutos (contados pela auditoria: reiniciar o serviço não os apaga); tudo fica na auditoria
- [x] Aviso no sino dos administradores durante 15 dias. Sem migração; o código não está no repositório (só a derivação, igual à do Setup)
- [x] Testes: `RecuperacaoAdministradorTests`, `Login.test.tsx` e E2E em `01-entrada.spec.ts` (com um código próprio dos testes); traduções inglesas

## Inventário com título obrigatório e valorização (23/12/2026)
- [x] Título obrigatório ao abrir (também no servidor), corrigível enquanto está aberto; os abertos antes da actualização têm de o receber antes de confirmar. Aparece na lista, no inventário, na folha de contagem, no documento e na exportação
- [x] Cada artigo valorizado ao custo médio: custo unitário, valor e valor da diferença, com totais (contado, sistema, faltas e sobras). Ao confirmar, o custo fica guardado na linha e já não muda com as compras seguintes
- [x] Artigos sem custo: o custo escreve-se na contagem e passa a custo médio ao confirmar (fica na auditoria); sem ele, avisa e não entra no valor
- [x] Documento «Inventário valorizado» (`TipoDocumentoRelatorio.Inventario`), por categoria, com assinaturas; provisório enquanto está aberto. A folha de contagem continua sem valores
- [x] Migração `InventarioTituloValorizacao` (só acrescenta duas colunas). Os inventários já confirmados ficam sem valorização, porque o custo dessa data não foi guardado
- [x] Testes: `StockComprasTests`, `Inventarios.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas

## Licenças: mudar de plano, quinzenal, reactivar e apagar da lista (23/12/2026)
- [x] Gerador: «Mudar plano…» no fim do período pago ou já (licença mais curta que substitui a actual, com o valor por usar). A licença leva `Ordem` e `Substitui`; o estado publicado leva o fim novo, só para as licenças emitidas antes
- [x] «Emitir sem pagamento…» com uma data anterior à da licença em uso substitui-a, com aviso e confirmação
- [x] Plano quinzenal: 15 dias por quinzena, metade do mês, 3 dias de tolerância (na licença)
- [x] Contrato cancelado reactiva-se; ao cancelar escolhe-se entre trabalhar até ao fim do pago ou bloquear já
- [x] «Apagar da lista» só esconde (cancelados ou sem licença); filtro «Apagados» e «Repor na lista». Base do gerador na versão 2 (só colunas novas)
- [x] Sistema: aceita a licença substituta mais curta, recusa as emitidas antes dela, aplica o fim publicado e a tolerância da licença. Sem migração
- [x] Testes: `CobrancaTests` (gerador) e `LicencaSuspensaoTests`; `docs/LICENCAS.md`
- [ ] Experimentar com a conta Cloudflare e um servidor de cliente reais

## Retirar ou trocar a licença com o código de instalação (23/12/2026)
- [x] Configurações → Licença → «Retirar licença…», só no computador do servidor: trocar já por outra (mesmo mais curta, com comparação) ou só retirar; motivo e código de instalação obrigatórios
- [x] Só a licença muda; a retirada fica no histórico e pode voltar a pôr-se. Os módulos não incluídos continuam desligados sem licença
- [x] Bloqueio de 15 minutos aos 5 códigos errados, comum com «Recuperar administrador» (`VerificacaoCodigoInstalacao`); auditoria; não desfaz a suspensão
- [x] Migração `RetirarLicenca` (só acrescenta três colunas)
- [x] Testes: `LicencaRetiradaTests`, `Licenca.test.tsx` e E2E em `01-entrada.spec.ts`; traduções inglesas

## Reserva de zona ou de todo o estabelecimento, com sinal e recibo (23/12/2026)
- [x] Reserva de mesa, de zona ou de todo o estabelecimento, com evento, início e fim (até 7 dias) e valor combinado. Conflitos nos dois sentidos, com a lista de quem está reservado; mais pessoas do que lugares pede confirmação. Todo o estabelecimento também fecha a agenda de marcações
- [x] POS e Mesas: a mesa coberta mostra a reserva (4 h antes); de 1 h antes até ao fim, abri-la pede confirmação. Zona com reservas por cumprir não se apaga, não se desactiva nem passa a zona de serviços
- [x] Sinal: entra no caixa aberto como entrada (série RR), desconta-se na conta com o método «Sinal de reserva» (`SINAL_RESERVA`, não conta outra vez como dinheiro) e o que sobra devolve-se ou retém-se, com motivo, permissão `pagamentos.anular` e auditoria. Movimentos só por inserção (`MovimentosSinal`)
- [x] Recibo de reserva (com sinal) ou comprovativo (sem sinal) em 58 mm, 80 mm ou A4, com impressora, papel, cópias e condições em Configurações → Documentos e POS
- [x] Relatórios «Sinais de reservas» e «Agenda de reservas»; o de reservas ganhou o que se reservou, evento, valor e sinal; secção própria no fecho de caixa e no fecho do dia
- [x] Migração `ReservasZonaSinal` (só acrescenta cinco colunas e uma tabela); as reservas existentes ficam como de mesa
- [x] Testes: `ReservasZonaSinalTests`, `FormReserva.test.tsx`, `ModalPagamento.test.tsx` e E2E `08-reservas.spec.ts`; traduções inglesas
- [ ] Confirmar com o contabilista se o sinal obriga a emitir factura com IVA quando é recebido

## Modelo Excel de importação de produtos gerado pelo sistema (24/12/2026)
- [x] «Descarregar modelo» gera o ficheiro no servidor (`GET /api/produtos/importacao/modelo`): uma coluna por tabela de preço activa e listas com as categorias, taxas, unidades, armazéns e impressoras do cliente; 2000 linhas; instruções e exemplos actualizados
- [x] Colunas novas «Pede preço» e «Código na balança» (1 a 999999, sem repetir no sistema nem no ficheiro)
- [x] A análise avisa quais as colunas que não reconhece (ex.: título de tabela de preço mal escrito); antes eram ignoradas sem aviso
- [x] Os ficheiros feitos com o modelo antigo continuam a servir (o modelo antigo ficou em `LAMGestRestaurant.Tests/Modelos` para os testes). Sem migração
- [x] Testes: `ImportacaoProdutosTests` (com o validador do formato Office) e E2E em `03-gestao.spec.ts`; traduções inglesas
- [ ] Abrir o modelo no Excel (este computador não o tem)

## Relatório Periódico (25/12/2026)
- [x] Relatórios → «Relatório Periódico»: os documentos emitidos dia a dia, com quantidade, numeração, valor sem IVA, IVA e total; no fim, a soma de todos os dias. «Detalhado» mostra documento a documento
- [x] Facturação = vendas a dinheiro + facturas − notas de crédito, cada uma no dia em que foi emitida. Recibos, cotações e recibos de reserva aparecem com o valor mas não somam; os anulados só se contam à parte
- [x] Conta a data do documento (meia-noite a meia-noite), mesmo com outra hora de fim do dia comercial; por isso, e pelas notas de crédito, pode diferir de «IVA e descontos»
- [x] Imprime em 58 mm, 80 mm e A4 e exporta em CSV e Excel; permissão dos relatórios de vendas. Sem migração
- [x] Testes: `RelatorioPeriodicoTests`, `RelatorioPeriodicoVista.test.tsx` e E2E em `02-vendas.spec.ts`; traduções inglesas

## Vendas por posto e por zona (25/12/2026)
- [x] Relatórios → «Vendas por posto» (caixa onde a conta foi paga) e «Vendas por zona» (zona da mesa; «Sem mesa» para balcão, take away e delivery): vendas, média, descontos, IVA, total e percentagem de cada um
- [x] Por cada posto ou zona: formas de pagamento, zonas ou postos, produtos e vendas de cada dia. Os totais batem com o resumo de vendas
- [x] Imprimem em 58 mm, 80 mm e A4 e exportam em CSV e Excel; permissão dos relatórios de vendas. Sem migração
- [x] Testes: `RelatorioVendasGrupoTests`, `VendasGrupoVista.test.tsx` e E2E em `02-vendas.spec.ts`; traduções inglesas

## Relatórios em PDF, nunca em OXPS (25/12/2026)
- [x] Causa: a janela de impressão usa a impressora predefinida do Windows; quando é a «Microsoft XPS Document Writer», o ficheiro sai em OXPS
- [x] Ao imprimir um relatório, «Ficheiro PDF» é a escolha normal (A4): o servidor gera o PDF e abre-o na aplicação, com «Guardar PDF». Uma impressora configurada em Documentos e POS continua à frente; o fecho de caixa e do dia continuam na impressora do posto. O posto lembra a última escolha
- [x] O PDF das listas («Exportar») também é gerado no servidor; as facturas ganham a opção «Ficheiro PDF»
- [x] Impressora do servidor ou do posto ligada à XPS ou à «Print to PDF»: entrega o PDF a quem pediu
- [x] Programa do posto com impressão directa e uma dessas como predefinida: grava o PDF em Documentos\LAMGest e abre-o (precisa do programa do posto actualizado; não verificado numa máquina real)
- [x] Testes: `RelatoriosPdfTests`, `DialogoImprimir.test.tsx` e E2E da folha de contagem em `03-gestao.spec.ts`

## Escolher os postos e as zonas a ver (25/12/2026)
- [x] «Vendas por posto» e «Vendas por zona»: botões por baixo do período para escolher um ou vários; abre sempre em «Todos»/«Todas» e o endereço guarda a escolha
- [x] Totais, tabela, pagamentos, produtos, dias, documento impresso, PDF e exportações seguem a escolha; o papel diz quais são, «Total das escolhidas» e a percentagem nas vendas do restaurante
- [x] Pode escolher-se o que está activo, o desactivado com vendas no período e «Sem mesa»; o escolhido sem vendas aparece a zeros. Sem migração

## Tablet sem servidor: consultar mesas e anotar pedidos (29/12/2026)
- [x] App dos tablets: enquanto há servidor, copia as mesas, as contas com os produtos e o menu (a cada alteração e de minuto a minuto). Se ele cair, «Ver mesas e anotar pedidos» mostra a última cópia com a hora; pagar, anular, transferir e fechar continuam bloqueados
- [x] A cópia só vive na app aberta: sair, trocar de utilizador ou fechar a app apaga-a. Quem não pode ver mesas de outros também não as vê na cópia
- [x] Pedidos em espera: cada toque fica gravado no aparelho (sobrevive a desligar o tablet e à mudança de endereço do servidor). Com o servidor de volta, «Rever e enviar» lança-os e manda-os para a cozinha
- [x] `POST /api/pedidos/espera` com Idempotency-Key: nunca entra duas vezes, mesmo que a ligação caia a meio. Conta fechada ou mesa entretanto aberta: o empregado escolhe, nada se junta sozinho. Auditoria `pedido.espera`
- [x] Migração só aditiva `LancamentosEspera` (tabela nova)
- [x] Testes: `PedidosEsperaTests`, `PainelSemServidor.test.tsx` e E2E `09-sem-servidor.spec.ts`; traduções inglesas
- [ ] Experimentar num tablet real com a app nova (APK compilado no GitHub)

## Actualizar a app dos tablets a partir do servidor (29/12/2026)
- [x] A APK leva a sua versão e se tem chave fixa (`assets/lamgest-app.json`); o servidor lê-a e mostra em Configurações → Postos que tablets estão desactualizados
- [x] «Actualizar» e «Actualizar todos»; o tablet mostra «Actualizar agora» só sem venda aberta e sem pedidos em espera. O pedido acaba quando o tablet aparece com a versão nova; uma falha mostra o motivo. Auditoria `aparelho.actualizar-app`, `aparelho.cancelar-actualizacao`, `aparelho.versao-app`
- [x] App Android: descarrega do servidor da loja, confirma SHA-256, pacote, versão e assinatura, e entrega ao instalador do Android; volta a abrir sozinha (escrito, por compilar no GitHub)
- [x] Migração só aditiva `ActualizacaoAppTablets` (três colunas em Aparelhos)
- [x] `criar-chave-apk.ps1` funciona sem Java, com o openssl do Git
- [x] Testes: `ActualizacaoAppTests`, `AvisoActualizarApp.test.tsx`, `TabletsAparelhos.test.tsx` e E2E `10-actualizar-tablets.spec.ts`
- [x] Configurações → Postos explica porque falta o botão «Actualizar»
- [x] Chave fixa criada e nos segredos do GitHub; app 1.0.18 compilada com ela (`chaveFixa: true`)
- [ ] Actualizar um tablet real a partir do servidor

## Desbloquear o relógio com o código de instalação (31/12/2026)
- [x] Configurações → Licença, só no computador do servidor: «Usar o código de instalação…» desbloqueia o «relógio atrasado» sem o código do gerador; confirma-se a data, com motivo e auditoria `licenca.desbloquear-relogio`
- [x] Recusado se a data do servidor for anterior à emissão da licença; não prolonga uma expirada nem desfaz uma suspensão
- [x] Códigos errados registados com o relógio adiantado já não bloqueiam o código de instalação até essa data
- [x] Testes: `LicencaRetiradaTests`, `Licenca.test.tsx` e E2E `01-entrada.spec.ts`; traduções inglesas

## Escolher se o dia fecha com mesas abertas (02/01/2027)
- [x] Configurações → Documentos e POS: «Permitir fechar o dia com mesas abertas» (`caixa.fechar-dia-mesas-abertas`), desligada de origem: tudo como antes. Só vale para mesas; os pedidos sem mesa têm a sua opção. Sem migração
- [x] Ligada: «Fechar Dia» e o fecho em atraso listam as mesas e exigem «Confirmo que estas mesas passam para o dia seguinte». O servidor recebe as contas confirmadas e recusa se entretanto abriu outra. Os caixas continuam a ter de ser todos fechados
- [x] As mesas ficam abertas com os produtos, saem em «Contas transitadas para o dia seguinte» e na auditoria (`MesasTransitadas`); a venda conta no dia em que é paga
- [x] Testes: `DiaOperacaoTests`, `DiaAtrasoReaberturaTests`, `DiaOperacao.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas

## Produtos vendidos no fecho do dia: mostrar ou esconder (02/01/2027)
- [x] Configurações → Documentos e POS: «Mostrar os produtos vendidos no fecho do dia» (`impressao.fecho-dia-produtos`), ligada de origem. Desligada, a lista sai do ecrã e do documento (também ponto de situação e segundas vias); continua gravada no fecho. Sem migração
- [x] A opção do fecho de caixa passou a chamar-se «Imprimir os produtos vendidos no fecho de caixa» (mesma chave)
- [x] Testes: `DiaOperacaoTests`, `DiaOperacao.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas

## Vendas por tipo de pagamento e datas à mão em todos os relatórios (02/01/2027)
- [x] Relatórios → «Vendas por tipo de pagamento»: total, pagamentos, média e percentagem de cada tipo, por dia, por posto e os pagamentos um a um com a referência; escolhem-se os tipos a ver. O total bate com o resumo de vendas
- [x] Factura a crédito, sinal de reserva e Cartão Evento ficam assinalados: pagam a conta mas não são dinheiro novo. Gorjetas, anulados e estornos ficam de fora
- [x] Imprime em 58 mm, 80 mm e A4 (com ou sem a lista um a um) e exporta em CSV e Excel; permissão dos relatórios de vendas. Sem migração
- [x] «De» e «Até» sempre à vista em todos os separadores dos relatórios (substituem o botão «Personalizado»); os atalhos preenchem-nas. Com as datas trocadas ou a meio, o relatório fica como estava. O máximo continua a ser um ano, excepto nas contas do cliente
- [x] Testes: `RelatorioVendasPagamentoTests`, `VendasPagamentoVista.test.tsx`, `SeletorPeriodo.test.tsx` e E2E em `02-vendas.spec.ts`; traduções inglesas

## Filtro de datas nos históricos do Caixa (02/01/2027)
- [x] Caixa → «Histórico de sessões» (data de abertura) e «Dias de operação» (data do dia): «De» e «Até», com «Limpar datas». Sem datas mostra tudo, como antes; basta uma das duas. A lista exportada segue o filtro
- [x] O filtro é feito no servidor e não mostra sessões de outros a quem só vê as suas. Sem migração
- [x] Testes: `CaixaTests`, `DiaOperacaoTests`, `FiltroDatas.test.tsx` e E2E em `03-gestao.spec.ts`; traduções inglesas
