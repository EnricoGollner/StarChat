# Plano de melhorias estilo Discord

Registro do que foi planejado, do que já foi feito e do que falta. Atualizado em 2026-12-16 (chamadas, canal de voz por sala e tema claro/escuro).

Contexto: StarChat é um chat em grupo na LAN (Blazor Server + API .NET + PostgreSQL + storage S3, atrás do Caddy com HTTPS interno). O `ChatEventBus` (em memória, singleton) distribui eventos entre circuitos; a API valida e grava, o Blazor só publica no barramento depois da confirmação da API.

## Estado atual

| Fase | Item | Estado |
|---|---|---|
| 1 | Foto de perfil (avatar) | Feito (commit `e08c6d2`) |
| 1 | Status e presença (Online, Ausente, Não perturbe, Invisível, texto de status) | Feito (commit `c481592`) |
| 1 | Sons enviáveis (lista fixa, tocam ao chegar) | Feito (commit `c481592`) |
| 1 | Banner e cor de destaque do perfil + cartão de perfil | Feito (commit `c481592`) |
| 1 | Tema por usuário (claro/escuro e cor de destaque) | Feito (fatia 3); tela do chat no tema claro ainda não vista |
| 1 | Ícone e cor das salas | Feito (fatia 4) |
| 2 | Chat estilo Discord | Feito (conferido no código em 2026-12-16) |
| 3 | Chamada de voz 1:1 | Implementada; falta testar entre dois dispositivos |
| 4 | Tela e câmera | Implementada; falta testar entre dois dispositivos |
| 5 | Canal de voz por sala (mesh) | Implementado; falta testar entre dispositivos |

Tudo o que está neste plano já foi commitado (último commit: `871ec1a`, chamadas e canal de voz), inclusive as migrações.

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

### Fatia 3: tema por usuário (feita em 2026-12-15 e 2026-12-16)
- Cor de destaque do app por usuário, guardada no `localStorage` (vale só naquele navegador). `AppThemeState` (escopo do circuito) + `wwwroot/js/appTheme.js`; o seletor fica em `EditProfileDialog` ("Cor do app").
- Tema **Escuro** (padrão), **Claro** ou **Seguir o sistema**, no mesmo diálogo e também só naquele navegador (`starchat.appTheme` no `localStorage`). No modo do sistema, o app acompanha a troca na hora (`matchMedia`).
- Como funciona: os dois temas passam ao `MudThemeProvider` como `PaletteLight` (o `MainLayout` troca a paleta inteira, sem usar o modo escuro do MudBlazor). O CSS próprio já usava as variáveis `--mud-palette-*`; o que dependia do fundo escuro usa `--app-tint` e `--app-float-shadow`, definidas em `css/animations.css` conforme o `data-theme` que o `appTheme.js` marca no `<html>`.
- Ficam escuros de propósito nos dois temas: visualizador de mídia, fundo de vídeo e as telas de banido/excluído.
- Conferido no navegador: tela de login nos dois temas e a troca ao vivo no modo do sistema. **Falta ver a tela do chat e os diálogos no tema claro** (precisa estar logado).
- Detalhe: o tema é lido só depois da primeira renderização, então quem usa o tema claro vê um breve flash do escuro ao abrir. A logo (imagem) tem o texto lilás claro, com pouco contraste no fundo branco.
- Se quiser a aparência valendo em qualquer dispositivo, guardar no perfil (banco).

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

### Fase 2: chat estilo Discord (feita)
Conferido no código em 2026-12-16: reações, editar/apagar, fixadas, respostas, threads, encaminhar, silenciar, notificações, menções com destaque e notificação, contadores de não lidas, pré-visualização de links e busca. A busca usa `LIKE` (sem full-text e sensível a acentos: "nao" não acha "não"); trocar só se incomodar.

### Fase 3: chamada de voz 1:1 (implementada em 2026-12-16)
- Botão "Ligar" no cabeçalho da conversa direta. `CallRegistry` (singleton em memória) guarda o estado e repassa SDP/ICE; `ChatService.Calls.cs` confirma a conversa direta e o bloqueio na API; UI em `CallPanel.razor`; WebRTC em `wwwroot/js/chatCall.js` (sem STUN/TURN).
- Atender, recusar, cancelar, desistir após 30 s, ocupado, Não perturbe e invisível recusam, mudo, indicador de fala, duração. Encerra ao sair do chat, ser banido/desconectado ou bloquear.
- Testes: `CallRegistryTests.cs`. A negociação e o áudio do `chatCall.js` foram verificados em um harness local com duas janelas e tom sintético.
- **Falta testar no app, entre dois dispositivos reais** (HTTPS com a CA do Caddy): microfone real, toque, atender/recusar, queda de aba. Se o circuito SignalR cair, a sinalização para, mas o áudio continua.
- Não há registro de chamadas perdidas na conversa (só o aviso na hora).

### Fase 4: tela e câmera (implementada em 2026-12-16)
- Botões de câmera e de compartilhar tela na barra da chamada; vídeo na própria barra (duplo clique no recebido abre em tela cheia).
- Uma faixa de vídeo negociada junto com o áudio e trocada com `replaceTrack`: **câmera ou tela, uma de cada vez**. O áudio da tela é misturado ao microfone (Chrome/Edge); o áudio do sistema inteiro é excluído para não gerar eco.
- Os cliques são tratados direto em `chatCall.js`, porque compartilhar a tela exige o clique do usuário no navegador. Celulares em geral não compartilham a tela.
- Vídeo verificado no harness local com mídia sintética. **Falta testar no app com câmera e tela reais**, inclusive a aparência da barra.

### Fase 5: canal de voz por sala (implementado em 2026-12-16)
- Botão "Voz" no cabeçalho de salas (públicas e restritas, inclusive a Geral; conversas diretas não têm). Mostra quantos estão no canal e, no tooltip, quem. A lista de conversas mostra um fone com o número de pessoas.
- `VoiceRoomRegistry` (singleton em memória) guarda quem está em cada canal e repassa SDP/ICE só entre abas do mesmo canal; `ChatService.Voice.cs` confirma na API que a pessoa enxerga a sala; UI em `VoicePanel.razor` (barra no canto inferior direito); WebRTC em `wwwroot/js/chatVoice.js`.
- Mesh: uma conexão por participante, **até 6 pessoas** (`MaxParticipants`). Quem entra oferece a conexão a quem já estava; quem estava só responde, então não há ofertas cruzadas. Só áudio (sem câmera nem tela no canal).
- Mudo visível para todos, indicador de fala por pessoa. Uma pessoa fica em um canal só e por uma aba só: entrar em outra sala ou por outra aba tira a entrada anterior.
- Sai do canal ao: sair do chat ou fechar a aba, ser banido/desconectado, sair da sala, ser removido dos participantes, a sala ser excluída, atender uma chamada 1:1. Não dá para ligar estando no canal, nem entrar no canal durante uma chamada.
- Testes: `VoiceRoomRegistryTests.cs`. A negociação do `chatVoice.js` foi verificada em um harness local com três abas e tom sintético (conectar, sair, mudo, reentrar).
- **Falta testar no app, entre dispositivos reais**, e ouvir a qualidade com 4 a 6 pessoas.
- Limites conhecidos: quem está invisível aparece no canal se entrar nele. Perder o acesso à sala por outro caminho além dos listados acima (ex.: a sala mudar de pública para restrita) não tira a pessoa do canal na hora. Se uma conexão entre duas pessoas falhar, aparece um aviso, mas não há nova tentativa automática (sair e entrar de novo resolve).

### Fora de escopo por ora
Servidores/guilds com cargos e permissões granulares, bots, E2EE, SFU para canais com mais de 6 pessoas.

## Como subir o app para testar

```powershell
./scripts/up.ps1 -ComposeArgs '--build','starchat.api','starchat.blazor'
```

Atenção: `./scripts/up.ps1 --build ...` não funciona (o script trata `--build` como nome do host). Use `-ComposeArgs`. O app fica em `https://<STARCHAT_HOST do .env>` (hoje `192.168.172.46`), e a CA do Caddy precisa estar confiada no dispositivo (ver README). A API aplica as migrações ao iniciar; se entrar em loop com "pending model changes", há alteração de modelo sem migração (rodar `dotnet ef migrations add` em `StarChat.API`).

Testes: `dotnet test StarChat.slnx` (430 passando no último teste).

## Lições da sessão
- O `ChatEventBus` e os `partial class ChatService` seguem o padrão de arquivos `ChatService.<Assunto>.cs`; mantive esse padrão.
- Sempre atualizar `MaintenanceService` quando um novo arquivo for guardado no storage, senão a limpeza de órfãos o apaga.
- Evitar enviar mensagens de teste na sala real durante testes no navegador: a sessão aberta é do usuário.
