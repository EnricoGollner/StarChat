# Plano de melhorias estilo Discord

Registro do que foi planejado, do que já foi feito e do que falta. Atualizado em 2026-12-15 (itens menores concluídos).

Contexto: StarChat é um chat em grupo na LAN (Blazor Server + API .NET + PostgreSQL + storage S3, atrás do Caddy com HTTPS interno). O `ChatEventBus` (em memória, singleton) distribui eventos entre circuitos; a API valida e grava, o Blazor só publica no barramento depois da confirmação da API.

## Estado atual

| Fase | Item | Estado |
|---|---|---|
| 1 | Foto de perfil (avatar) | Feito (commit `e08c6d2`) |
| 1 | Status e presença (Online, Ausente, Não perturbe, Invisível, texto de status) | Feito (commit `c481592`) |
| 1 | Sons enviáveis (lista fixa, tocam ao chegar) | Feito (commit `c481592`) |
| 1 | Banner e cor de destaque do perfil + cartão de perfil | Feito (commit `c481592`) |
| 1 | Tema por usuário (claro/escuro e cor de destaque) | Cor de destaque feita (fatia 3); claro/escuro **falta** |
| 1 | Ícone e cor das salas | Feito (fatia 4) |
| 2 | Chat estilo Discord | Parcialmente existente por outras frentes (ver abaixo) |
| 3 | Chamada de voz 1:1 | Não iniciado |
| 4 | Tela e câmera | Não iniciado |
| 5 | Canal de voz por sala (mesh) | Não iniciado, opcional |

Importante antes de continuar: há alterações de outra frente de trabalho no mesmo repositório (miniaturas, silenciar conversas, encaminhar, convites de sala, threads, limites de taxa). O `git status` mistura tudo. Separe por assunto antes de commitar. As migrações novas (`AddUserStatus`, `AddProfileBannerAndAccent` e as das outras frentes) ainda não foram commitadas.

## O que foi feito nesta sessão

### Status e presença
- `UserStatus` (Online=0, Away=1, DoNotDisturb=2, Invisible=3; valores gravados no banco, não reordenar) em `StarChat.Core/Data/DTOs/Authentication/UserStatus.cs`.
- `ApplicationUser.Status` e `StatusText` (até 80 caracteres). Migração `AddUserStatus`.
- `PUT api/v1/profile/status` em `ProfileController` (outra frente trocou o limitador para `ProfileStatusRateLimit`).
- `ChatEventBus`: `SetStatus`, `SetSessionIdle`, evento `StatusChanged`. Ausente automático só quando todas as abas do usuário estão paradas; não sobrescreve Não perturbe nem Invisível. Entrar/sair do modo invisível gera o aviso de "entrou/saiu do chat".
- `ChatService.Status.cs`: `SetStatusAsync`, `SetIdle`, `CurrentPresence`. `ConnectedUsers` esconde invisíveis (exceto o próprio).
- Inatividade de 5 minutos detectada por `wwwroot/js/chatPresence.js`.
- Não perturbe silencia as notificações do navegador (`Chat.Notifications.cs`) e os sons.
- UI em `Chat.razor` (menu de status e campo de texto no painel "Logado como", ponto colorido na lista de conectados) e `Chat.Status.cs`.
- Testes: `ChatStatusTests.cs`.

### Sons da lista fixa
- `StarChat.Core/Sounds/SoundCatalog.cs`: 10 sons (Buzina, Aplausos, Ba dum tss, Sino, Alerta, Moeda, Erro, Vitória, Pop, Sirene).
- Enviado como mensagem de texto comum (`🔔 Sino`), sem campo novo no banco. Tocar ao chegar: `Chat.Sounds.cs` (`PlayMessageSoundAsync`, chamado em `OnMessageReceived`). Histórico nunca toca.
- Sons sintetizados com Web Audio em `wwwroot/js/chatSounds.js` (sem arquivos de áudio). Intervalo mínimo de 1,5 s entre sons; silenciar fica no `localStorage`.
- Limite conhecido: digitar o texto exato de um som também o dispara. Se quiser impedir, criar campo próprio na mensagem.
- O navegador só libera áudio depois de um clique/tecla do usuário na página.
- Testes: `SoundCatalogTests.cs`. A qualidade do áudio ainda não foi ouvida por ninguém.

### Banner e cor de perfil
- `ApplicationUser.BannerKey` e `AccentColor` (`#RRGGBB`). Migração `AddProfileBannerAndAccent` (só as duas colunas).
- `ProfileCardService` / `IProfileCardService`; `Compressor.CropCover` (3:1, 900x300, JPEG) em `ImageCompressor.cs`; `MaintenanceService` agora considera `BannerKey` para não apagar capas como órfãs.
- Endpoints: `GET profile/{id}`, `PUT/DELETE profile/banner`, `PUT profile/accent-color`.
- Blazor: `ChatService.ProfileCard.cs`, `ProfileCardDialog` (abre ao clicar num usuário da lista de conectados), seção de capa e cor em `EditProfileDialog`.
- Testes: `ProfileCardServiceTests.cs`.
- Não testado no navegador: envio de capa e troca de cor (alteraria o perfil real). O cartão e a tela de edição foram vistos abrindo.
- Detalhe visual: sem cor definida, o seletor mostra roxo (#7C4DFF) mas a prévia usa a cor padrão do app.

## O que falta fazer

### Fatia 3: tema por usuário (parcial, feita em 2026-12-15, não testada no navegador)
- Feita: cor de destaque do app por usuário, guardada no `localStorage` (vale só naquele navegador). `AppThemeState` (escopo do circuito) + `wwwroot/js/appTheme.js`; o `MainLayout` reaplica a cor primária do `MudThemeProvider`; o seletor fica em `EditProfileDialog` ("Cor do app").
- Falta: tema claro/escuro. O app só tem tema escuro e CSS próprio com cores fixas; um tema claro exige revisar o CSS. Se quiser a cor valendo em qualquer dispositivo, guardar no perfil (banco).
- Detalhe: a cor é lida só depois da primeira renderização, então pode haver um breve flash da cor padrão ao abrir.

### Fatia 4: ícone e cor das salas (feita em 2026-12-15, não testada no navegador)
- `ChatConversation.Icon` (chave de uma lista fixa, `RoomAppearance.Icons`) e `Color` (#RRGGBB); migração `AddRoomIconAndColor`. `PUT conversations/{id}` aceita `Icon` e `Color`; valores inválidos voltam ao padrão. Conversas diretas nunca têm.
- `EditRoomDialog` ganhou seletor de ícone e cor; a lista de conversas e o cabeçalho da sala usam `RoomIcons`.
- Também no diálogo de criar sala (`CreateRoomDTO.Icon/Color`), com o componente compartilhado `RoomAppearancePicker`.
- Testes: `RoomAppearanceTests.cs` (407 passando).

### Melhorias menores
Feitas (2026-12-15, não testadas no navegador; build e 399 testes passando):
- Abrir o cartão de perfil ao clicar no avatar nas mensagens (`UserAvatar.OnClick`, `ShowProfileCardAsync(userId, nome)`). Como o cartão carrega por id, isso também mostra capa e cor de quem está offline.
- Cor padrão do seletor alinhada à do app (`#F4775A`).

- Ponto de status sobre o avatar (`UserAvatar.StatusClass`/`StatusTitle`), usado na lista de conectados e nas conversas diretas. Nos avatares das mensagens não foi aplicado, para não quebrar o layout do `MudChat`.

Faltam: nenhum item menor.

### Fase 2: chat estilo Discord
Já existem (feitos por outras frentes, conferir no código): reações, editar/apagar, fixadas, respostas, threads, encaminhar, silenciar conversa, notificações, busca. Verificar o que ainda falta de: menções com destaque e notificação, marcação de não lidas com contador, pré-visualização de links (cuidado com SSRF), busca full-text no Postgres.

### Fase 3: chamada de voz 1:1 (maior risco técnico)
- WebRTC; o Blazor Server serve só para sinalização (SDP/ICE) pelo `ChatEventBus` ou um hub SignalR dedicado. A mídia não passa pelo servidor.
- HTTPS interno do Caddy já resolve o contexto seguro exigido por `getUserMedia`. Na LAN não precisa de TURN, STUN é opcional.
- Passos: módulo JS de WebRTC via `IJSRuntime`; estado da chamada em memória (como o `TypingTracker`); UI de chamada (tocando, aceitar, recusar, ocupado); mute e indicador de fala (Web Audio).
- Riscos: se o circuito SignalR cair a sinalização para (a mídia continua); testar entre dois dispositivos reais com a CA do Caddy instalada.

### Fase 4: tela e câmera
- Reaproveita a conexão da fase 3 adicionando tracks de vídeo (`getDisplayMedia`, `getUserMedia`).
- Áudio do sistema só funciona bem em Chrome/Edge.

### Fase 5 (opcional): canal de voz por sala
- Mesh de até ~4 a 6 pessoas; acima disso só um SFU resolve. Só fazer se a fase 3 estiver estável e o uso pedir.

### Fora de escopo por ora
Servidores/guilds com cargos e permissões granulares, bots, E2EE, SFU para chamadas grandes.

## Como subir o app para testar

```powershell
./scripts/up.ps1 -ComposeArgs '--build','starchat.api','starchat.blazor'
```

Atenção: `./scripts/up.ps1 --build ...` não funciona (o script trata `--build` como nome do host). Use `-ComposeArgs`. O app fica em `https://<STARCHAT_HOST do .env>` (hoje `192.168.172.46`), e a CA do Caddy precisa estar confiada no dispositivo (ver README). A API aplica as migrações ao iniciar; se entrar em loop com "pending model changes", há alteração de modelo sem migração (rodar `dotnet ef migrations add` em `StarChat.API`).

Testes: `dotnet test StarChat.slnx` (399 passando no último teste).

## Lições da sessão
- O `ChatEventBus` e os `partial class ChatService` seguem o padrão de arquivos `ChatService.<Assunto>.cs`; mantive esse padrão.
- Sempre atualizar `MaintenanceService` quando um novo arquivo for guardado no storage, senão a limpeza de órfãos o apaga.
- Evitar enviar mensagens de teste na sala real durante testes no navegador: a sessão aberta é do usuário.
