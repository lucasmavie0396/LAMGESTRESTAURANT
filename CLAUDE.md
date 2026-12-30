# CLAUDE.md — LAMGest Restaurant ERP

Decisões arquitecturais e regras permanentes. Ler antes de qualquer alteração.

## Stack
- Backend: .NET 9, ASP.NET Core Web API (controllers), EF Core 9 + SQL Server, ASP.NET Core Identity, SignalR, Serilog, Swagger, FluentValidation.
- Frontend: React 19 + TypeScript + Vite 6, Tailwind 3, React Router 7, React Hook Form + Zod, Lucide, Recharts, @microsoft/signalr.
- Testes: xUnit (backend), Vitest (frontend), Playwright (E2E, fase 5).

## Camadas (backend/)
- `Domain` — entidades, enums, regras puras. Não depende de nada.
- `Application` — serviços de caso de uso, DTOs, validadores, interfaces (ex.: `IAppDbContext`, `ICurrentUser`).
- `Infrastructure` — EF Core (`AppDbContext`, configurações, migrations), Identity, auditoria, impressão.
- `Api` — controllers, hubs SignalR, middleware de excepções, autorização, serve o frontend compilado em `wwwroot`.
- `Tests` — xUnit; integração com `WebApplicationFactory`.

## Ambiente de desenvolvimento
- SQL Server 2022 Express, instância `.\SYSON`, autenticação Windows, base `LAMGestRestaurantDB`.
- A instância contém a base `MZullo_Rest` de outro sistema: **nunca** a ler, alterar ou apagar.
- Connection string só via `dotnet user-secrets` (dev) ou variável de ambiente `ConnectionStrings__Default` (produção). Nunca no repositório.
- Express não tem SQL Server Agent: backups automáticos têm de ser feitos com o Agendador de Tarefas do Windows + `sqlcmd`.

## Regras permanentes
1. Dinheiro: `decimal(18,2)`; quantidades: `decimal(18,3)`; taxas: `decimal(9,4)`. Nunca `float`/`double`.
2. Datas guardadas em UTC (`DateTime` UTC); apresentação no fuso configurado (padrão `Africa/Maputo`).
3. Moeda padrão MZN ("MT"), configurável. Interface em Português (Moçambique).
4. Totais, preços, descontos e estados finais são sempre calculados/validados no servidor.
5. Pedidos, pagamentos, compras e movimentos de stock: sempre dentro de transacção.
6. Concorrência optimista com `rowversion` em entidades editáveis concorrentemente (Pedido, Mesa, SessaoCaixa, StockSaldo, Produto).
7. Idempotência: cabeçalho `Idempotency-Key` obrigatório em criação de pedidos, pagamentos e confirmações; chave única na BD.
8. Nunca apagar registos financeiros/históricos: usar estado `Anulado`/estorno + auditoria. Produtos/clientes usados → desactivar. Única excepção: a limpeza dos dados de teste (`ServicoProducao`), uma só vez, antes de iniciar a produção (configuração `sistema.producao-desde`), com cópia de segurança antes e auditoria; depois de iniciada a produção não há outra forma de apagar. Dados técnicos temporários (trabalhos de impressão já concluídos, ficheiros de log, cópias .bak antigas, o registo de transacções do SQL Server e fotos guardadas que nenhum registo usa) podem ser limpos em Configurações → Sistema → Limpeza e espaço (`ServicoLimpeza`), com mínimos, permissão de configurações e auditoria; nunca registos de negócio nem auditoria.
9. Permissões: claims `perm` no formato `modulo.operacao` (ex.: `pos.desconto`). Cada endpoint sensível tem `[Authorize(Policy = ...)]`.
10. Auditoria só por inserção; nenhum endpoint de edição/eliminação.
11. Sem modo offline: se a API/BD não responder, o frontend bloqueia operações de gravação e mostra o estado. Única excepção, só na app dos tablets: consultar a última cópia das mesas (em memória) e anotar pedidos de mesa «em espera», gravados no aparelho e enviados depois de revistos (`POST /api/pedidos/espera`, com `Idempotency-Key`); preços, stock e permissões decidem-se no servidor. Pagamentos, documentos, anulações e transferências nunca se fazem sem servidor.
12. Primeiro administrador criado por comando de bootstrap (`dotnet run -- bootstrap-admin`), palavra-passe pedida na consola. Nenhuma palavra-passe fixa no código. Administrador que perdeu a palavra-passe: «Recuperar administrador» no ecrã de entrada (`ServicoRecuperacao`), com o código de instalação (só a derivação PBKDF2 no programa) e **só** a partir do próprio servidor; nunca abrir a outros postos, tablets ou ao link externo. O mesmo código, com as mesmas regras e o mesmo bloqueio (`IVerificacaoCodigoInstalacao`), retira ou troca a licença e desbloqueia o relógio (servidor que esteve com a data adiantada) em Configurações → Licença (`ServicoLicenca`).
13. Dados de demonstração só via script explícito e marcados como "DEMO".
14. Migrations: nunca aplicar migrations destrutivas a uma base existente sem aprovação do utilizador.
15. O servidor corre com cultura Portuguesa (vírgula decimal). `[Range(typeof(decimal), ...)]` tem sempre `ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true`; nunca fazer parse de números com a cultura actual. Parse de texto com `ConfiguracoesSistema.EstiloDecimal` (nunca `NumberStyles.Number`, que lê "50,5" como 505).
16. Serviços de caso de uso em `Application` usam `IAppDbContext`; criações que precisam do Id para a auditoria correm numa transacção explícita.
17. Edição de entidades `IConcorrente`: o cliente envia a `RowVersion` lida e o serviço chama `db.VerificarVersao(...)` (409 se outra sessão alterou).
18. Ficheiros com acentos: editar com Edit/Write; nunca com `Get-Content`/`Set-Content` do PowerShell 5.1 (corrompe UTF-8).
19. Sinal de reserva (`ServicoSinais`): entra no caixa uma só vez, quando é recebido (`MovimentosSinal` + `MovimentoCaixa`); na conta desconta-se com o método `SINAL_RESERVA`, que nunca conta como dinheiro novo. Movimentos só por inserção; o que sobra devolve-se ou retém-se com motivo e auditoria.

## Comandos
- Backend: `cd backend && dotnet build && dotnet test`
- API: `cd backend && dotnet run --project LAMGestRestaurant.Api`
- Frontend: `cd frontend && npm run dev` / `npm test` / `npm run build`
- Migration: `cd backend && dotnet ef migrations add <Nome> -p LAMGestRestaurant.Infrastructure -s LAMGestRestaurant.Api`

## Progresso
Ver `docs/TAREFAS.md` — só marcar como concluído o que foi verificado.
