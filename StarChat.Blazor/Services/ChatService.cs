using Microsoft.AspNetCore.Components;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using System.Net;

namespace StarChat.Blazor.Services
{
    /// <summary>
    /// Chat de um circuito (scoped): conversa com a API e, só depois de ela confirmar cada operação, publica o resultado
    /// no <see cref="ChatEventBus"/>, que avisa os demais circuitos do mesmo processo.
    /// </summary>
    public partial class ChatService : IAsyncDisposable
    {
        private readonly AuthService _authService;
        private readonly UserAdminService _userAdminService;
        private readonly ChatEventBus _eventBus;
        private readonly HttpClient _httpClient;
        private readonly NavigationManager _navigationManager;
        private readonly ISnackbar _snackbar;
        private readonly CallRegistry _calls;
        private readonly VoiceRoomRegistry _voice;

        /// <summary>Identifica esta instância (este circuito) na presença do barramento.</summary>
        private readonly Guid _sessionId = Guid.NewGuid();

        /// <summary>Indica se os eventos do barramento estão sendo recebidos.</summary>
        private bool _subscribed;

        /// <summary>Id do usuário que entrou no chat (confirmado na API), ou null fora do chat. Filtra os avisos destinados a ele.</summary>
        private string? _joinedUserId;
        private long _joinedSessionVersion;

        public event Action<ChatMessage>? OnMessageReceived;
        public event Action? OnStateChanged;
        public event Action<long>? OnMessageDeleted;
        public event Action? OnChatCleared;
        public event Action? OnRolesChanged;
        /// <summary>Usuário trocou de nome: id, nome antigo e nome novo.</summary>
        public event Action<string, string, string>? OnUserRenamed;
        /// <summary>A conta do usuário atual foi excluída ou banida por um administrador (recebe o motivo e se foi banimento).</summary>
        public event Action<string, bool>? OnAccountRemoved;
        public event Action<string>? OnUserDeleted;
        public event Action? OnSessionsDisconnected;

        /// <summary>Usuários na lista de conectados: quem está invisível só aparece para si mesmo.</summary>
        public ICollection<UserDTO> ConnectedUsers => [.. _eventBus.GetOnlineUsers().Where(u => u.Status != UserStatus.Invisible || u.Id == _joinedUserId)];

        /// <summary>O usuário entrou no chat neste circuito.</summary>
        public bool IsConnected => _joinedUserId != null;

        public ChatService(AuthService authService, UserAdminService userAdminService, ChatEventBus eventBus, IHttpClientFactory httpClientFactory, ClientInfo clientInfo, NavigationManager navigationManager, ISnackbar snackbar,
            AvatarCache? avatars = null, CallRegistry? calls = null, VoiceRoomRegistry? voice = null)
        {
            _calls = calls ?? new CallRegistry(Microsoft.Extensions.Logging.Abstractions.NullLogger<CallRegistry>.Instance);
            _voice = voice ?? new VoiceRoomRegistry(Microsoft.Extensions.Logging.Abstractions.NullLogger<VoiceRoomRegistry>.Instance);
            Avatars = avatars ?? new AvatarCache();
            _authService = authService;
            _userAdminService = userAdminService;
            _eventBus = eventBus;
            _httpClient = httpClientFactory.CreateApiClient(clientInfo);
            _navigationManager = navigationManager;
            _snackbar = snackbar;
        }

        /// <summary>Passa a receber os eventos do barramento. Pode ser chamado de novo ao voltar para a tela do chat.</summary>
        public Task InitializeAsync()
        {
            if (_subscribed)
                return Task.CompletedTask;

            _eventBus.MessageReceived += HandleMessageReceived;
            _eventBus.MessageUpdated += HandleMessageUpdated;
            _eventBus.PollUpdated += HandlePollUpdated;
            _eventBus.ConversationChanged += HandleConversationChanged;
            _eventBus.ConversationRead += HandleConversationRead;
            _eventBus.MessageDeleted += HandleMessageDeleted;
            _eventBus.ChatCleared += HandleChatCleared;
            _eventBus.RolesChanged += HandleRolesChanged;
            _eventBus.AvatarChanged += HandleAvatarChanged;
            _eventBus.AdminsChanged += HandleAdminsChanged;
            _eventBus.StatusChanged += HandleAdminsChanged;
            _eventBus.UserRenamed += HandleUserRenamed;
            _eventBus.AccountRemoved += HandleAccountRemoved;
            _eventBus.SessionsDisconnected += HandleSessionsDisconnected;
            _eventBus.UserConnectionChanged += HandleUserConnectionChanged;
            _eventBus.TypingChanged += HandleTypingChanged;
            _eventBus.ThreadChanged += HandleThreadChanged;
            _calls.Changed += HandleCallChanged;
            _calls.Signal += HandleCallSignal;
            _voice.Changed += HandleVoiceChanged;
            _voice.Signal += HandleVoiceSignal;
            _subscribed = true;

            return Task.CompletedTask;
        }

        /// <summary>Para de receber os eventos do barramento.</summary>
        private void Unsubscribe()
        {
            if (!_subscribed)
                return;

            _eventBus.MessageReceived -= HandleMessageReceived;
            _eventBus.MessageUpdated -= HandleMessageUpdated;
            _eventBus.PollUpdated -= HandlePollUpdated;
            _eventBus.ConversationChanged -= HandleConversationChanged;
            _eventBus.ConversationRead -= HandleConversationRead;
            _eventBus.MessageDeleted -= HandleMessageDeleted;
            _eventBus.ChatCleared -= HandleChatCleared;
            _eventBus.RolesChanged -= HandleRolesChanged;
            _eventBus.AvatarChanged -= HandleAvatarChanged;
            _eventBus.AdminsChanged -= HandleAdminsChanged;
            _eventBus.StatusChanged -= HandleAdminsChanged;
            _eventBus.UserRenamed -= HandleUserRenamed;
            _eventBus.AccountRemoved -= HandleAccountRemoved;
            _eventBus.SessionsDisconnected -= HandleSessionsDisconnected;
            _eventBus.UserConnectionChanged -= HandleUserConnectionChanged;
            _eventBus.TypingChanged -= HandleTypingChanged;
            _eventBus.ThreadChanged -= HandleThreadChanged;
            _calls.Changed -= HandleCallChanged;
            _calls.Signal -= HandleCallSignal;
            _voice.Changed -= HandleVoiceChanged;
            _voice.Signal -= HandleVoiceSignal;
            _subscribed = false;
        }

        #region Eventos do barramento

        private void HandleMessageReceived(ChatMessageResponseDTO message)
        {
            OnMessageReceived?.Invoke(ToChatMessage(message));
            OnStateChanged?.Invoke();
        }

        private void HandleMessageDeleted(long messageId)
        {
            OnMessageDeleted?.Invoke(messageId);
            OnStateChanged?.Invoke();
        }

        private void HandleChatCleared()
        {
            OnChatCleared?.Invoke();
            OnStateChanged?.Invoke();
        }

        /// <summary>Só o circuito do próprio usuário reage; a tela relê os papéis na API.</summary>
        private void HandleRolesChanged(string userId)
        {
            if (userId == _joinedUserId)
                OnRolesChanged?.Invoke();
        }

        private void HandleAdminsChanged() => OnStateChanged?.Invoke();

        private void HandleUserRenamed(string userId, string oldName, string newName)
        {
            OnUserRenamed?.Invoke(userId, oldName, newName);
            OnStateChanged?.Invoke();
        }

        private void HandleAccountRemoved(string userId, string reason, bool banned)
        {
            if (!banned)
                OnUserDeleted?.Invoke(userId);

            if (userId == _joinedUserId)
            {
                _calls.DropSession(_sessionId);
                _voice.Leave(_sessionId);
                OnAccountRemoved?.Invoke(reason, banned);
            }
        }

        private void HandleSessionsDisconnected(string userId, long sessionVersion)
        {
            if (userId == _joinedUserId && _joinedSessionVersion < sessionVersion)
            {
                _calls.DropSession(_sessionId);
                _voice.Leave(_sessionId);
                OnSessionsDisconnected?.Invoke();
            }
        }

        private void HandleUserConnectionChanged(string displayName, bool joined)
        {
            if (joined)
                _snackbar.Add($"{displayName} entrou no chat", Severity.Info);
            else
                _snackbar.Add($"{displayName} saiu do chat", Severity.Normal);
            OnStateChanged?.Invoke();
        }

        #endregion

        /// <summary>Token de acesso válido, renovado pelo refresh token quando está para vencer. Cada chamada à API usa este caminho.</summary>
        private Task<string?> GetValidTokenAsync() => _authService.GetValidTokenAsync();

        /// <summary>
        /// Entra no chat (aparece na lista de conectados). O nome e o perfil vêm da API, não do token (que pode estar desatualizado);
        /// a API recusa conta excluída ou banida.
        /// </summary>
        public async Task<Result> JoinChatAsync()
        {
            if (_joinedUserId != null)
                return Result.Fail("Você já está no chat.");

            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Não foi possível entrar no chat.");

            UserDTO? me = await GetCurrentUserAsync(token);
            if (me == null)
                return Result.Fail("Não foi possível entrar no chat.");

            var roles = await GetRolesAsync();
            bool isAdmin = roles.Success && roles.Data!.Contains(AppRoles.Admin);

            _joinedSessionVersion = AppClaims.ParseSessionVersion(JWTParser.ParseClaimsFromJwt(token)
                .FirstOrDefault(c => c.Type == AppClaims.SessionVersion)?.Value) ?? 0;
            _joinedUserId = me.Id;
            me.IsAdmin = isAdmin;
            if (!_eventBus.TryJoin(_sessionId, me, _joinedSessionVersion))
            {
                OnSessionsDisconnected?.Invoke();
                return Result.Ok();
            }

            OnStateChanged?.Invoke();
            return Result.Ok();
        }

        /// <summary>
        /// Busca mensagens salvas: as mais recentes ou as anteriores a <paramref name="before"/> (sempre em ordem cronológica crescente).
        /// </summary>
        public Task<Result<List<ChatMessage>>> GetMessages(string? token, long? before = null, int limit = PageSize, long? after = null,
            long conversationId = ConversationDTO.GeneralId)
        {
            var url = $"chat?limit={limit}";
            if (after != null)
                url += $"&after={after}";
            else if (before != null)
                url += $"&before={before}";

            return ReadMessagesAsync(WithConversation(url, conversationId), token, "Não foi possível obter as mensagens salvas.");
        }

        public const int PageSize = 50;

        /// <summary>Exclui a mensagem na API e, depois da confirmação, avisa todos os circuitos.</summary>
        public async Task<Result> DeleteMessage(long messageId, long conversationId = ConversationDTO.GeneralId)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result.Fail("Usuário não autenticado.");

                using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, WithConversation($"chat/{messageId}", conversationId), token);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Você só pode excluir suas próprias mensagens.");
                if (!response.IsSuccessStatusCode)
                    return Result.Fail(await ReadErrorOrDefaultAsync(response, "Não foi possível excluir a mensagem."));

                if (conversationId == ConversationDTO.GeneralId)
                    _eventBus.PublishMessageDeleted(messageId);
                PublishConversationChange(conversationId);
                return Result.Ok();
            }
            catch (Exception)
            {
                return Result.Fail("Não foi possível excluir a mensagem.");
            }
        }

        /// <summary>Apaga todo o histórico (somente administradores) e, depois da confirmação da API, avisa todos os circuitos.</summary>
        public async Task<Result> ClearChat()
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result.Fail("Usuário não autenticado.");

                using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, "chat", token);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Somente administradores podem apagar o chat.");
                if (!response.IsSuccessStatusCode)
                    return Result.Fail(await ReadErrorOrDefaultAsync(response, "Não foi possível apagar o chat."));

                _eventBus.PublishChatCleared();
                PublishConversationChange(ConversationDTO.GeneralId);
                return Result.Ok();
            }
            catch (Exception)
            {
                return Result.Fail("Não foi possível apagar o chat.");
            }
        }

        /// <summary>Papéis atuais do usuário, consultados na API (o token pode estar desatualizado).</summary>
        public async Task<Result<IReadOnlyList<string>>> GetRolesAsync()
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<IReadOnlyList<string>>.Fail("Usuário não autenticado.");

                var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "auth/roles", token);
                if (!response.IsSuccessStatusCode)
                    return Result<IReadOnlyList<string>>.Fail("Não foi possível consultar o perfil do usuário.");

                var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                return Result<IReadOnlyList<string>>.Ok(body?.Data ?? []);
            }
            catch (Exception)
            {
                return Result<IReadOnlyList<string>>.Fail("Não foi possível consultar o perfil do usuário.");
            }
        }

        /// <summary>Avisa os demais circuitos que o usuário atual trocou de nome. O nome novo é lido da API, nunca da tela.</summary>
        public async Task NotifyUserRenamedAsync()
        {
            if (await GetCurrentUserAsync() is { } me)
                _eventBus.RenameUser(me.Id, me.DisplayName);
        }

        /// <summary>Dados atuais do usuário (login e nome de exibição) na API (o token pode estar desatualizado após uma troca feita por um administrador).</summary>
        public async Task<UserDTO?> GetCurrentUserAsync(string? token = null)
        {
            try
            {
                token ??= await GetValidTokenAsync();
                if (token == null)
                    return null;

                var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "auth/me", token);
                if (!response.IsSuccessStatusCode)
                    return null;

                var body = await response.Content.ReadFromJsonAsync<APIResponse<UserDTO>>();
                if (body?.Data is { } me)
                    RememberAvatar(me.Id, me.Avatar);
                return body?.Data;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Aplica ao vivo uma alteração feita por um administrador em outro usuário: se ele foi banido ou excluído, é desconectado
        /// (e avisado); se foi renomeado, todos veem o nome novo. O estado é lido da API com o token do administrador (que também
        /// confirma que quem chamou é administrador), nunca da tela.
        /// </summary>
        public async Task NotifyUserChangedAsync(string userId)
        {
            // Sucesso sem dados = 404 (usuário excluído); qualquer outra falha não publica nada.
            var user = await _userAdminService.GetUserAsync(userId);
            if (!user.Success)
                return;

            UserSummaryDTO? target = user.Data;
            if (target == null || target.IsBanned)
            {
                _eventBus.RemoveUser(userId, target == null
                    ? "Sua conta foi excluída pelo administrador."
                    : "Sua conta foi banida pelo administrador.", target != null);
                return;
            }

            _eventBus.RenameUser(userId, target.DisplayName);
        }

        public async Task<Result> DisconnectUserAsync(string userId)
        {
            var result = await _userAdminService.DisconnectUserAsync(userId);
            if (!result.Success)
                return Result.Fail(result.Errors);

            _eventBus.PublishSessionsDisconnected(userId, result.Data);
            return Result.Ok();
        }

        public async Task<Result> ResetUserPasswordAsync(string userId, string newPassword, string confirmPassword)
        {
            var result = await _userAdminService.ResetUserPasswordAsync(userId, newPassword, confirmPassword);
            if (!result.Success)
                return Result.Fail(result.Errors);

            _eventBus.PublishSessionsDisconnected(userId, result.Data);
            return Result.Ok();
        }

        /// <summary>
        /// Avisa o usuário (em todas as abas) de que o perfil dele mudou, para a tela dele reler os papéis na API, e atualiza a estrela
        /// na lista de conectados com o perfil confirmado na API (com o token do administrador que chamou).
        /// </summary>
        public async Task NotifyRolesChangedAsync(string userId)
        {
            var user = await _userAdminService.GetUserAsync(userId);
            if (!user.Success)
                return;

            _eventBus.PublishRolesChanged(userId);

            if (user.Data is { } target)
                _eventBus.SetAdmin(userId, target.IsAdmin);
        }

        /// <summary>
        /// Quando a página é acessada por HTTP, o navegador bloqueia anexos vindos de HTTPS (conteúdo misto);
        /// nesse caso troca o endereço assinado (https:9443) pelo equivalente HTTP do proxy (http:9080).
        /// Devolve uma cópia: o original pode estar compartilhado com outros circuitos (mensagens do barramento).
        /// </summary>
        private PressignedURL AdaptUrlToPageScheme(PressignedURL url)
        {
            var adapted = new PressignedURL { URL = url.URL, ExpirationDate = url.ExpirationDate };

            if (_navigationManager.BaseUri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && adapted.URL.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && adapted.URL.Contains(":9443/", StringComparison.Ordinal))
            {
                adapted.URL = "http://" + adapted.URL["https://".Length..].Replace(":9443/", ":9080/", StringComparison.Ordinal);
            }

            return adapted;
        }

        /// <summary>Monta a mensagem exibida por este circuito (cópia própria, com os endereços dos anexos adaptados à página).</summary>
        private ChatMessage ToChatMessage(ChatMessageResponseDTO message)
        {
            RememberAvatar(message.UserId, message.Avatar);
            return ToChatMessageCore(message);
        }

        private ChatMessage ToChatMessageCore(ChatMessageResponseDTO message) => new()
        {
            Id = message.Id,
            ConversationId = message.ConversationId,
            PinnedAt = message.PinnedAt,
            MentionedUserIds = [.. message.MentionedUserIds],
            UserId = message.UserId,
            DisplayName = message.DisplayName,
            Text = message.Text,
            IsSticker = message.IsSticker,
            SoundKey = message.SoundKey,
            Forwarded = message.Forwarded,
            ReplyTo = message.ReplyTo,
            Attachments = message.Attachments.Select(a => ToChatAttachment(a, message.ConversationId)).ToList(),
            SentAt = message.SentAt,
            EditedAt = message.EditedAt,
            Revision = message.Revision,
            Reactions = [.. message.Reactions],
            Poll = message.Poll,
            Call = message.Call,
        };

        public ChatMessageAttachment ToChatAttachment(ChatMessageAttachmentResponseDTO attachment, long conversationId) => new()
        {
            Id = attachment.Id,
            ConversationId = conversationId,
            Name = attachment.Name,
            ContentType = attachment.ContentType,
            Size = attachment.Size,
            StorageKey = attachment.StorageKey,
            DurationMs = attachment.DurationMs,
            Waveform = attachment.Waveform,
            PresignedURL = AdaptUrlToPageScheme(attachment.PresignedURL),
            ThumbnailURL = attachment.ThumbnailURL == null ? null : AdaptUrlToPageScheme(attachment.ThumbnailURL)
        };

        /// <summary>Gera um endereço assinado novo para o anexo. Em erro, usa a mensagem devolvida pela API quando houver (ex.: anexo não encontrado).</summary>
        public async Task<Result<PressignedURL>> GetAttachmentURL(string attachmentKey, string? token, long conversationId = ConversationDTO.GeneralId)
        {
            if (string.IsNullOrEmpty(token))
                return Result<PressignedURL>.Fail("Usuário não autenticado.");

            try
            {
                var escaped = string.Join("/", attachmentKey.Split('/').Select(Uri.EscapeDataString));
                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, WithConversation($"chat/attachment/{escaped}", conversationId), token);

                if (!result.IsSuccessStatusCode)
                {
                    string? message = await ReadErrorMessageAsync(result);
                    return Result<PressignedURL>.Fail(string.IsNullOrWhiteSpace(message)
                        ? $"Não foi possível gerar uma URL para o arquivo: {result.ReasonPhrase}"
                        : message);
                }

                var response = await result.Content.ReadFromJsonAsync<APIResponse<PressignedURL>>();
                if (response?.Data == null)
                    return Result<PressignedURL>.Fail("Resposta inválida vinda do servidor.");

                return Result<PressignedURL>.Ok(AdaptUrlToPageScheme(response.Data));
            }
            catch (Exception)
            {
                return Result<PressignedURL>.Fail("Não foi possível gerar uma URL para o arquivo.");
            }
        }

        /// <summary>Salva a mensagem na API e publica para todos os circuitos a mensagem devolvida por ela (identidade e nome definidos pela API).</summary>
        public async Task<Result> SendMessage(MultipartFormDataContent multipartMessage, long conversationId = ConversationDTO.GeneralId)
        {
            var result = await PersistMessage(multipartMessage, WithConversation("chat", conversationId));
            if (!result.Success)
                return Result.Fail(result.Errors);

            PublishSavedMessage(result.Data!);
            return Result.Ok();
        }

        /// <summary>GIFs em alta (<paramref name="query"/> vazio) ou resultado da busca no catálogo da API.</summary>
        public async Task<Result<GifPageDTO>> SearchGifsAsync(string? query, int offset = 0)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<GifPageDTO>.Fail("Usuário não autenticado.");

                var url = $"gifs?offset={offset}&q={Uri.EscapeDataString(query?.Trim() ?? string.Empty)}";
                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, url, token);
                if (!result.IsSuccessStatusCode)
                    return Result<GifPageDTO>.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível carregar os GIFs."));

                var response = await result.Content.ReadFromJsonAsync<APIResponse<GifPageDTO>>();
                return response?.Data == null
                    ? Result<GifPageDTO>.Fail("Resposta inválida vinda do servidor.")
                    : Result<GifPageDTO>.Ok(response.Data);
            }
            catch (Exception)
            {
                return Result<GifPageDTO>.Fail("Não foi possível carregar os GIFs.");
            }
        }

        /// <summary>Pede à API que envie o GIF do catálogo e publica a mensagem devolvida para todos os circuitos.</summary>
        public async Task<Result> SendGif(string gifId, long? replyToMessageId, long conversationId = ConversationDTO.GeneralId)
        {
            var result = await PersistMessage(JsonContent.Create(new SendGifRequestDTO { GifId = gifId, ReplyToMessageId = replyToMessageId }),
                WithConversation("chat/gif", conversationId));
            if (!result.Success)
                return Result.Fail(result.Errors);

            PublishSavedMessage(result.Data!);
            return Result.Ok();
        }

        /// <summary>Lista as figurinhas salvas na coleção do usuário.</summary>
        public async Task<Result<List<UserStickerDTO>>> GetStickersAsync()
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<List<UserStickerDTO>>.Fail("Usuário não autenticado.");

                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "stickers", token);
                if (!result.IsSuccessStatusCode)
                    return Result<List<UserStickerDTO>>.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível carregar as figurinhas."));

                var response = await result.Content.ReadFromJsonAsync<APIResponse<List<UserStickerDTO>>>();
                if (response?.Data == null)
                    return Result<List<UserStickerDTO>>.Fail("Resposta inválida vinda do servidor.");

                foreach (UserStickerDTO sticker in response.Data)
                    sticker.PresignedURL = AdaptUrlToPageScheme(sticker.PresignedURL);

                return Result<List<UserStickerDTO>>.Ok(response.Data);
            }
            catch (Exception)
            {
                return Result<List<UserStickerDTO>>.Fail("Não foi possível carregar as figurinhas.");
            }
        }

        /// <summary>Importa uma figurinha já preparada para a coleção persistida do usuário.</summary>
        public async Task<Result<UserStickerDTO>> ImportStickerAsync(string name, string contentType, byte[] bytes)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<UserStickerDTO>.Fail("Usuário não autenticado.");

                string extension = contentType == "image/webp" ? ".webp" : ".png";
                using var content = new MultipartFormDataContent();
                var fileContent = new ByteArrayContent(bytes);
                fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                content.Add(fileContent, "file", name + extension);
                content.Add(new StringContent(name), "name");

                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Post, "stickers", token, content);
                if (!result.IsSuccessStatusCode)
                    return Result<UserStickerDTO>.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível importar a figurinha."));

                var response = await result.Content.ReadFromJsonAsync<APIResponse<UserStickerDTO>>();
                if (response?.Data == null)
                    return Result<UserStickerDTO>.Fail("Resposta inválida vinda do servidor.");

                response.Data.PresignedURL = AdaptUrlToPageScheme(response.Data.PresignedURL);
                return Result<UserStickerDTO>.Ok(response.Data);
            }
            catch (Exception)
            {
                return Result<UserStickerDTO>.Fail("Não foi possível importar a figurinha.");
            }
        }

        /// <summary>Marca ou desmarca uma figurinha da coleção do usuário como favorita.</summary>
        public async Task<Result<UserStickerDTO>> SetStickerFavoriteAsync(long stickerId, bool favorite)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<UserStickerDTO>.Fail("Usuário não autenticado.");

                using var result = await _httpClient.SendAuthorizedAsync(
                    HttpMethod.Patch,
                    $"stickers/{stickerId}/favorite",
                    token,
                    JsonContent.Create(new UpdateStickerFavoriteDTO { Favorite = favorite }));

                if (!result.IsSuccessStatusCode)
                    return Result<UserStickerDTO>.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível atualizar a coleção."));

                var response = await result.Content.ReadFromJsonAsync<APIResponse<UserStickerDTO>>();
                if (response?.Data == null)
                    return Result<UserStickerDTO>.Fail("Resposta inválida vinda do servidor.");

                response.Data.PresignedURL = AdaptUrlToPageScheme(response.Data.PresignedURL);
                return Result<UserStickerDTO>.Ok(response.Data);
            }
            catch (Exception)
            {
                return Result<UserStickerDTO>.Fail("Não foi possível atualizar a coleção.");
            }
        }

        /// <summary>Remove uma figurinha da coleção do usuário.</summary>
        public async Task<Result> DeleteStickerAsync(long stickerId)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result.Fail("Usuário não autenticado.");

                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, $"stickers/{stickerId}", token);
                if (!result.IsSuccessStatusCode)
                    return Result.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível remover a figurinha."));

                return Result.Ok();
            }
            catch (Exception)
            {
                return Result.Fail("Não foi possível remover a figurinha.");
            }
        }

        /// <summary>Pede à API que envie uma figurinha da coleção do usuário e publica a mensagem devolvida para todos os circuitos.</summary>
        public async Task<Result> SendSticker(long stickerId, long? replyToMessageId, long conversationId = ConversationDTO.GeneralId)
        {
            var result = await PersistMessage(
                JsonContent.Create(new SendStickerRequestDTO { StickerId = stickerId, ReplyToMessageId = replyToMessageId }),
                WithConversation("chat/sticker", conversationId));

            if (!result.Success)
                return Result.Fail(result.Errors);

            PublishSavedMessage(result.Data!);
            return Result.Ok();
        }

        private static async Task<string?> ReadErrorMessageAsync(HttpResponseMessage response)
        {
            try
            {
                return (await response.Content.ReadFromJsonAsync<APIResponse<object>>())?.Message;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static async Task<string> ReadErrorOrDefaultAsync(HttpResponseMessage response, string fallback)
        {
            string? message = await ReadErrorMessageAsync(response);
            if (!string.IsNullOrWhiteSpace(message))
                return message;

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "Sessão expirada. Entre novamente.",
                HttpStatusCode.TooManyRequests => "Muitas tentativas em sequência. Aguarde um instante.",
                _ => fallback,
            };
        }

        private async Task<Result<ChatMessageResponseDTO>> PersistMessage(HttpContent multipartMessage, string path = "chat")
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return Result<ChatMessageResponseDTO>.Fail("Usuário não autenticado.");

                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Post, path, token, multipartMessage);

                if (!result.IsSuccessStatusCode)
                    return Result<ChatMessageResponseDTO>.Fail(await ReadErrorOrDefaultAsync(result, "Não foi possível salvar a mensagem."));

                var response = await result.Content.ReadFromJsonAsync<APIResponse<ChatMessageResponseDTO>>();
                if (response?.Data == null)
                    return Result<ChatMessageResponseDTO>.Fail("Resposta inválida vinda do servidor.");

                return Result<ChatMessageResponseDTO>.Ok(response.Data);
            }
            catch (Exception)
            {
                return Result<ChatMessageResponseDTO>.Fail("Não foi possível salvar a mensagem.");
            }
        }

        /// <summary>Sai do chat (some da lista de conectados se era a última aba) e para de receber eventos. Pode ser chamado mais de uma vez.</summary>
        public void LeaveChat()
        {
            _calls.DropSession(_sessionId);
            _voice.Leave(_sessionId);
            Unsubscribe();

            if (_joinedUserId == null)
                return;

            _joinedUserId = null;
            _eventBus.Leave(_sessionId);
        }

        /// <summary>
        /// Chamado pelo contêiner quando o circuito termina (aba fechada, navegação para fora do app ou fim do prazo de retenção
        /// de um circuito desconectado): garante a saída do chat mesmo sem a tela ter chamado <see cref="LeaveChat"/>.
        /// </summary>
        public ValueTask DisposeAsync()
        {
            LeaveChat();
            return ValueTask.CompletedTask;
        }
    }
}
