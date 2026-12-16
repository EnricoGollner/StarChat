# StarChat

Chat em grupo em tempo real para rodar **na rede local** (LAN). Cadastro e login de usuários, mensagens ao vivo,
anexos (imagens, PDF, ZIP...), aviso de quem entra e sai e um perfil de administrador. Tudo sobe com um único
`docker compose up`.

## Sumário

- [Como funciona](#como-funciona)
- [Instalação rápida](#instalação-rápida)
- [Usando o chat](#usando-o-chat)
- [Administrador](#administrador)
- [Configuração (.env)](#configuração-env)
- [Dia a dia](#dia-a-dia)
- [Limitações conhecidas](#limitações-conhecidas)
- [Problemas comuns](#problemas-comuns)
- [Segurança](#segurança)
- [Desenvolvimento e testes](#desenvolvimento-e-testes)
- [Backup e restauração](#backup-e-restauração)
- [Rotação de segredos](#rotação-de-segredos)

## Como funciona

```
 Navegadores da rede
        │  HTTPS 443 (app)      HTTPS 9443 (download de anexos)
        ▼
 ┌──────────────┐
 │ Caddy (proxy)│  TLS com CA interna; também serve o certificado em /ca.crt
 └──┬────────┬──┘
    │        │
    ▼        ▼
 ┌────────┐ ┌─────────────────┐
 │ Blazor │ │ RustFS (S3)     │  anexos; os links de download são
 │ Server │ │ storage         │  URLs pré-assinadas e temporárias
 │+SignalR│ └────────▲────────┘
 └───┬────┘          │
     │ HTTP          │
     ▼               │
 ┌────────┐          │
 │  API   │──────────┘      ┌────────────┐
 │ ASP.NET│────────────────▶│ PostgreSQL │
 └────────┘                 └────────────┘
```

| Serviço | Projeto / imagem | Papel |
|---|---|---|
| `starchat.proxy` | `caddy:2` | Único ponto de entrada (portas 443 e 9443), HTTPS com certificado de uma CA interna |
| `starchat.blazor` | `StarChat.Blazor` | Interface (Blazor Server + MudBlazor); o tempo real é distribuído em memória entre as sessões abertas |
| `starchat.api` | `StarChat.API` | Regras de negócio: Identity, JWT, mensagens, anexos, migrations |
| `starchat.db` | `postgres:17-alpine` | Usuários e mensagens |
| `starchat.storage` | `rustfs/rustfs` | Armazenamento de anexos compatível com S3 |
| `starchat.backup` | `docker/starchat-backup` | Backup diário automático do banco, dos anexos, da CA do Caddy e das chaves de sessão |
| — | `StarChat.Core` | DTOs e `Result<T>` compartilhados |
| — | `StarChat.Tests` | Testes de unidade (xUnit) |

Só as portas **80**, **443**, **9080** e **9443** ficam abertas na máquina (80 e 9080 = acesso por HTTP; 443 e 9443 = HTTPS); API, banco e storage ficam na rede interna do Docker.
Migrations do banco e criação do bucket de anexos são feitas sozinhas quando a API sobe.

## Instalação rápida

### O que você precisa

- **Docker** com Docker Compose (Docker Desktop no Windows/macOS ou Docker Engine no Linux).
- **Um IP fixo (ou nome) para a máquina** que vai rodar o chat, que os outros dispositivos usarão para acessá-la
  (ex.: `192.168.0.10`). Reserve esse IP no roteador, porque o certificado e os links de anexos são ligados a ele.
- Portas **80**, **443**, **9080** e **9443** liberadas no firewall da máquina.
- PowerShell para o script do passo 2 (já vem no Windows). Sem PowerShell, copie `.env.example` para `.env` e preencha à mão.

### Passo a passo

**1. Baixe o projeto**

```bash
git clone https://github.com/EnricoGollner/StarChat.git
cd StarChat
```

**2. Gere o `.env`** com segredos aleatórios (troque pelo IP da sua máquina):

```powershell
./scripts/new-env.ps1 -HostName 192.168.0.10
```

O arquivo `.env` fica só na sua máquina (está no `.gitignore`). Ele inclui a senha do administrador:
abra o `.env` e veja `ADMIN_USERNAME` e `ADMIN_PASSWORD`.

**3. Suba tudo**

```bash
docker compose up -d --build
```

Na primeira vez demora alguns minutos (build das imagens). Confira se tudo ficou saudável:

```bash
docker compose ps
```

**4. Confie no certificado** em cada dispositivo (próxima seção). Sem isso o navegador mostra um aviso
de segurança e as imagens e anexos não carregam.

**5. Acesse** `https://<IP-configurado>` (ex.: `https://192.168.0.10`), crie sua conta e converse.

### Confiar no certificado (uma vez por dispositivo)

O Caddy cria uma autoridade certificadora própria. Cada dispositivo precisa confiar nela:

1. No dispositivo, abra `https://<IP>/ca.crt` (ou `http://<IP>/ca.crt`, que funciona em qualquer `STARCHAT_HTTP_MODE`).
   O navegador avisa de certificado não confiável só neste primeiro download; aceite e baixe o arquivo `starchat-ca.crt` (é só a parte pública, sem chave privada).
2. Instale como **autoridade raiz confiável**:
   - **Windows** (PowerShell como administrador): `certutil -addstore -f "ROOT" starchat-ca.crt`
   - **Android:** Configurações > Segurança > Instalar certificado > Certificado de CA
   - **iPhone/iPad:** abra o arquivo, instale o perfil e ative em Ajustes > Geral > Sobre > Configurações de Certificado
   - **Firefox:** Configurações > Certificados > Ver certificados > Autoridades > Importar
3. Feche e abra o navegador de novo.

Alternativa na máquina do Docker: `docker compose cp starchat.proxy:/data/caddy/pki/authorities/local/root.crt ./caddy-root.crt`.

> Se o volume `caddy_data` for apagado (`docker compose down -v`), a CA é recriada e todos os dispositivos
> precisam instalar o certificado de novo.

## Usando o chat

- **Cadastro/login:** senha com no mínimo 8 caracteres, com letra minúscula e número. Após 5 tentativas erradas o
  login fica bloqueado por 5 minutos.
- **Mensagens:** chegam ao vivo para os participantes da conversa. O histórico é paginado (50 por vez) com o botão "Carregar mensagens anteriores".
- **Conversas:** o histórico anterior fica na sala **Geral**. Use **Sala** para criar uma sala pública ou restrita. Em uma sala restrita, quem a criou pode adicionar ou remover pessoas em **Participantes**. Use **Direta** para conversar em particular com uma pessoa.
- **Menções e não lidas:** use **@** no campo de mensagem para escolher alguém da conversa. A lista de conversas mostra os contadores e os atalhos **Ir para não lidas** e **Ir para menção** abrem a mensagem no histórico.
- **Fixadas e galeria:** use o alfinete para destacar uma mensagem quando tiver permissão. Na barra da conversa, **Fixadas** reúne os destaques e **Galeria** reúne mídias, arquivos e links com atalhos para as mensagens de origem.
- **Busca:** use **Buscar** para pesquisar mensagens e nomes de arquivos, sem diferenciar acentos nem maiúsculas ("nao" encontra "Não"). Filtre por autor, período ou tipo de anexo e abra um resultado para ver a mensagem no contexto.
- **Respostas:** clique na citação para ir à mensagem original. Use **Voltar às mensagens recentes** para retomar a conversa atual.
- **Edição e reações:** use o lápis para corrigir o texto de uma mensagem sua. Abra **Reagir** para escolher um emoji e clique em uma reação sua para removê-la.
- **Reconexão:** quando a conexão volta, o chat consulta o histórico para recuperar as mensagens que chegaram durante a interrupção e sincronizar o histórico carregado.
- **Emojis:** abra o seletor ao lado do campo de mensagem para buscar em português e navegar por categorias ou emojis recentes.
- **Figurinhas:** abra a aba **Figurinhas** e use **Importar** para adicionar arquivos WebP, PNG ou JPEG. Clique em uma figurinha
  para enviá-la ao chat. A coleção e os favoritos ficam salvos por conta no navegador. WebP de até 512 KB e 512 × 512 px
  mantém a animação e a transparência do arquivo.
- **GIFs:** abra a aba **GIFs** para ver os mais populares ou buscar por palavra; clique em um para enviá-lo. Requer `GIPHY_API_KEY`
  no `.env` (veja [GIFs (GIPHY)](#gifs-giphy)).
- **Imagens e GIFs:** cole (Ctrl+V) ou arraste e solte arquivos de imagem na janela do chat para anexá-los à mensagem.
- **Anexos:** até 10 por mensagem, 10 MB cada. São aceitos PNG, JPG, SVG (sem scripts), PDF, ZIP, RAR, WEBM, OGG,
  M4A, MP3 e arquivos de código-fonte. O servidor
  confere extensão, tipo MIME e o conteúdo real do arquivo. Imagens grandes são reduzidas (até 1280 px) para economizar espaço.
- **Mensagens de voz:** grave pelo botão de microfone por até 5 minutos. Ao atingir o limite, o áudio fica nos anexos
  para você revisar ou enviar. A API converte gravações e anexos de áudio para AAC/M4A com o ffmpeg já instalado no
  container. A gravação requer HTTPS para o navegador liberar o microfone. Com `STARCHAT_HTTP_MODE=serve`, quem abre
  o chat por `http://` na rede local vê a mensagem "Use o endereço https:// para gravar áudio".
- **Excluir:** cada pessoa exclui só as próprias mensagens (ícone de lixeira), e os anexos são removidos junto.
- **Online:** o chat avisa quando alguém entra ou sai.
- **Digitando:** acima do campo de mensagem aparece quem está digitando na conversa aberta, e a lista de conversas
  mostra "digitando…" nas outras. O aviso some sozinho alguns segundos depois que a pessoa para de digitar, e só quem participa da conversa o vê.
- **Notificações:** use o sino no topo da tela para escolher entre **Todas as mensagens**, **Só menções e diretas** ou
  **Desativadas**. O navegador pede permissão na primeira vez. As notificações aparecem só com o chat em segundo plano, e um
  clique abre a conversa. Requerem HTTPS, e a escolha fica salva no navegador, por conta. Para salas e conversas diretas,
  a notificação avisa que há mensagens novas, sem mostrar o texto.
- **Sessão:** o login dura 8 horas e é renovado sozinho enquanto você usa o chat.
- **Status:** no painel "Logado como", escolha **Online**, **Ausente**, **Não perturbe** ou **Invisível** e, se quiser, um texto de
  status. Depois de 5 minutos sem uso em todas as abas, você aparece como Ausente. Não perturbe silencia notificações, sons e
  chamadas; quem está Invisível não aparece na lista de conectados.
- **Sons:** escolha um som da lista (buzina, aplausos, sino...) para enviar; ele toca para quem estiver com o chat aberto quando
  a mensagem chega. Só toca o som enviado pelo seletor: digitar o texto dele (`🔔 Sino`) não toca. O navegador só libera o áudio depois de um clique ou tecla na página.
- **Perfil:** em **Editar perfil**, troque a foto, a capa e a cor de destaque. Clique em alguém na lista de conectados ou no avatar
  de uma mensagem para ver o cartão de perfil.
- **Aparência:** também em **Editar perfil**, escolha o tema (**Escuro**, **Claro** ou **Seguir o sistema**) e a cor do app.
  A escolha fica na conta e vale em qualquer dispositivo.
- **Salas:** ao criar ou editar uma sala, escolha um ícone e uma cor para ela.
- **Chamadas:** numa conversa direta, use **Ligar** para uma chamada de voz. Durante a chamada dá para ligar a câmera ou
  compartilhar a tela (um de cada vez); clique duas vezes no vídeo recebido para vê-lo em tela cheia. Uma chamada que não
  foi atendida (recusada, cancelada por quem ligou ou sem resposta em 30 s) fica registrada na conversa e conta como não lida
  para quem recebeu, que pode **Ligar de volta** por ali.
- **Canal de voz:** em uma sala, use **Voz** para entrar no canal de voz dela (até 6 pessoas). A lista de conversas mostra
  quantas pessoas estão em cada canal. Chamadas e canais de voz precisam de HTTPS para o navegador liberar o microfone.

## Administrador

O administrador pode apagar o histórico e os anexos da sala **Geral** pelo botão **Apagar Geral**, que pede confirmação.

- O **administrador principal** é definido no `.env` por `ADMIN_USERNAME` e `ADMIN_PASSWORD`; o usuário é criado quando a API sobe.
- Essas duas variáveis **só valem no primeiro boot**, enquanto ainda não existe administrador principal. Depois disso ele é
  identificado pelo papel `MasterAdmin` (e não pelo nome): alterar `ADMIN_USERNAME` ou `ADMIN_PASSWORD` no `.env` não tem mais efeito.
- O administrador principal **pode trocar o próprio nome de usuário e o de exibição** pela interface, como qualquer usuário, e não pode ser rebaixado.
- Para **promover um usuário que já existe** a administrador principal na primeira subida, coloque o nome dele em `ADMIN_USERNAME`
  e reinicie a API (`docker compose restart starchat.api`). A senha dele não é alterada.
- Quem se cadastra pela tela nunca vira administrador. O principal pode promover e rebaixar outros administradores pela interface.
- Pelo botão **Usuários** o administrador vê a lista (com busca) e pode **editar o nome de usuário e o de exibição**, **banir/desbanir** e **excluir** usuários.
  O **nome de usuário** é o login; o **nome de exibição** é o que aparece no chat (opcional no cadastro, e sem ele vale o login). O de exibição é único, sem diferenciar maiúsculas.
  Quem é banido vê um banner "WASTED / Você foi banido" na hora e depois volta para o login.
  A conta banida perde o acesso ao chat. Excluir remove a conta permanentemente e mantém as mensagens, anexos e respostas no histórico. O autor aparece como **Usuário excluído**.
  Ninguém bane ou exclui a própria conta, o administrador principal não pode ser alterado por outros, e os demais administradores
  só são alterados pelo principal.
- Deixando `ADMIN_USERNAME` em branco, nenhum administrador é criado.
- Atualizando de uma versão anterior, o usuário que ainda tem o nome de `ADMIN_USERNAME` vira o administrador principal no primeiro boot.

## Configuração (.env)

O modelo está em `.env.example`. O `new-env.ps1` preenche tudo com segredos aleatórios.

| Variável | Para quê |
|---|---|
| `STARCHAT_HOST` | IP/nome da máquina, como os dispositivos a acessam. Vira o endereço do certificado e dos links de anexos |
| `STARCHAT_HTTP_MODE` | Acesso pelas portas HTTP 80 e 9080: `serve` (padrão) atende por HTTP; `redirect` manda para HTTPS (veja [Segurança](#segurança)) |
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Banco de dados |
| `ConnectionString_Database` | String de conexão usada pela API (o host é `starchat.db`) |
| `JWT_SECRET_KEY` | Segredo de assinatura dos tokens, 32+ caracteres aleatórios. Compartilhado entre API e Blazor |
| `JWT_ISSUER`, `JWT_AUDIENCE` | Identificação do token |
| `JWT_EXPIRATION_MINUTES` | Validade do token de acesso, em minutos (opcional, padrão 15) |
| `JWT_REFRESH_TOKEN_DAYS` | Validade do refresh token, em dias (opcional, padrão 30). Enquanto ele valer, a sessão é renovada sem pedir a senha |
| `ADMIN_USERNAME`, `ADMIN_PASSWORD` | Administrador principal (opcional). Só valem no primeiro boot |
| `S3_ACCESS_KEY`, `S3_SECRET_KEY`, `S3_BUCKET_NAME` | Credenciais e bucket do storage de anexos |
| `GIPHY_API_KEY` | Chave da API do GIPHY para a aba **GIFs** (opcional). Sem ela, o chat funciona e a aba informa que o catálogo está indisponível. Veja [GIFs (GIPHY)](#gifs-giphy) |

### GIFs (GIPHY)

O catálogo de GIFs vem do [GIPHY](https://developers.giphy.com/). Cada instalação precisa da própria chave gratuita:

1. Crie uma conta em <https://developers.giphy.com/> e clique em **Create an App**, escolhendo **API** (não SDK).
2. Copie a **API Key** gerada e coloque no `.env`: `GIPHY_API_KEY=<sua-chave>`.
3. Aplique com `docker compose up -d` (a API é recriada ao detectar a mudança).

Observações:

- A chave fica só no servidor; o navegador nunca a recebe. Os GIFs enviados são baixados pelo servidor e guardados como anexos,
  então continuam disponíveis mesmo que o GIPHY saia do ar.
- Chaves novas começam em modo de testes, com limite de requisições. Para uso contínuo, peça a promoção para produção no painel do GIPHY.
- Rodando fora do Docker: `dotnet user-secrets set "Giphy:ApiKey" "<sua-chave>" --project StarChat.API`.
- A classificação de conteúdo (`Giphy:Rating`, padrão `pg`) e o idioma da busca (`Giphy:Language`, padrão `pt`) são opcionais
  e podem ser definidos como `Giphy__Rating` e `Giphy__Language` no ambiente da API.
- `new-env.ps1 -Force` gera um `.env` novo e não preserva `GIPHY_API_KEY`: recoloque a chave depois.

Se o IP da máquina mudar, suba com `./scripts/up.ps1` (Windows/PowerShell) ou `./scripts/up.sh` (Linux/macOS, opções `-H`, `-i` e `-p` equivalentes): ele detecta o IP da LAN, define `STARCHAT_HOST` só para essa execução (sobrepõe o do `.env`) e roda `docker compose up -d` (argumentos extras vão adiante, ex.: `--build`). Use `-HostName <ip-ou-nome>` para forçar um valor ou `-Interface <nome>` se houver mais de uma rede ativa. Sem o script, atualize `STARCHAT_HOST` e rode `docker compose up -d` (não precisa rebuildar): o Caddy emite o certificado para o
novo endereço e os links de anexos passam a usá-lo. A CA continua a mesma, então os dispositivos não precisam reinstalá-la.

## Dia a dia

```bash
docker compose up -d                       # iniciar (usa o STARCHAT_HOST do .env)
./scripts/up.sh                             # iniciar detectando o IP da máquina (Windows: ./scripts/up.ps1)
./scripts/up.ps1 -ComposeArgs '--build','starchat.api','starchat.blazor'   # Windows: reconstruir só API e Blazor
docker compose down                        # parar (os dados continuam nos volumes)
docker compose logs -f starchat.api        # ver logs (troque pelo serviço desejado)
docker compose ps                          # estado dos serviços
git pull && docker compose up -d --build   # atualizar para uma versão nova
```

Os dados ficam em volumes do Docker: `pg_data` (banco), `storage_data` (anexos), `caddy_data` (a CA) e `dp_keys`
(chaves de sessão do Blazor). **`docker compose down -v` apaga todos eles**, incluindo o histórico do chat. Os backups automáticos
(veja [Backup e restauração](#backup-e-restauração)) ficam fora desses volumes e não são apagados.

## Limitações conhecidas

- **Aparência:** num navegador onde a conta ainda não entrou, a tela de entrada usa o tema escuro e o tema da conta só vale depois
  de entrar. No modo **Seguir o sistema**, se o tema do sistema mudou desde a última visita, o anterior aparece por um instante.
- **Chamadas:** só as não atendidas ficam registradas na conversa; as atendidas não guardam a duração. O registro é gravado pela aba
  de quem ligou: se o servidor do Blazor reiniciar enquanto a chamada toca, ela não fica registrada. Só dá para ligar para quem está
  conectado, então não há registro de tentativa para quem estava offline. Celulares em geral não compartilham a tela.
  Se a conexão com o servidor cair, a sinalização para, mas o áudio que já estava passando continua.
- **Canal de voz:** só áudio, até 6 pessoas (cada pessoa se conecta a todas as outras; mais que isso exigiria um servidor de mídia).
  Se a conexão com uma pessoa cair, o canal tenta refazê-la sozinho (até 3 vezes, o que leva cerca de meio minuto) e só então
  avisa; depois do aviso, saia e entre de novo. Enquanto isso, o áudio dessa pessoa fica mudo.
  Quem está **Invisível** não entra no canal (a voz revelaria que está online): troque o status antes. Ficar Invisível tira a pessoa do canal.
- **Chamadas e canal de voz não usam STUN/TURN:** funcionam entre dispositivos da mesma rede local.

## Problemas comuns

| Sintoma | Causa provável e solução |
|---|---|
| Navegador alerta "conexão não segura" | Falta instalar a CA do Caddy no dispositivo (veja [Confiar no certificado](#confiar-no-certificado-uma-vez-por-dispositivo)) |
| O texto aparece, mas imagens e anexos não carregam | A porta 9443 está bloqueada no firewall, ou o `STARCHAT_HOST` não é o endereço que o dispositivo usa |
| Outro dispositivo não abre o site | Libere as portas 80, 443, 9080 e 9443 no firewall da máquina e confira se o IP é o mesmo de `STARCHAT_HOST` |
| Container reinicia ou não fica `healthy` | `docker compose logs <serviço>`. Na primeira subida a API espera o banco e o storage; aguarde 1–2 minutos |
| Erro de senha no banco depois de trocar `POSTGRES_PASSWORD` | O Postgres só aplica a senha ao criar o volume. Troque com `ALTER USER` ou recrie o volume (apaga os dados) |
| Não consigo entrar como administrador | Confira `ADMIN_USERNAME`/`ADMIN_PASSWORD` no `.env` e reinicie a API. Se o usuário já existia com outra senha, vale a senha antiga. Se o administrador principal já foi criado (ou renomeado), o `.env` é ignorado: entre com o nome e a senha atuais dele |
| Erro 429 no login | Muitas tentativas em pouco tempo (limite global de 30 por minuto). Aguarde um minuto |
| `ports are not available` na porta do banco ao subir | Outro Postgres da máquina já usa a porta publicada pelo `starchat.db`. Pare o outro ou troque a porta do host em `docker-compose.yml`; os serviços do StarChat usam a rede interna e não dependem dela |
| Chamada ou canal de voz sem microfone | Abra o chat por `https://` e permita o microfone no navegador |

## Segurança

- Segredos só no `.env` (fora do git). O histórico do repositório já foi limpo de segredos antigos.
- Pelo HTTPS (443 e 9443) tudo trafega criptografado; mensagens e avisos só são distribuídos depois de a API confirmar a operação, com a identidade lida do token pela API.
- **HTTP simples (portas 80 e 9080):** no padrão (`STARCHAT_HTTP_MODE=serve`) o chat também funciona por `http://`, para quem ainda
  não instalou a CA, mas aí login, tokens e mensagens trafegam **sem criptografia** na rede. Depois de instalar o certificado em
  todos os dispositivos, ligue o redirecionamento: `STARCHAT_HTTP_MODE=redirect` no `.env` (ou `new-env.ps1 -HttpMode redirect`)
  e `docker compose up -d starchat.proxy`. A porta 80 passa a redirecionar para `https://HOST` (mesmo caminho e query) e a 9080
  para `https://HOST:9443`, onde as URLs pré-assinadas dos anexos continuam válidas. O `http://HOST/ca.crt` segue disponível
  em qualquer modo, para instalar o certificado em dispositivos novos.
- Anexos validados no servidor; SVG com scripts, `javascript:` ou eventos `on*` é recusado.
- Downloads usam URLs pré-assinadas e temporárias do storage.
- Login com bloqueio por tentativas, senha forte e limite de requisições em login, cadastro e renovação.
- Apagar o histórico da sala Geral exige o papel `Admin` (`DELETE /api/v1/chat`).
- O projeto é pensado para uma **rede local confiável**. Para expor na internet seria preciso um domínio com
  certificado público e uma revisão de segurança própria.

## Desenvolvimento e testes

Rodar os testes (xUnit; cobrem validação de anexos, compressão de imagens, `Result`, `ChatService` e a criação do
administrador, usando SQLite em memória e storage simulado):

```bash
dotnet test StarChat.Tests
```

Para rodar a API fora do Docker, disponibilize o `ffmpeg` no `PATH` ou aponte `FFMPEG_PATH` para o executável.
O CI instala o `ffmpeg` antes de executar os testes, incluindo os de conversão de áudio.

Estrutura:

```
StarChat.API/      API (controllers, serviços, EF Core + migrations, S3)
StarChat.Blazor/   Interface Blazor Server, barramento de eventos em memória e serviços de chat/autenticação
StarChat.Core/     DTOs e tipos compartilhados
StarChat.Tests/    Testes de unidade
Caddyfile          Configuração do proxy (HTTPS, /ca.crt)
docker-compose.yml Serviços e volumes
scripts/           new-env.ps1 (gera o .env)
```

Observações:

- `docker compose up` carrega também o `docker-compose.override.yml`, que roda API e Blazor em modo *Development*.
  Para rodar como produção, use `docker compose -f docker-compose.yml up -d --build`.
- Fora do Docker, informe os mesmos valores do `.env` com `dotnet user-secrets` nos projetos API e Blazor
  (`Jwt:SecretKey`, `Jwt:Issuer`, `Jwt:Audience`; na API também `ConnectionStrings:Database`, `AWS:S3:*` e,
  opcionalmente, `Admin:UserName`/`Admin:Password`). Será preciso ter PostgreSQL e um storage S3 acessíveis.
- Imagens são comprimidas com SkiaSharp (licença permissiva).
- No `up.ps1`, argumentos para o `docker compose` vão em `-ComposeArgs`: `./scripts/up.ps1 --build` não funciona (o script
  trata `--build` como nome do host).
- A API aplica as migrações ao iniciar. Se ela reiniciar em loop com "pending model changes", há mudança de modelo sem
  migração: rode `dotnet ef migrations add <Nome>` em `StarChat.API`.

## Backup e restauração

O serviço `starchat.backup` sobe junto com o chat e faz um backup por dia, às 03:00 (horário de Brasília) por padrão.
Cada backup é uma pasta com:

| Arquivo | Conteúdo | Sem ele... |
|---|---|---|
| `database.dump` | Banco inteiro (usuários, mensagens, conversas) | perde-se todo o histórico |
| `storage.tar.gz` | Anexos, figurinhas e áudios | as mensagens ficam sem os arquivos |
| `caddy.tar.gz` | CA interna e certificados do Caddy | todos os dispositivos precisam instalar o certificado de novo |
| `dataprotection.tar.gz` | Chaves de sessão do Blazor | todos os usuários precisam entrar de novo |
| `SHA256SUMS` | Somas de verificação | a restauração não tem como detectar um arquivo corrompido |

Os backups ficam em `BACKUP_DIR` (padrão: pasta `backups/` do projeto), em `daily/` (os 7 mais recentes) e `weekly/`
(um por semana, os 4 mais recentes). Configure no `.env` (veja o `.env.example`) e aplique com `docker compose up -d`:

- **`BACKUP_DIR`**: aponte para **outro disco** (HD externo ou NAS, ex.: `D:/StarChatBackups`). Um backup no mesmo disco
  não sobrevive a uma falha do disco.
- **`BACKUP_TIME`** e **`BACKUP_TIMEZONE`**: horário diário (`HH:MM`) e fuso.
- **`BACKUP_KEEP_DAILY`** e **`BACKUP_KEEP_WEEKLY`**: quantos manter (`0` desativa os semanais).

> Os backups contêm todas as mensagens e anexos. Restrinja o acesso à pasta de destino.

**Acompanhar:**

```bash
docker compose ps starchat.backup                                   # "unhealthy" = o último backup falhou ou tem mais de 26 h
docker compose logs starchat.backup                                 # resultado de cada backup e horário do próximo
docker compose exec starchat.backup starchat-backup list            # backups disponíveis
docker compose exec starchat.backup starchat-backup run             # faz um backup agora
```

**Restaurar** (o chat fica fora do ar durante o processo):

```powershell
./scripts/restore.ps1                                # lista os backups
./scripts/restore.ps1 daily/2026-12-15_030000        # restaura (pede para digitar RESTAURAR)
```

No Linux/macOS: `./scripts/restore.sh` (com `--yes` para não pedir confirmação). O script para o chat, confere o
`SHA256SUMS`, salva o estado atual em `pre-restore/` (para desfazer, restaure esse backup), substitui banco e arquivos
e sobe tudo de novo. Se o backup for de uma versão anterior, a API aplica as migrations pendentes ao subir.
Para levar o chat para outra máquina, copie a pasta do backup para o `BACKUP_DIR` da máquina nova, use o `.env` da
máquina antiga (trocando só o `STARCHAT_HOST`, se o IP mudar) e restaure.

**Teste a restauração de vez em quando.** Um backup que nunca foi restaurado não garante nada. Os anexos são copiados
com o storage em funcionamento: um arquivo enviado exatamente durante a cópia pode ficar incompleto naquele backup.

## Rotação de segredos

`./scripts/new-env.ps1 -HostName <ip> -Force` gera um `.env` novo. Como o Postgres só aplica
`POSTGRES_PASSWORD` ao criar o volume, em um banco existente troque a senha com `ALTER USER` (ou recrie o volume, o
que apaga os dados). Trocar `JWT_SECRET_KEY` desloga todos os usuários.

## Licença

Veja `LICENSE.txt`.
