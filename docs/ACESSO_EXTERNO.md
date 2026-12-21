# Acesso de fora do restaurante

Há duas formas, que podem existir ao mesmo tempo:

- **Link do restaurante pelo navegador** (túnel Cloudflare): um endereço próprio, ex.: `https://omeurestaurante.lamgest.co.mz`, que abre o
  LAMGest em qualquer navegador, para o dono e os gerentes consultarem e gerirem. Não serve para vender.
- **VPN privada** (Tailscale): para a app de venda dos tablets funcionar com dados móveis (secção seguinte).

## Link do restaurante pelo navegador (Cloudflare)

O servidor do restaurante liga-se à Cloudflare por um túnel de saída (programa `cloudflared`): não se abrem portas no router nem é preciso
IP fixo, e a Cloudflare trata do HTTPS.

### O que é preciso

- Um domínio na Cloudflare (ex.: `lamgest.co.mz`; o plano gratuito chega). Cada restaurante usa um subdomínio.
- No servidor do restaurante: internet sempre ligada. O `cloudflared` vem com o **LAMGest-Setup** (pasta `cloudflared` da instalação);
  em alternativa serve o instalador oficial da Cloudflare para Windows (`.msi`). Não se configura nada nele: o LAMGest arranca-o e pára-o sozinho.

### Criar o link pelo gerador de licenças (recomendado)

Uma vez, no computador da LAM Company:

1. Painel da Cloudflare → **My Profile → API Tokens → Create Token** → «Custom token» com as permissões
   **Account · Cloudflare Tunnel · Edit** e **Zone · DNS · Edit** (só no domínio dos links). Copiar o token.
2. LAMGest-Licencas → menu **Acesso remoto → Conta Cloudflare…**: domínio, ID da conta («Account ID», na página inicial da conta),
   token da API e a porta do LAMGest nos restaurantes (normalmente 8080). O gerador confirma na Cloudflare antes de guardar; o token
   fica cifrado pelo Windows para esse utilizador (`cloudflare.json` na pasta de dados), nunca em claro.

Por restaurante:

1. Escolher o cliente → separador **Acesso remoto** → confirmar o subdomínio (sugerido pelo nome) → **Criar acesso remoto**.
   O gerador cria o túnel `lamgest-<NUIT>`, aponta-o para `http://localhost:<porta>` (qualquer outro endereço recebe 404) e cria o
   endereço no DNS. Pode repetir-se sem estragar nada. Nunca substitui um endereço do DNS que aponte para outro lado.
2. A mensagem com o **código de acesso remoto** (`LAMGEST-REMOTO:…`, endereço e token do túnel) fica copiada: enviá-la só ao
   restaurante. «Copiar mensagem com o código» volta a pedi-lo à Cloudflare (o token não fica guardado no gerador).
3. No restaurante: LAMGest → Configurações → **Acesso remoto** → colar o código → **Usar código**. O estado passa a «Ligado».
4. Utilizadores → Perfis: dar a permissão **«Entrar pelo acesso remoto»** a quem pode entrar de fora.

**Apagar acesso remoto…** (com motivo) apaga o endereço e o túnel na Cloudflare: o código antigo deixa de servir. Tudo fica no histórico
do cliente (`acesso-remoto.criar`, `.codigo`, `.apagar`).

### Criar o link à mão (uma vez por restaurante)

1. Painel da Cloudflare → **Zero Trust → Networks → Tunnels → Create a tunnel** → Cloudflared; nome = nome do restaurante.
2. Em «Install and run a connector», escolher Windows e copiar **só o token** (o texto comprido depois de `service install`).
   Não correr o comando mostrado: o LAMGest usa o token directamente.
3. Em **Public hostname**: subdomínio do restaurante, domínio, Service `HTTP` e URL `localhost:8080` (a porta do LAMGest no servidor).
4. LAMGest → Configurações → **Acesso remoto**: endereço (ex.: `omeurestaurante.lamgest.co.mz`), colar o token e **Ligar acesso remoto**.
   O estado passa a «Ligado» em alguns segundos.
5. Utilizadores → Perfis: dar a permissão **«Entrar pelo acesso remoto»** a quem pode entrar de fora (o Administrador já a tem).
6. Opcional (recomendado): Zero Trust → **Access** → proteger o endereço com uma lista de e-mails autorizados (código por e-mail antes da
   entrada do LAMGest).

### Código do telemóvel

Além da palavra-passe, de fora pede-se um código de 6 algarismos que muda a cada 30 segundos numa app de autenticação do telemóvel
(Google Authenticator, Microsoft Authenticator ou outra). Calcula-se no telemóvel e no servidor, sem nenhum serviço de fora.

- **Activar** (cada utilizador, uma vez, **dentro do restaurante**): chave do topo do ecrã (Alterar palavra-passe) → «Código do telemóvel» →
  palavra-passe → ler o QR code com a app → escrever o código que ela mostra. Guardar em papel os 8 códigos de reserva: servem para entrar
  sem o telemóvel, cada um uma vez.
- **Exigir** a todos: Configurações → Acesso remoto → «Exigir o código do telemóvel a quem entra de fora». Vem ligado nos restaurantes que
  configuram o link pela primeira vez; nos que já o usavam fica desligado até o ligarem (activem primeiro os códigos, para ninguém ficar de fora).
  Desligada a opção, o código só é pedido a quem o activou.
- **Telemóvel perdido**: Utilizadores → ícone do telemóvel → «Retirar», e activar de novo no restaurante.
- De fora não se activa, não se retira nem se dispensa o código. No restaurante a entrada fica como sempre.
- As horas do servidor e do telemóvel têm de estar certas (automáticas): com mais de meio minuto de diferença os códigos falham.

### Só consulta

Utilizadores → Editar → «Fora do restaurante: Só consulta». De fora esse utilizador vê os ecrãs e relatórios a que tem acesso, mas o servidor
recusa qualquer gravação. No restaurante mantém as permissões do seu perfil.

### Aparelhos novos

A primeira entrada de cada utilizador num aparelho (navegador) aparece no sino de quem gere as configurações, até alguém carregar em
«Conheço» em Configurações → Acesso remoto → «Aparelhos que entraram de fora». «Não reconheço» termina as sessões abertas desse utilizador;
a seguir deve repor-se a palavra-passe. Limpar os dados do navegador ou usar uma janela privada conta como aparelho novo.

### Regras de quem entra pelo link

- Só utilizadores com a permissão «Entrar pelo acesso remoto»; com palavra-passe e código do telemóvel (o código do ecrã táctil não serve de fora; os nomes
  do ecrã táctil não aparecem); 5 tentativas erradas bloqueiam a conta por 15 minutos; limite de tentativas por endereço real.
- Sem vender, cobrar, caixa (abrir, fechar, movimentos, dia), cozinha (marcar pratos) nem Cartões Evento: essas permissões são retiradas
  da sessão remota. Consultar, gerir catálogo e stock, compras, despesas, relatórios e configurações continua possível.
- Não disponível de fora: agentes de impressão, leitores de ponto, emparelhar tablets, app de venda, visor e balança.
- A sessão dura no máximo 4 horas e só vale no link (uma sessão aberta no restaurante não serve de fora, e vice-versa).
- Cada entrada fica na auditoria com «acesso remoto» e o endereço real de quem entrou.
- **Desligar acesso remoto** (Configurações → Acesso remoto, também de fora) corta logo: o túnel pára e os pedidos que ainda cheguem são
  recusados.

O token fica cifrado na base de dados e nunca volta a aparecer no ecrã. Para mudar de token, colar o novo e Guardar.

---

# Tablets fora do restaurante (dados móveis) — VPN privada

O LAMGest funciona na rede local do restaurante. Para a app de venda (tablets/telemóveis Android) funcionar também
**fora do restaurante, com dados móveis**, usa-se uma **VPN privada**: o servidor e os tablets entram numa rede privada
cifrada, sem abrir o servidor à internet. Recomenda-se o **Tailscale** (o ZeroTier também serve).

Corresponde ao «Acesso externo» das versões Pro e Plus.

## O que é preciso

- Internet no servidor (sempre ligada) e nos tablets (dados móveis ou outro Wi-Fi).
- Uma conta Tailscale do restaurante (o plano gratuito chega para poucos aparelhos).
- O **Setup novo** no servidor (abre a porta na firewall também para a VPN) e a **app de venda nova** nos tablets.

## Passo a passo

1. **Servidor**: instalar o Tailscale para Windows (tailscale.com/download), entrar com a conta do restaurante e deixá-lo
   a arrancar com o Windows. O servidor recebe um endereço `100.x.y.z`.
2. **Tablets**: instalar a app Tailscale (Play Store), entrar com a **mesma** conta e ligar a VPN.
3. **LAMGest** → Configurações → **Postos** → «Tablets fora do restaurante (dados móveis)»:
   - toque no endereço da VPN detectado (ex.: `http://100.101.102.103:8080`) ou escreva-o;
   - **Guardar**.
4. Abra a app de venda em cada tablet **uma vez no Wi-Fi do restaurante**: a app recebe e guarda o endereço da VPN.
   (Os tablets novos emparelham-se sempre no Wi-Fi do restaurante, como até agora.)
5. Teste: desligue o Wi-Fi do tablet, use dados móveis com a VPN ligada e abra a app. Aparece «Ligado fora do restaurante (VPN)».

## Como funciona

- A app tenta primeiro o servidor na rede do restaurante; se não responder, usa o endereço da VPN.
- Ao mudar de rede pede-se de novo a entrada (a sessão é por endereço).
- A porta do LAMGest só aceita ligações da rede local e da VPN (100.64.0.0/10; com a Radmin VPN instalada no servidor quando o Setup corre, também 26.0.0.0/8); nunca da internet.
- Com «Só HTTPS» e o endereço da VPN em HTTP, a app passa sozinha para o HTTPS do mesmo servidor (se a autoridade for a desta loja).
- Se a página de venda não aparecer em 40 segundos, ou faltar um ficheiro do sistema, a app mostra o erro e o endereço (antes ficava um ecrã branco).

## Se a app fica em branco ou não abre pela VPN

No telemóvel, sem Wi-Fi e com a VPN ligada, abra no **Chrome**:
1. `http://ENDEREÇO-DA-VPN:8080/api/saude` — tem de mostrar o estado do servidor;
2. `http://ENDEREÇO-DA-VPN:8080/pos` — tem de aparecer a entrada do sistema.

Se no Chrome também não abrir (ou ficar a carregar), o problema é a VPN ou os dados móveis, não a app.

## Radmin VPN

A Radmin VPN só tem programa oficial para **Windows** (endereços 26.x.x.x). Não há app oficial para Android: as apps que usam esse
nome na loja são de outros autores e todo o tráfego do sistema passaria por elas. Para telemóveis e tablets use o **Tailscale**.
Entre computadores Windows (ex.: o portátil do gerente), a Radmin funciona: o LAMGest reconhece a placa Radmin em Configurações → Postos
e o Setup abre a firewall à rede Radmin.
- Para desligar: Configurações → Postos → «Desligar». Os tablets deixam de usar a VPN na próxima vez que abrirem no restaurante.
- Com HTTPS no servidor, use o endereço da VPN em HTTPS (ex.: `https://100.101.102.103:8443`; aparece assim quando abre Configurações → Postos pelo endereço HTTPS). O Tailscale tem de estar ligado no servidor quando o Setup corre, para o certificado incluir o endereço `100.x.y.z`; se o ligou depois, volte a correr o Setup no servidor.

## Atenção

- Sem sinal de dados (ou com a VPN desligada) não há venda: o sistema bloqueia as gravações até a ligação voltar.
- Retire da conta Tailscale os aparelhos perdidos ou de funcionários que saíram (painel do Tailscale → Machines → Remove).

## Várias lojas (cada uma com o seu servidor)

Quando o mesmo dono tem várias lojas, todas entram na **mesma VPN** (mesma conta Tailscale): os servidores e os aparelhos
do dono e dos gerentes. Cada loja continua independente (base de dados, stock, caixas e documentos próprios).

1. Em cada servidor, Configurações → Postos → «Tablets fora do restaurante»: guarde o endereço da VPN desse servidor.
2. Numa das lojas, Configurações → **Lojas**: escreva o endereço da VPN de outra loja e «Acrescentar loja» (o sistema confirma o
   nome e o NUIT dessa loja). Escolha também a **cor** desta loja (aparece no topo do ecrã e no seletor).
3. Nas outras lojas, use «Importar a lista dessa loja» com o endereço da primeira: ficam com todas as lojas de uma vez.
4. No ecrã de entrada (computador) aparece o seletor **«Loja»**: escolher outra loja abre a entrada do servidor dela.
   Dentro do sistema, quem tem a permissão «Mudar de loja» tem o mesmo seletor no topo; os restantes só vêem o nome da loja.
5. App Android de **gestor**: no ecrã «Ligação ao servidor», marque «Aparelho de gestor» e emparelhe na primeira loja; a app
   recebe as outras lojas da lista e mostra o seletor «Loja» no ecrã de entrada. Para vender numa loja (caixa e impressora do posto),
   emparelhe também no Wi-Fi dessa loja. Os tablets de garçom continuam ligados só à sua loja.

Os utilizadores são de cada loja: o dono precisa de um utilizador em cada servidor.
