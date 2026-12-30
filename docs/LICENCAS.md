# Licenças e cobrança (LAM Company)

Só para o fabricante. O `LAMGest-Licencas.exe` não vai no Setup dos clientes.

## Como funciona

- **Cada cliente** (um NUIT) recebe licenças **mensais** (ou do período que pagou). A licença é assinada pelo gerador e o
  sistema do cliente verifica-a **sem internet**, de 5 em 5 minutos.
- **Pagamento → licença.** Ao registar um pagamento, o gerador emite logo a licença até ao fim do período pago e copia a
  mensagem pronta para WhatsApp ou e-mail.
- **Sem pagamento, não há renovação.** A licença expira na data; o sistema do cliente avisa nos últimos 5 dias (15 nas licenças
  de mais de 45 dias), dá 7 dias de tolerância (3 no plano quinzenal) e depois **bloqueia as vendas e gravações**. A consulta e os relatórios
  continuam (os dados são do cliente).
- **Suspender** um cliente impede o gerador de lhe emitir licenças e, com a conta Cloudflare configurada, **suspende já o sistema
  dele pela internet** (ver «Suspensão pela internet»). Sem internet no cliente, a licença já emitida vale até à data dela: por isso
  as licenças devem continuar curtas (mensais).
- **Código de acesso:** o gerador só abre com o código de acesso do LAMGest (o mesmo do instalador). Ao fim de 5 tentativas
  erradas fecha. A emissão pela linha de comandos (`--emitir`, `--criar-chaves`) também o pede.

## Onde ficam os dados (no computador do fabricante)

| O quê | Onde |
|---|---|
| Chave de assinatura (protegida pelo Windows) | `%APPDATA%\LAMGest\Licencas\chave-privada.dat` |
| Ligação à base (instância, nome e, com utilizador do SQL Server, a palavra-passe cifrada pelo Windows) | `%APPDATA%\LAMGest\Licencas\base.json` |
| Registo antigo das licenças (continua a ser escrito, como cópia) | `%APPDATA%\LAMGest\Licencas\registo.json` |
| Conta Cloudflare dos links (domínio, conta, porta e o token da API cifrado pelo Windows) | `%APPDATA%LAMGestLicencascloudflare.json` |
| Clientes, pagamentos, licenças, links (acesso remoto) e histórico | Base SQL Server `LAMGestLicencas` (autenticação do Windows) |

Nada disto vai para o repositório. Nunca use a base de um sistema de cliente nem a de outro programa.

## Primeira utilização

1. Instale o SQL Server Express neste computador (se ainda não tiver).
2. Abra o `LAMGest-Licencas.exe`. Sem chave, reponha a cópia de segurança da chave (`.pem`).
3. Escolha a instância do SQL Server (a lista mostra as instaladas neste computador) e como entrar:
   - **Autenticação do Windows**, se a sua conta puder criar bases no SQL Server;
   - **Utilizador do SQL Server** (ex.: `sa`) — necessário quando aparece «CREATE DATABASE permission denied». A
     palavra-passe fica guardada cifrada pelo Windows, só para a sua conta (`base.json`); o SQL Server tem de aceitar
     autenticação mista.

   Indique o nome da base (`LAMGestLicencas`) e carregue em **Ligar**: a base é criada. Para mudar depois: menu Base de
   dados → «Ligar a outra instância ou base…».
4. As licenças do registo antigo são importadas (um cliente por NUIT, plano anual, valor 0): **preencha em cada cliente o
   plano e o valor por mês**.

## No dia-a-dia

- **Novo cliente:** «Novo cliente» → nome, NUIT, contacto, plano, valor por mês → «Guardar cliente».
- **Pagamento:** seleccione o cliente → Pagamentos → «Registar pagamento…» (data, meses ou quinzenas, valor, referência M-Pesa/banco).
  A janela mostra até quando fica a licença. Ao confirmar, a licença é emitida e a **mensagem fica copiada**: cole-a no
  WhatsApp ou no e-mail do cliente. O cliente activa-a em Configurações → Licença.
  - Pago antes do fim, ou dentro da tolerância (7 dias; 3 no plano quinzenal), o período continua do fim do anterior.
  - Pago depois de o sistema bloquear, conta a partir da data do pagamento.
  - Um pagamento antigo cujo período já terminou fica só registado (sem licença).
- **Falta de pagamento:** a lista mostra a vermelho os clientes em atraso e a laranja os que vencem em 7 dias (filtros no
  topo). «Suspender» (com o motivo) impede novas licenças; «Reactivar» quando regularizar.
- **Plano quinzenal:** cada quinzena são 15 dias e metade do valor do mês (o valor pode mudar-se no pagamento). A tolerância de 3 dias
  vai na licença; um sistema por actualizar continua a dar os 7.
- **Mudar de plano:** Cliente → «Mudar plano…» (plano novo e valor por mês).
  - **No fim do período pago:** a licença actual fica como está; o pagamento seguinte já é do plano novo.
  - **Já:** emite uma licença mais curta que substitui a actual, até ao fim do período do plano novo em curso, e mostra o que ficou por
    usar (só informação: a devolução ou o crédito combina-se com o cliente). Com a conta Cloudflare, o fim novo é também publicado e o
    sistema do cliente encurta-se sozinho; sem ela, só quando ele colar a licença. **O sistema do cliente tem de estar actualizado**: uma
    versão anterior a 23/12/2026 recusa licenças mais curtas.
- **Cancelar contrato:** escolha entre deixar o sistema trabalhar até ao fim do período pago ou bloqueá-lo já (pela internet).
- **Reactivar contrato:** num cliente cancelado, «Reactivar contrato…», com o motivo e, se quiser, logo o pagamento. Os dias que
  faltavam mantêm-se; se o sistema já tinha bloqueado por ter expirado, o período conta a partir do pagamento.
- **Apagar da lista:** só clientes com o contrato cancelado, ou que nunca tiveram licença nem pagamento, e sem link de acesso remoto. Saem
  da lista e dos totais, mas os pagamentos, licenças e histórico ficam na base. Filtro «Apagados» → «Repor na lista». Criar um cliente com
  o mesmo NUIT propõe repor o antigo.
- **Pagamento errado:** «Anular pagamento…» (com o motivo). Fica marcado como anulado; nada se apaga. A licença já emitida com
  ele continua a valer no cliente até à data dela.
- **Teste, oferta ou contrato pago por fora:** Licenças → «Emitir sem pagamento…» (com o motivo).
- **Encurtar a licença para uma data à escolha** (mantendo o plano): também em «Emitir sem pagamento…», com uma data anterior à da licença
  em uso. O gerador avisa, pede confirmação e a nova substitui a actual, como em «Mudar plano… → Já» (e com o mesmo requisito: o sistema do
  cliente actualizado).
- **Histórico:** cada acção fica registada com a data e o utilizador do Windows; não se altera nem se apaga.

## Retirar ou trocar a licença no cliente (corrigir um erro)

No **computador do servidor**, em Configurações → Licença → «Retirar licença…», com o motivo e o código de instalação (o do Setup):

- **Trocar já por outra licença:** cola-se a nova, comparam-se as duas e troca-se de uma só vez, sem parar as vendas. A nova pode terminar
  antes da actual, sem vir marcada como substituta.
- **Só retirar:** o sistema fica sem licença (vendas e gravações bloqueadas; consulta e relatórios continuam) até activar outra.
- **Dados:** só a licença muda. O nome e o NUIT do estabelecimento passam a ser os da nova, como em qualquer activação.
- **Histórico:** a licença retirada fica como «Retirada», com a data, quem e o motivo; «Voltar a pôr…» usa-a de novo (também com o código).
- **Protecções:** recusado nos outros postos, nos tablets e pelo link externo; 5 códigos errados (contados em conjunto com os de «Recuperar
  administrador») bloqueiam 15 minutos; tudo fica na auditoria. Não desfaz uma suspensão, nem com a licença de outro NUIT.
- **No gerador:** corrija também a data lá (a licença nova sai em «Emitir sem pagamento…»), para os pagamentos seguintes contarem bem.

## Suspensão pela internet

O gerador não liga ao servidor do cliente (está atrás do router do restaurante): **publica** o estado do cliente e o servidor do
cliente vai consultá-lo.

- **Publicar:** «Suspender» e «Reactivar» publicam o estado (suspenso/activo) num registo TXT do domínio da conta Cloudflare
  (`<código>._lamgest.<domínio>`; o código vem do NUIT e não o mostra). O texto vai assinado com a chave das licenças e leva
  uma sequência que sobe sempre. Usa só a permissão «Zone · DNS · Edit» que o token já tem. Se a publicação falhar (sem
  internet), repita com menu Acesso remoto → «Publicar de novo o estado do cliente». Cada publicação fica no histórico.
- **No cliente:** o servidor consulta o registo de hora a hora (a primeira um minuto depois de arrancar), por DNS sobre HTTPS
  (Cloudflare e Google). Com «suspenso», bloqueia as vendas e gravações como uma licença expirada; a consulta e os relatórios
  continuam. A suspensão fica guardada no servidor: desligar a internet, apagar o registo ou repor uma resposta antiga não a
  retira. Só uma publicação mais recente com «activo» desbloqueia.
- **Logo:** em Configurações → Licença → «Verificar agora» o cliente não espera pela hora seguinte (útil depois da
  reactivação). A suspensão e a reactivação ficam na auditoria do sistema do cliente.
- **Que licenças:** só as emitidas com a conta Cloudflare configurada trazem o domínio a consultar. As licenças emitidas antes
  desta versão não consultam a internet: a verificação começa na renovação seguinte (as mensais, no mês seguinte).
- **Limite:** um cliente que nunca liga o servidor à internet não recebe a suspensão; para esse, o travão é a licença mensal.

## Cliente que se enganou na data do servidor (desbloqueio do relógio)

Para impedir que se atrase o relógio para prolongar a licença, o sistema bloqueia com «relógio atrasado» quando a data do servidor
fica mais de 36 horas antes da última utilização. Isso também acontece quando o relógio esteve **adiantado por engano** e o cliente o
acertou. A mensagem do sistema (e Configurações → Licença) mostra um **pedido** (`NUIT-AAAAMMDDHHmm`).

1. Confirme com o cliente que a data e a hora do servidor **já estão certas**.
2. No gerador: seleccione o cliente → Licenças → «Desbloquear relógio…» → cole o pedido e indique o motivo.
3. O código (`LAMGESTR1.…`) fica copiado com as instruções; o cliente cola-o em Configurações → Licença → «Desbloquear».

O código vale só para esse pedido (uma vez) e durante 3 dias, e fica no histórico do cliente.

**Sem o gerador:** no **computador do servidor**, em Configurações → Licença → «Usar o código de instalação…», confirme a data mostrada, escreva
o motivo e o código de instalação. Mesmas protecções de «Retirar licença…» (só no servidor, bloqueio aos 5 códigos errados, auditoria). É recusado
se a data do servidor for anterior à emissão da licença; não prolonga uma licença expirada nem desfaz uma suspensão. Quem souber o código de
instalação pode repetir o desbloqueio: não o dê ao cliente.

## Cópias de segurança

- **Base:** menu Base de dados → «Cópia de segurança da base…» (ficheiro `.bak` na pasta de cópias do SQL Server ou noutra).
  Para uma cópia diária automática, crie uma tarefa no Agendador de Tarefas do Windows com:

  ```powershell
  sqlcmd -S .\SQLEXPRESS -E -Q "BACKUP DATABASE [LAMGestLicencas] TO DISK = N'D:\Copias\LAMGestLicencas.bak' WITH INIT, CHECKSUM"
  ```

- **Chave:** menu Chave → «Exportar cópia de segurança…» (`.pem` cifrado com palavra-passe).
- Guarde as duas **fora deste computador** (pen USB num cofre ou nuvem). Sem a chave não se emitem licenças que o sistema
  aceite; sem a base perde-se o registo dos pagamentos.

## Link do restaurante (acesso remoto)

Separador **Acesso remoto** de cada cliente: cria o link `https://<subdomínio>.<domínio>` na Cloudflare e copia a mensagem com o
código para o cliente. Configuração e passos em [ACESSO_EXTERNO.md](ACESSO_EXTERNO.md).

## Actualizar o gerador

Ao abrir, a versão nova acrescenta à base o que lhe falta, sem apagar nada. A partir daí um gerador mais antigo recusa essa base: se o usa
em mais de um computador, actualize-os todos.

## Mudar de computador

1. No computador novo, instale o SQL Server Express e restaure o `.bak` (SQL Server Management Studio → Restore Database).
2. Abra o `LAMGest-Licencas.exe`, reponha a cópia da chave (`.pem`) e indique a instância e a base.
   Volte a configurar a conta Cloudflare (menu Acesso remoto): o token da API cifrado só abre no computador antigo.

## Contrato com o cliente

Convém o contrato dizer que a licença é mensal, renovada com o pagamento, e que sem pagamento o sistema deixa de permitir
vendas e gravações (mantendo o acesso aos dados e relatórios).
