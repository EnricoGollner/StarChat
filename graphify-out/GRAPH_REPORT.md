# Graph Report - StarChat  (2026-11-27)

## Corpus Check
- 203 files · ~125,754 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 19 file(s) not represented in the graph (top: .css 8, (none) 6, .example 1)

## Summary
- 2125 nodes · 5589 edges · 114 communities (88 shown, 26 thin omitted)
- Extraction: 92% EXTRACTED · 8% INFERRED · 0% AMBIGUOUS · INFERRED: 424 edges (avg confidence: 0.84)
- Token cost: 0 input · 0 output

## Community Hubs (Navigation)
- Persistência EF Core e Identity
- Controllers e Autorização HTTP
- Utilitários de Teste e Contexto HTTP
- Serviço de Autenticação
- Estado Blazor e Chat em Tempo Real
- Infra de Processo e Exceções
- Serviços e Dados da API
- Telas de Autenticação Blazor
- Refresh Tokens
- Agentes e Regras de Negócio (docs)
- Picker de Mídia e Figurinhas
- Consulta de Mensagens do Chat
- Administração de Usuários
- Gravação e Clipboard de Imagens
- Serviços de Background e Testes
- Community 15
- Community 16
- Community 17
- Community 18
- Community 19
- Community 21
- Community 22
- Community 23
- Community 24
- Community 25
- Community 26
- Community 27
- Community 28
- Community 29
- Community 30
- Community 31
- Community 32
- Community 33
- Community 34
- Community 35
- Community 36
- Community 37
- Community 38
- Community 40
- Community 41
- Community 42
- Community 43
- Community 44
- Community 45
- Community 46
- Community 47
- Community 48
- Community 49
- Community 50
- Community 51
- Community 52
- Community 53
- Community 54
- Community 55
- Community 56
- Community 57
- Community 58
- Community 59
- Community 60
- Community 61
- Community 62
- Community 63
- Community 64
- Community 65
- Community 66
- Community 67
- Community 68
- Community 69
- Community 70
- Community 71
- Community 72
- Community 73
- Community 74
- Community 75
- Community 76
- Community 77
- Community 78
- Community 79
- Community 80
- Community 81
- Community 82
- Community 83
- Community 84
- Community 85
- Community 86
- Community 87
- Community 88
- Community 89
- Community 90
- Community 91
- Community 92
- Community 93
- Community 94
- Community 96
- Community 97
- Community 98
- Community 99
- Community 100
- Community 101
- Community 102
- Community 104
- Community 106
- Community 107
- Community 111
- Community 112

## God Nodes (most connected - your core abstractions)
1. `Chat` - 104 edges
2. `Result` - 102 edges
3. `ApplicationUser` - 71 edges
4. `AppDBContext` - 57 edges
5. `ChatService` - 57 edges
6. `APIResponse` - 51 edges
7. `ChatMediaPicker` - 49 edges
8. `StarChat.Core` - 49 edges
9. `ChatServiceTests` - 40 edges
10. `ManageUsersDialog` - 37 edges

## Surprising Connections (you probably didn't know these)
- `UNICODE License V3 (dados Emoji)` --semantically_similar_to--> `LICENSE.txt (MIT License)`  [INFERRED] [semantically similar]
  StarChat.Blazor/Data/Emojis/UNICODE-LICENSE.txt → LICENSE.txt
- `ChatServiceTests` --references--> `AppDBContext`  [EXTRACTED]
  StarChat.Tests/Services/ChatServiceTests.cs → StarChat.API/Data/AppDBContext.cs
- `StickerServiceTests` --references--> `AppDBContext`  [EXTRACTED]
  StarChat.Tests/Services/StickerServiceTests.cs → StarChat.API/Data/AppDBContext.cs
- `ChatServiceTests` --references--> `ChatService`  [EXTRACTED]
  StarChat.Tests/Services/ChatServiceTests.cs → StarChat.API/Services/ChatService.cs
- `ChatServiceTests` --references--> `IFileStorageService`  [EXTRACTED]
  StarChat.Tests/Services/ChatServiceTests.cs → StarChat.API/Services/Interfaces/IFileStorageService.cs

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Time de agentes StarChat (orquestracao)** — claude_agents_cto, claude_agents_backend_engineer, claude_agents_frontend_engineer, claude_agents_infrastructure_engineer, claude_agents_product_manager, claude_agents_code_reviewer [INFERRED 0.85]
- **Stack de execucao do chat na LAN** — readme_starchat_caddy_proxy, readme_starchat_blazor_server, readme_starchat_api, readme_starchat_postgresql, readme_starchat_rustfs_s3 [EXTRACTED 1.00]
- **Pipeline de validacao e processamento de anexos** — readme_starchat_attachments, readme_starchat_ffmpeg, readme_starchat_skiasharp, claude_agents_backend_engineer_attachment_rules, claude_agents_code_reviewer_attachment_rules [INFERRED 0.75]

## Communities (114 total, 26 thin omitted)

### Community 0 - "Persistência EF Core e Identity"
Cohesion: 0.05
Nodes (20): AppDBContext, ChatAttachments, ChatMessages, PasswordResetTokens, RefreshTokens, UserStickers, ApplicationUser, DisplayName (+12 more)

### Community 1 - "Controllers e Autorização HTTP"
Cohesion: 0.05
Nodes (22): AuthenticationController, UsersController, CurrentUserId, DependencyInjectionJWT, DependencyInjectionSwagger, AuthenticateService, IAuthenticateService, AppClaims (+14 more)

### Community 2 - "Utilitários de Teste e Contexto HTTP"
Cohesion: 0.07
Nodes (11): ChatMessageRateLimitPolicy, OnRejected, ClientIp, FileValidator, SignatureMatcher, JWTParser, ValidationErrorResponse, Errors (+3 more)

### Community 3 - "Serviço de Autenticação"
Cohesion: 0.06
Nodes (16): IUserAdminService, PasswordResetService, Lifetime, UserProfileUpdater, IAuthRepository, ConnectedUsers, PasswordResetLinkDTO, ExpiresAt (+8 more)

### Community 4 - "Estado Blazor e Chat em Tempo Real"
Cohesion: 0.05
Nodes (18): Chat, ClipboardImage, AuthService, AuthStateProvider, BrowserTimeZone, Id, Offset, CanChangeReply (+10 more)

### Community 5 - "Infra de Processo e Exceções"
Cohesion: 0.05
Nodes (15): AudioTranscoder, FfmpegPath, TranscodedAudio, Compressor, OnInitialized, PageTitle, SavedFileReferenceDTO, FileName (+7 more)

### Community 6 - "Serviços e Dados da API"
Cohesion: 0.16
Nodes (8): StarChat.API.Services, StarChat.Data, StarChat.API.Data.Entities.Chat, StarChat.Core, StarChat.API.Services.Interfaces, StarChat.Tests.Services, StarChat.API.Data.Entities, StarChat.API.Data

### Community 7 - "Telas de Autenticação Blazor"
Cohesion: 0.13
Nodes (13): StarChat.Blazor.Services, StarChat.Blazor.Components.Pages.Authentication.Token, StarChat.Blazor.Components.Pages.Chat.Dialogs, StarChat.Core.Data.DTOs.Authentication, StarChat.Blazor.Components.Pages.Authentication, StarChat.Blazor.Data.Entity, StarChat.Blazor.Components.Pages.Chat, Microsoft.AspNetCore.Components.Authorization (+5 more)

### Community 8 - "Refresh Tokens"
Cohesion: 0.09
Nodes (15): RefreshToken, CreatedAt, ExpiresAt, Id, ReplacedByHash, RevokedAt, SessionVersion, TokenHash (+7 more)

### Community 9 - "Agentes e Regras de Negócio (docs)"
Cohesion: 0.08
Nodes (41): Agente backend-engineer, AttachmentRules (validacao de anexos), Migrations EF Core, Result (retorno de erro sem excecao), StarChat.Tests (xUnit), Agente code-reviewer, AppRoles e AppClaims, AttachmentRules (revisao de upload) (+33 more)

### Community 10 - "Picker de Mídia e Figurinhas"
Cohesion: 0.07
Nodes (13): ChatMediaPicker, ActionsDisabled, ChatService, ComposerId, Disabled, JS, MaxMessageLength, Navigation (+5 more)

### Community 12 - "Administração de Usuários"
Cohesion: 0.08
Nodes (17): ManageUsersDialog, AuthStateProvider, ChatService, DialogService, Filtered, IsSelfMaster, MudDialog, Navigation (+9 more)

### Community 13 - "Gravação e Clipboard de Imagens"
Cohesion: 0.08
Nodes (13): RecordingResult, IBrowserFile, AttachmentUploadDialog, HasError, Initial, MudDialog, UploadAttachment, Bytes (+5 more)

### Community 14 - "Serviços de Background e Testes"
Cohesion: 0.13
Nodes (4): StoredFile, MaintenanceService, Interval, MaintenanceServiceTests

### Community 15 - "Community 15"
Cohesion: 0.07
Nodes (15): EditProfileDialog, AuthService, CurrentDisplayName, CurrentUserName, MudDialog, EditUserDialog, MudDialog, User (+7 more)

### Community 16 - "Community 16"
Cohesion: 0.07
Nodes (32): AWSSDK.Extensions.NETCore.Setup (4.1.0), AWSSDK.S3 (4.1.0), Microsoft.AspNetCore.Authentication.JwtBearer (10.0.2), Microsoft.AspNetCore.Identity.EntityFrameworkCore (10.0.2), Microsoft.EntityFrameworkCore.Design (10.0.2), Microsoft.EntityFrameworkCore.Sqlite (10.0.2), Microsoft.EntityFrameworkCore.Tools (10.0.2), Microsoft.NET.Test.Sdk (17.14.1) (+24 more)

### Community 17 - "Community 17"
Cohesion: 0.11
Nodes (13): UserSticker, ContentType, CreatedAt, Favorite, Id, Name, Size, StorageKey (+5 more)

### Community 18 - "Community 18"
Cohesion: 0.09
Nodes (7): AddDisplayName, NormalizedDisplayNameUniqueIndex, AddAudioMetadata, AddStickerMessages, AddChatMessageReplies, AddSessionVersion, PreserveMessagesWhenUserDeleted

### Community 19 - "Community 19"
Cohesion: 0.14
Nodes (4): UserAdminService, APIResponse, Data, Message

### Community 21 - "Community 21"
Cohesion: 0.11
Nodes (4): ChatService, IsConnected, UpdateStickerFavoriteDTO, Favorite

### Community 22 - "Community 22"
Cohesion: 0.10
Nodes (11): GiphyCatalogService, Settings, GiphySettings, ApiKey, Language, Rating, GifDTO, GifPageDTO (+3 more)

### Community 23 - "Community 23"
Cohesion: 0.12
Nodes (6): AudioPlayer, Attachment, DurationSeconds, JS, OnError, PlayedBars

### Community 24 - "Community 24"
Cohesion: 0.07
Nodes (27): AudioPlayer, AudioRecorderButton, ChatMediaPicker, MudAvatar, MudChat, MudChatBubble, MudChatHeader, MudGrid (+19 more)

### Community 25 - "Community 25"
Cohesion: 0.16
Nodes (6): APIAuthenticationStateProvider, ClientInfo, IpAddress, BlazorAuthFlowTests, FakeNavigationManager, StubHttpMessageHandler

### Community 27 - "Community 27"
Cohesion: 0.17
Nodes (5): StarChat.Core.Data.DTOs, StarChat.Core.Data.DTOs.Chat, StarChat.API.Controllers, StarChat.API.Services.Gifs, Microsoft.AspNetCore.Authorization

### Community 28 - "Community 28"
Cohesion: 0.12
Nodes (13): ChatMessageReferenceDTO, ChatMessageAttachmentResponseDTO, ContentType, DurationMs, Id, Name, PresignedURL, Size (+5 more)

### Community 29 - "Community 29"
Cohesion: 0.08
Nodes (24): commandName, environmentVariables, launchBrowser, launchUrl, publishAllPorts, useSSL, ASPNETCORE_ENVIRONMENT, ASPNETCORE_HTTP_PORTS (+16 more)

### Community 30 - "Community 30"
Cohesion: 0.08
Nodes (24): commandName, environmentVariables, launchBrowser, launchUrl, publishAllPorts, useSSL, ASPNETCORE_ENVIRONMENT, ASPNETCORE_HTTP_PORTS (+16 more)

### Community 31 - "Community 31"
Cohesion: 0.15
Nodes (8): AudioRecorderButton, CurrentFileCount, Disabled, JS, OnRecorded, OnRecordingChanged, RecorderSupport, Snackbar

### Community 32 - "Community 32"
Cohesion: 0.15
Nodes (8): ChatEventBus, UserDTO, DisplayName, Expiration, Id, IsAdmin, Token, UserName

### Community 33 - "Community 33"
Cohesion: 0.11
Nodes (11): MediaViewerDialog, Attachments, InitialIndex, IsZoomed, JSRuntime, MudDialog, OnImageError, PanX (+3 more)

### Community 34 - "Community 34"
Cohesion: 0.09
Nodes (14): Register, AuthService, ConfirmPasswordIcon, ConfirmPasswordInput, Navigation, PasswordIcon, PasswordInput, Snackbar (+6 more)

### Community 35 - "Community 35"
Cohesion: 0.09
Nodes (18): ChatMessage, Attachments, DisplayName, Id, IsSticker, ReplyTo, SentAt, Text (+10 more)

### Community 36 - "Community 36"
Cohesion: 0.09
Nodes (21): ChatMessage, Attachments, Content, Id, IsSticker, ReplyToMessage, ReplyToMessageId, SentAt (+13 more)

### Community 37 - "Community 37"
Cohesion: 0.17
Nodes (4): ChatController, GifsController, IGifCatalogService, IChatService

### Community 38 - "Community 38"
Cohesion: 0.14
Nodes (10): DependencyInjectionAPI, IFileStorageService, S3FileStorageService, S3Settings, AccessKey, BucketName, PublicUrl, Region (+2 more)

### Community 40 - "Community 40"
Cohesion: 0.14
Nodes (3): StarChat.API.Extensions, StarChat.Tests.Utils, StarChat.API.Utils

### Community 42 - "Community 42"
Cohesion: 0.12
Nodes (11): Login, AuthService, Navigation, PasswordIcon, PasswordInput, RememberedCredentials, Snackbar, Storage (+3 more)

### Community 43 - "Community 43"
Cohesion: 0.18
Nodes (3): ChatService, PreparedUpload, FailingSaveChangesInterceptor

### Community 44 - "Community 44"
Cohesion: 0.14
Nodes (7): InitialCreate, FakeTime, Now, FakeTime, Now, FakeTime, Now

### Community 45 - "Community 45"
Cohesion: 0.16
Nodes (10): StickersController, IStickerService, UserStickerDTO, ContentType, CreatedAt, Favorite, Id, Name (+2 more)

### Community 47 - "Community 47"
Cohesion: 0.15
Nodes (4): StarChat.Core.Entities, SendStickerRequestDTO, ReplyToMessageId, StickerId

### Community 48 - "Community 48"
Cohesion: 0.17
Nodes (3): AddRefreshTokens, AddUserStickers, AddPasswordResetTokens

### Community 49 - "Community 49"
Cohesion: 0.12
Nodes (16): starchat.storage.init, RUSTFS_ACCESS_KEY, RUSTFS_ADDRESS, RUSTFS_CONSOLE_ENABLE, RUSTFS_CORS_ALLOWED_ORIGINS, RUSTFS_SECRET_KEY, starchat.storage, command (+8 more)

### Community 50 - "Community 50"
Cohesion: 0.12
Nodes (16): Admin__Password, Admin__UserName, AWS__S3__AccessKey, AWS__S3__BucketName, AWS__S3__PublicUrl, AWS__S3__Region, AWS__S3__SecretKey, AWS__S3__ServiceUrl (+8 more)

### Community 51 - "Community 51"
Cohesion: 0.12
Nodes (15): name, networks, starchat-network, services, starchat.storage.init, driver, command, image (+7 more)

### Community 52 - "Community 52"
Cohesion: 0.12
Nodes (12): HandleResultAsync, ChatMessageAttachment, MudIconButton, PasswordResetLinkDialog, ExpirationText, ExpiresAtUtc, JSRuntime, MudDialog (+4 more)

### Community 53 - "Community 53"
Cohesion: 0.16
Nodes (8): StarChat.Blazor.Data.Emojis, IAsyncDisposable, MudIcon, EmojiCatalog, BySymbol, Groups, EmojiEntry, EmojiGroup

### Community 54 - "Community 54"
Cohesion: 0.13
Nodes (14): runs-on, steps, jobs, build-and-test, name, on, pull_request, push (+6 more)

### Community 55 - "Community 55"
Cohesion: 0.14
Nodes (9): Microsoft.AspNetCore.Components.Routing, Microsoft.AspNetCore.Components.Web.RenderMode, Microsoft.AspNetCore.Components.Web.Virtualization, MudBlazor.Services, StarChat.Blazor, StarChat.Blazor.Components, Microsoft.JSInterop, MudBlazor (+1 more)

### Community 56 - "Community 56"
Cohesion: 0.14
Nodes (13): MudCheckBox, MudAlert, MudButton, MudContainer, MudForm, MudImage, MudLink, MudList (+5 more)

### Community 57 - "Community 57"
Cohesion: 0.14
Nodes (13): MudListItem, DialogActions, DialogContent, MudButton, MudChip, MudDialog, MudIconButton, MudList (+5 more)

### Community 58 - "Community 58"
Cohesion: 0.14
Nodes (13): MudAlert, MudBlazor, MudButton, MudContainer, MudForm, MudImage, MudLink, MudList (+5 more)

### Community 59 - "Community 59"
Cohesion: 0.17
Nodes (11): ActivatorContent, DialogActions, DialogContent, MudAlert, MudButton, MudChip, MudDialog, MudFileUpload (+3 more)

### Community 60 - "Community 60"
Cohesion: 0.17
Nodes (11): route:/redefinir-senha, MudAlert, MudButton, MudContainer, MudForm, MudLink, MudPaper, MudProgressCircular (+3 more)

### Community 62 - "Community 62"
Cohesion: 0.18
Nodes (11): POSTGRES_DB, POSTGRES_PASSWORD, POSTGRES_USER, starchat.db, container_name, environment, image, networks (+3 more)

### Community 63 - "Community 63"
Cohesion: 0.20
Nodes (9): ChatMessageResponseDTO, Attachments, DisplayName, Id, IsSticker, ReplyTo, SentAt, Text (+1 more)

### Community 64 - "Community 64"
Cohesion: 0.20
Nodes (10): starchat.api, APISettings__BaseURL, starchat.blazor, condition, depends_on, environment, image, networks (+2 more)

### Community 65 - "Community 65"
Cohesion: 0.20
Nodes (10): STARCHAT_HOST, STARCHAT_HTTP_MODE, starchat.proxy, container_name, environment, image, networks, ports (+2 more)

### Community 67 - "Community 67"
Cohesion: 0.22
Nodes (8): AppVersionFooter, MudDialogProvider, MudLayout, MudMainContent, MudPopoverProvider, MudSnackbarProvider, MudThemeProvider, OnInitialized

### Community 68 - "Community 68"
Cohesion: 0.22
Nodes (8): AuthorizeRouteView, CascadingAuthenticationState, Found, NotAuthorized, RedirectToLogin, Router, StarChat.Blazor.Components.Layout, OnInitialized

### Community 70 - "Community 70"
Cohesion: 0.22
Nodes (8): DialogActions, DialogContent, MudAlert, MudButton, MudDialog, MudProgressCircular, MudText, MudTextField

### Community 71 - "Community 71"
Cohesion: 0.22
Nodes (8): DialogActions, DialogContent, MudAlert, MudButton, MudDialog, MudProgressCircular, MudText, MudTextField

### Community 72 - "Community 72"
Cohesion: 0.22
Nodes (8): DialogActions, DialogContent, MudAlert, MudButton, MudDialog, MudProgressCircular, MudText, MudTextField

### Community 73 - "Community 73"
Cohesion: 0.22
Nodes (4): InMemoryTokenProvider, RefreshToken, RemoveCalls, Token

### Community 74 - "Community 74"
Cohesion: 0.29
Nodes (8): context, dockerfile, starchat.api, build, image, networks, restart, build

### Community 75 - "Community 75"
Cohesion: 0.25
Nodes (8): starchat.blazor, starchat.db, starchat.storage, depends_on, condition, condition, depends_on, condition

### Community 76 - "Community 76"
Cohesion: 0.57
Nodes (8): interval, retries, test, timeout, healthcheck, healthcheck, healthcheck, healthcheck

### Community 77 - "Community 77"
Cohesion: 0.25
Nodes (7): services, starchat.api, starchat.blazor, environment, volumes, environment, volumes

### Community 78 - "Community 78"
Cohesion: 0.25
Nodes (3): FakeLocalStorageJsRuntime, Disconnected, Store

### Community 79 - "Community 79"
Cohesion: 0.25
Nodes (8): PasswordResetToken, CreatedAt, ExpiresAt, Id, TokenHash, UsedAt, User, UserId

### Community 80 - "Community 80"
Cohesion: 0.25
Nodes (7): ClipboardButton, DialogContent, Microsoft.JSInterop, MudDialog, MudIconButton, MudImage, MudText

### Community 81 - "Community 81"
Cohesion: 0.25
Nodes (7): DialogActions, DialogContent, MudAlert, MudButton, MudDialog, MudText, MudTextField

### Community 82 - "Community 82"
Cohesion: 0.29
Nodes (3): AttachmentURLResponseDTO, ExpiresAt, URL

### Community 84 - "Community 84"
Cohesion: 0.33
Nodes (5): DialogActions, DialogContent, MudButton, MudDialog, TitleContent

### Community 85 - "Community 85"
Cohesion: 0.53
Nodes (6): Constellation Dots and Lines, Earth Globe, Cosmic Gradient Palette, Star Outline Shape, StarChat Icon, Swirl Orbit Motif

### Community 86 - "Community 86"
Cohesion: 0.47
Nodes (6): StarChat logo image, Chat-bubble swirl motif (communication symbol), Constellation dots and lines decoration, Earth globe motif inside the star, Star emblem with cosmic gradient, StarChat wordmark text with blue-to-orange gradient

### Community 87 - "Community 87"
Cohesion: 0.60
Nodes (5): addImages(), bindImageDrop(), bindImagePaste(), revokePreviews(), unbindImageDrop()

### Community 89 - "Community 89"
Cohesion: 0.33
Nodes (5): RegisterDTO, ConfirmPassword, DisplayName, Password, UserName

### Community 90 - "Community 90"
Cohesion: 0.33
Nodes (5): UserToken, Expiration, RefreshToken, RefreshTokenExpiration, Token

### Community 91 - "Community 91"
Cohesion: 0.40
Nodes (4): ClipboardResultEventArgs, ImageId, IsImage, Status

### Community 92 - "Community 92"
Cohesion: 0.40
Nodes (4): IAsyncDisposable, MudButton, MudIconButton, System.Globalization

### Community 93 - "Community 93"
Cohesion: 0.70
Nodes (4): afterWebStarted(), copyImageToClipboard(), copyTextToClipboard(), loadImageAsPng()

### Community 94 - "Community 94"
Cohesion: 0.50
Nodes (3): HeadOutlet, ImportMap, Routes

### Community 96 - "Community 96"
Cohesion: 0.67
Nodes (3): detect_ip(), up.sh script, STARCHAT_HOST

### Community 97 - "Community 97"
Cohesion: 0.50
Nodes (3): IAsyncDisposable, MudIconButton, MudTooltip

### Community 98 - "Community 98"
Cohesion: 0.50
Nodes (4): RoleBanner, Demoted, None, Promoted

### Community 99 - "Community 99"
Cohesion: 0.83
Nodes (3): cancel(), release(), requestStop()

## Knowledge Gaps
- **484 isolated node(s):** `StatusCode`, `CurrentUserId`, `ChatMessages`, `ChatAttachments`, `UserStickers` (+479 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 773 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **26 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `StarChat.Core.Data.DTOs.Authentication` connect `Telas de Autenticação Blazor` to `Community 89`, `Controllers e Autorização HTTP`, `Community 32`, `Community 101`, `Community 70`, `Serviços e Dados da API`, `Community 71`, `Community 72`, `Community 42`, `Community 90`, `Administração de Usuários`, `Community 24`, `Community 57`, `Community 58`, `Community 27`?**
  _High betweenness centrality (0.056) - this node is a cross-community bridge._
- **What connects `StatusCode`, `CurrentUserId`, `ChatMessages` to the rest of the system?**
  _484 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Persistência EF Core e Identity` be split into smaller, more focused modules?**
  _Cohesion score 0.050705027773821396 - nodes in this community are weakly interconnected._
- **Why does `ChatMediaPicker` connect `Picker de Mídia e Figurinhas` to `Community 34`, `Telas de Autenticação Blazor`, `Community 41`, `Community 45`, `Community 78`, `Community 19`, `Community 52`, `Community 53`, `Community 21`, `Community 23`, `Community 22`, `Community 31`?**
  _High betweenness centrality (0.046) - this node is a cross-community bridge._
- **Should `Controllers e Autorização HTTP` be split into smaller, more focused modules?**
  _Cohesion score 0.05058717253839205 - nodes in this community are weakly interconnected._
- **Why does `StarChat.Core` connect `Serviços e Dados da API` to `Controllers e Autorização HTTP`, `Serviço de Autenticação`, `Community 101`, `Community 102`, `Telas de Autenticação Blazor`, `Community 40`, `Community 59`, `Gravação e Clipboard de Imagens`, `Community 46`, `Community 47`, `Community 111`, `Community 24`, `Community 27`?**
  _High betweenness centrality (0.041) - this node is a cross-community bridge._
- **Should `Utilitários de Teste e Contexto HTTP` be split into smaller, more focused modules?**
  _Cohesion score 0.06965174129353234 - nodes in this community are weakly interconnected._