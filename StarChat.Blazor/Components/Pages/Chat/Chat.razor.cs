using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Blazor.Data.Entity;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core;
using StarChat.Core.Entities;
using System;
using System.Net.Http.Headers;
using System.Security.Claims;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class Chat : IAsyncDisposable
    {
        #region Injections

        [Inject]
        public AuthenticationStateProvider AuthStateProvider { get; set; } = null!;
        [Inject]
        public AuthService AuthService { get; set; } = null!;
        [Inject]
        public ChatService ChatService { get; set; } = null!;
        [Inject]
        public NavigationManager Navigation { get; set; } = null!;
        [Inject]
        public ISnackbar Snackbar { get; set; } = null!;
        [Inject]
        public IJSRuntime JSRuntime { get; set; } = null!;
        [Inject]
        public IDialogService DialogService { get; set; } = null!;
        [Inject]
        public AppThemeState ThemeState { get; set; } = null!;

        #endregion

        #region Properties

        private AuthenticationState? authState;
        // Valor inicial não nulo: o Blazor renderiza no primeiro await de OnInitializedAsync, antes de o usuário ser carregado.
        private CallPanel? _callPanel;
        private UserDTO currentUser = new() { Id = string.Empty, UserName = string.Empty, DisplayName = string.Empty };

        private List<ChatMessage> Messages = [];
        private List<ChatMessageGroup> ChatGroups = [];
        private readonly HashSet<string> _deletedUserIds = [];

        /// <summary>Mensagens consecutivas de um mesmo autor no mesmo dia (no fuso do usuário).</summary>
        /// <param name="DaySeparator">Texto do separador de data exibido antes do grupo ("Hoje", "Ontem" ou a data); nulo quando o dia não muda.</param>
        /// <param name="Messages">Mensagens do grupo, em ordem de envio.</param>
        private sealed record ChatMessageGroup(string? DaySeparator, List<ChatMessage> Messages);

        private MudTextField<string> SendMessageTextField = null!;
        private const string MessageInputId = "chat-message-input";
        private const int MaxMessageLength = 1000;
        private string messageInput = string.Empty;
        private ChatMessage? _replyTarget;
        private List<UploadAttachment> selectedFiles = [];
        private bool _recordingAudio;

        private bool _loading = false;
        private bool _loadingMore = false;
        private bool hasMoreMessages = false;
        private bool _scrollAfterRender;
        public bool IsConnected => ChatService.IsConnected;

        #endregion

        #region Lifecycle Methods

        protected override async Task OnInitializedAsync()
        {
            await ChatService.InitializeAsync();

            ChatService.OnMessageReceived += OnMessageReceived;
            ChatService.OnMessageUpdated += OnMessageUpdated;
            ChatService.OnPollUpdated += OnPollUpdated;
            ChatService.OnConversationChanged += OnConversationChanged;
            ChatService.OnConversationRead += OnConversationRead;
            ChatService.OnPeerConversationRead += OnPeerConversationRead;
            CircuitConnection.Reconnected += OnConnectionRestored;
            ChatService.OnStateChanged += OnStateChanged;
            ChatService.OnMessageDeleted += OnMessageDeleted;
            ChatService.OnChatCleared += OnChatCleared;
            ChatService.OnRolesChanged += OnRolesChanged;
            ChatService.OnUserRenamed += OnUserRenamed;
            ChatService.OnUserDeleted += OnUserDeleted;
            ChatService.OnAccountRemoved += OnAccountRemoved;
            ChatService.OnSessionsDisconnected += OnSessionsDisconnected;
            ChatService.OnTypingChanged += OnTypingChanged;
            ChatService.OnVoiceChanged += OnVoiceChanged;
            InitializeThreads();

            authState = await AuthStateProvider.GetAuthenticationStateAsync();
            _isAdmin = authState.User.IsInRole(StarChat.Core.AppRoles.Admin);
            currentUser = new UserDTO
            {
                Id = authState.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty,
                UserName = authState.User.Identity?.Name ?? "Não identificado",
                DisplayName = authState.User.FindFirst(StarChat.Core.AppClaims.DisplayName)?.Value ?? authState.User.Identity?.Name ?? "Não identificado"
            };
            await RefreshAdminStatus();

            // Os nomes no token ficam desatualizados se um administrador alterou o usuário.
            UserDTO? me = await ChatService.GetCurrentUserAsync();
            if (me != null)
            {
                currentUser.UserName = me.UserName;
                currentUser.DisplayName = me.DisplayName;
            }

            // A aparência da conta vale sobre a cópia do navegador (que pode ser de outro usuário ou de outra época).
            await ThemeState.LoadFromAccountAsync();

            string? token = await AuthService.GetValidTokenAsync();
            if (string.IsNullOrEmpty(token))
            {
                await AuthService.ClearLocalSessionAsync();
                Navigation.NavigateTo("/");
                return;
            }

            var result = await ChatService.GetMessages(token);
            if (result.Success)
            {
                MergeRecentMessages(result.Data!);
                SetOlderHistoryCursor(result.Data!, ChatService.PageSize);
            }
            else
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);

            var resultJoin = await ChatService.JoinChatAsync();
            if (!resultJoin.Success)
                Snackbar.Add(string.Join("\n", resultJoin.Errors), Severity.Error);
            _callPanel?.ShowRingingCall();
            await LoadNotificationPreferenceAsync();
            await InitializeStatusAsync();
            await LoadSoundPreferenceAsync();

            BuildChatGroups();
            _historyReady = true;
            await RefreshConversationsAsync();
            await RefreshThreadSummariesAsync();
            await ConsumeInviteLinkAsync();
            await ScrollToBottom();
            await MarkActiveReadAsync();

            try
            {
                await BlockEnterNewLineAsync();
                await SendMessageTextField.FocusAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Circuito desconectado antes do término da inicialização.
            }
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
                await Task.WhenAll(LoadUserTimeZoneAsync(), InitializeImagePasteAsync(), WatchConversationVisibilityAsync());

            if (_focusComposerAfterRender)
            {
                _focusComposerAfterRender = false;
                try { await JSRuntime.InvokeVoidAsync("starChatHistory.focusComposer", MessageInputId); }
                catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException) { }
            }

            if (_scrollAfterRender && _historicalMessages == null)
            {
                _scrollAfterRender = false;
                try
                {
                    await JSRuntime.InvokeVoidAsync("starChatHistory.scrollToBottom");
                }
                catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
                {
                    // A próxima atualização pode tentar novamente quando o circuito voltar.
                }
            }

            if (_focusMessageId is { } id)
            {
                _focusMessageId = null;
                try
                {
                    await JSRuntime.InvokeVoidAsync("starChatHistory.focusMessage", MessageElementId(id));
                }
                catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
                {
                    // O destino ainda ficará destacado se o navegador voltar depois.
                }
            }
        }

        /// <summary>Impede que o Enter (sem Shift) insira uma quebra de linha no campo; o envio é feito em <see cref="HandleKeyDown"/>.</summary>
        private async Task BlockEnterNewLineAsync()
        {
            await JSRuntime.InvokeVoidAsync("eval",
                @"if (!window.__chatEnterBlocked) {
                    window.__chatEnterBlocked = true;
                    document.addEventListener('keydown', e => {
                        if (e.key === 'Enter' && !e.shiftKey && !e.isComposing && e.target.closest && e.target.closest('.chat-input')) e.preventDefault();
                    }, true);
                }");
        }

        #endregion

        #region Time Zone

        // Fuso do navegador do usuário; enquanto não é obtido (ex.: prerender), os horários ficam em UTC.
        private TimeZoneInfo? _userTimeZone;

        /// <summary>Dados de fuso retornados pelo navegador.</summary>
        private sealed class BrowserTimeZone
        {
            public string? Id { get; set; }
            public int Offset { get; set; }
        }

        /// <summary>Obtém o fuso do navegador (o servidor roda em UTC) e redesenha os horários das mensagens.</summary>
        private async Task LoadUserTimeZoneAsync()
        {
            try
            {
                BrowserTimeZone browserTimeZone = await JSRuntime.InvokeAsync<BrowserTimeZone>("eval",
                    "({ id: Intl.DateTimeFormat().resolvedOptions().timeZone, offset: new Date().getTimezoneOffset() })");

                _userTimeZone = ResolveTimeZone(browserTimeZone);
                // A virada do dia depende do fuso: separadores e grupos são recalculados.
                BuildChatGroups();
                StateHasChanged();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Sem o fuso do navegador, os horários continuam em UTC.
            }
        }

        /// <summary>Converte o id IANA do navegador; se o contêiner não o conhecer, usa o offset atual como reserva.</summary>
        private static TimeZoneInfo ResolveTimeZone(BrowserTimeZone browserTimeZone)
        {
            if (!string.IsNullOrWhiteSpace(browserTimeZone.Id))
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(browserTimeZone.Id);
                }
                catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
                {
                    // Cai no offset abaixo.
                }
            }

            // getTimezoneOffset é positivo a oeste de UTC (Brasília = 180), por isso o sinal invertido.
            TimeSpan offset = TimeSpan.FromMinutes(-browserTimeZone.Offset);
            string name = $"UTC{(offset < TimeSpan.Zero ? "-" : "+")}{offset:hh\\:mm}";
            return TimeZoneInfo.CreateCustomTimeZone(name, offset, name, name);
        }

        /// <summary>Converte uma data para o fuso do usuário (UTC enquanto ele não é conhecido); <see cref="DateTimeKind.Unspecified"/> é tratado como UTC.</summary>
        private DateTime ToUserTime(DateTime date)
        {
            DateTime utc = date.Kind == DateTimeKind.Local
                ? date.ToUniversalTime()
                : DateTime.SpecifyKind(date, DateTimeKind.Utc);

            return _userTimeZone == null ? utc : TimeZoneInfo.ConvertTimeFromUtc(utc, _userTimeZone);
        }

        /// <summary>Formata o horário da mensagem no fuso do usuário.</summary>
        private string FormatTime(DateTime sentAt) => ToUserTime(sentAt).ToShortTimeString();

        /// <summary>Cultura usada no texto dos separadores de data.</summary>
        private static readonly System.Globalization.CultureInfo PtBR = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Texto do separador de um dia (já no fuso do usuário): "Hoje", "Ontem" ou a data por extenso (ex.: "18 de novembro de 2026").</summary>
        private string FormatDaySeparator(DateTime day)
        {
            DateTime today = ToUserTime(DateTime.UtcNow).Date;

            if (day == today) return "Hoje";
            if (day == today.AddDays(-1)) return "Ontem";
            return day.ToString("d 'de' MMMM 'de' yyyy", PtBR);
        }

        #endregion

        #region Event Handlers
        // Os eventos chegam na thread de quem publicou (pode ser outro circuito): o estado da tela só muda dentro de InvokeAsync.

        public void OnMessageReceived(ChatMessage message) => InvokeAsync(async () =>
        {
            if (message.UserId != null)
                _typing.Update(message.ConversationId, message.UserId, message.DisplayName, false, DateTime.UtcNow);
            await NotifyGeneralMessageAsync(message);
            await PlayMessageSoundAsync(message);

            // A mensagem pode já ter vindo na carga inicial, feita depois da inscrição nos eventos.
            if (_activeConversationId != message.ConversationId || Messages.Any(m => m.Id == message.Id)) return;

            Messages.Add(message);
            BuildChatGroups();
            StateHasChanged();

            if (currentUser.Id.Length > 0 && message.UserId != currentUser.Id)
                await NotifyChatTabAsync();

            if (_historicalMessages == null && !_synchronizingHistory)
                await ScrollToBottom();
            await MarkActiveReadAsync();
        });

        private async Task NotifyChatTabAsync()
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("chatTabNotifications.messageReceived");
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
            {
                // A atualização do chat pode continuar se o título da aba estiver indisponível.
            }
        }

        public void OnStateChanged() => InvokeAsync(StateHasChanged);

        public void OnMessageDeleted(long messageId) => InvokeAsync(() =>
        {
            if (_activeConversationId != ConversationDTO.GeneralId) return;
            _deletedDuringSync?.Add(messageId);
            Messages.RemoveAll(m => m.Id == messageId);
            _historicalMessages?.RemoveAll(m => m.Id == messageId);
            foreach (ChatMessage message in LoadedMessages.Where(m => m.ReplyTo?.Id == messageId))
                message.ReplyTo = null;

            if (_replyTarget?.Id == messageId)
                _replyTarget = null;

            BuildChatGroups();
            StateHasChanged();
        });

        public void OnChatCleared() => InvokeAsync(() =>
        {
            if (_activeConversationId != ConversationDTO.GeneralId) return;
            _historyGeneration++;
            Messages.Clear();
            _historicalMessages = null;
            _replyTarget = null;
            hasMoreMessages = false;
            _historyLowerBound = 0;
            BuildChatGroups();
            StateHasChanged();
        });

        // Começa pelo papel do token e é corrigido com o que a API diz (o token pode estar desatualizado).
        private bool _isAdmin;
        private bool IsAdmin => _isAdmin;

        /// <summary>Mudança de perfil anunciada em tela cheia.</summary>
        private enum RoleBanner { None, Promoted, Demoted }

        private RoleBanner _roleBanner = RoleBanner.None;

        /// <summary>Tempo que o banner de mudança de perfil fica na tela antes de fechar sozinho.</summary>
        private static readonly TimeSpan RoleBannerDuration = TimeSpan.FromSeconds(10);

        /// <param name="announceChange">Só vale quando a mudança acabou de ser feita por um administrador (evento ao vivo): na carga inicial, o perfil que a API devolve não é anunciado.</param>
        private async Task RefreshAdminStatus(bool announceChange = false)
        {
            var result = await ChatService.GetRolesAsync();
            if (!result.Success) return;

            bool wasAdmin = _isAdmin;
            _isAdmin = result.Data!.Contains(StarChat.Core.AppRoles.Admin);
            await InvokeAsync(StateHasChanged);

            if (announceChange && wasAdmin != _isAdmin)
                await ShowRoleBannerAsync(_isAdmin ? RoleBanner.Promoted : RoleBanner.Demoted);
        }

        private async Task ShowRoleBannerAsync(RoleBanner banner)
        {
            _roleBanner = banner;
            await InvokeAsync(StateHasChanged);

            // Fecha sozinho; se o usuário já fechou ou outro banner entrou no lugar, não faz nada.
            await Task.Delay(RoleBannerDuration);
            if (_roleBanner == banner)
                await DismissRoleBanner();
        }

        private Task DismissRoleBanner()
        {
            if (_roleBanner == RoleBanner.None) return Task.CompletedTask;

            _roleBanner = RoleBanner.None;
            return InvokeAsync(StateHasChanged);
        }

        private void OnRolesChanged() => _ = InvokeAsync(async () =>
        {
            await RefreshAdminStatus(announceChange: true);
            await RefreshConversationsAsync();
        });

        private async Task ClearChat()
        {
            bool? confirmed = await DialogService.ShowMessageBox(
                "Apagar histórico da sala Geral",
                "Esta ação remove permanentemente todas as mensagens e anexos da sala Geral. Deseja continuar?",
                yesText: "Apagar tudo",
                cancelText: "Cancelar");

            if (confirmed != true) return;

            var result = await ChatService.ClearChat();
            if (!result.Success)
                Snackbar.Add(result.Errors[0], Severity.Error);
        }

        /// <summary>Atualiza o nome de exibição nas mensagens já exibidas (o histórico salvo já vem com o nome atual da API).</summary>
        private void OnUserRenamed(string userId, string oldName, string newName) => InvokeAsync(() =>
        {
            foreach (ChatMessage message in LoadedMessages.Where(m => m.UserId == userId))
                message.DisplayName = newName;

            foreach (ChatMessage message in LoadedMessages)
            {
                if (message.ReplyTo is { } reference && reference.UserId == userId)
                    message.ReplyTo = reference with { DisplayName = newName };
            }

            if (userId == currentUser?.Id)
                currentUser.DisplayName = newName;
            else
                Snackbar.Add($"{oldName} agora se chama {newName}", Severity.Info);

            StateHasChanged();
            _ = RefreshConversationsAsync();
        });

        private void OnUserDeleted(string userId) => InvokeAsync(() =>
        {
            _deletedUserIds.Add(userId);
            foreach (ChatMessage message in LoadedMessages)
                message.Reactions.RemoveAll(reaction => reaction.UserId == userId);
            BuildChatGroups();
            StateHasChanged();
            _ = RefreshConversationsAsync();
        });

        /// <summary>Conta excluída ou banida por um administrador: encerra a sessão e volta para o login.</summary>
        private void OnAccountRemoved(string reason, bool banned) => InvokeAsync(async () =>
        {
            _banReason = reason;
            _banned = banned;
            _deleted = !banned;
            StateHasChanged();

            // Deixa o banner (banimento ou exclusão) na tela por alguns segundos e então volta para o login.
            await Task.Delay(TimeSpan.FromSeconds(12));
            await LeaveAfterBan();
        });

        private void OnSessionsDisconnected() => InvokeAsync(async () =>
        {
            if (!ChatService.IsConnected) return;

            ChatService.LeaveChat();
            Snackbar.Add("Um administrador desconectou sua sessão. Entre novamente para voltar ao chat.", Severity.Info);
            await AuthService.ClearLocalSessionAsync();
            Navigation.NavigateTo("/");
        });

        private bool _banned;
        private bool _deleted;
        private string _banReason = string.Empty;

        /// <summary>Encerra a sessão do usuário banido e volta para o login.</summary>
        private async Task LeaveAfterBan()
        {
            if (!_banned && !_deleted) return;

            _banned = false;
            _deleted = false;
            await AuthService.LogoutAsync();
            Navigation.NavigateTo("/");
        }

        private async Task ShowEditProfileDialog()
        {
            var dialog = await DialogService.ShowAsync<EditProfileDialog>(
                "Editar perfil",
                new DialogParameters
                {
                    [nameof(EditProfileDialog.CurrentUserId)] = currentUser.Id,
                    [nameof(EditProfileDialog.CurrentUserName)] = currentUser.UserName,
                    [nameof(EditProfileDialog.CurrentDisplayName)] = currentUser.DisplayName
                },
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });

            DialogResult? result = await dialog.Result;
            if (result == null || result.Canceled || result.Data is not UpdateUserDTO profile) return;

            currentUser.UserName = profile.UserName;
            Snackbar.Add("Perfil alterado com sucesso.", Severity.Success);

            try
            {
                await ChatService.NotifyUserRenamedAsync();
            }
            catch
            {
                // O nome já mudou na API; os outros verão o nome novo ao recarregar.
            }

            // Garante a tela local atualizada mesmo se o aviso pelo barramento não for publicado.
            OnUserRenamed(currentUser.Id, currentUser.DisplayName, profile.DisplayName);
        }

        private async Task ShowManageUsersDialog()
        {
            await DialogService.ShowAsync<ManageUsersDialog>(
                "Usuários",
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.Medium, FullWidth = true });
        }

        private async Task LoadOlderMessages()
        {
            if (_loadingMore || _synchronizingHistory || Messages.Count == 0) return;
            _loadingMore = true;
            long before = Messages.Min(message => message.Id);
            long conversationId = _activeConversationId;
            int generation = _historyGeneration;

            try
            {
                // Guarda a altura atual para manter a posição de leitura depois de inserir mensagens no topo.
                double previousHeight = await JSRuntime.InvokeAsync<double>("eval",
                    "(function(){const el=document.querySelector('.chat-messages');return el?el.scrollHeight:0;})()");

                string? token = await AuthService.GetValidTokenAsync();
                var result = await ChatService.GetMessages(token, before: before, conversationId: conversationId);
                if (generation != _historyGeneration)
                    return;

                if (!result.Success)
                {
                    Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);
                    return;
                }

                MergeRecentMessages(result.Data!);
                SetOlderHistoryCursor(result.Data!, ChatService.PageSize);
                BuildChatGroups();
                StateHasChanged();
                if (_historicalMessages == null)
                    await JSRuntime.InvokeVoidAsync("eval",
                        $"setTimeout(() => {{ const el = document.querySelector('.chat-messages'); if (el) el.scrollTop += el.scrollHeight - {previousHeight.ToString(System.Globalization.CultureInfo.InvariantCulture)}; }}, 80)");
            }
            catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
            {
                // O usuário pode tentar novamente quando o navegador reconectar.
            }
            finally
            {
                _loadingMore = false;
            }
        }

        /// <summary>Exclui a mensagem após confirmação; o administrador também pode excluir mensagens de outras pessoas.</summary>
        private async Task DeleteMessage(ChatMessage message)
        {
            bool isMine = message.UserId == currentUser.Id;
            bool? confirmed = await DialogService.ShowMessageBox(
                "Excluir mensagem",
                isMine
                    ? "Esta mensagem e seus anexos serão removidos para todos. Deseja continuar?"
                    : $"Esta mensagem de {message.DisplayName} e seus anexos serão removidos para todos. Deseja continuar?",
                yesText: "Excluir",
                cancelText: "Cancelar");

            if (confirmed != true) return;

            var result = await ChatService.DeleteMessage(message.Id, message.ConversationId);
            if (!result.Success)
                Snackbar.Add(result.Errors[0], Severity.Error);
        }

        #endregion

        /// <summary>
        /// Agrupa as mensagens por autor consecutivo e marca com um separador o primeiro grupo de cada dia (no fuso do usuário);
        /// um grupo nunca atravessa a virada do dia.
        /// </summary>
        private void BuildChatGroups()
        {
            var ordered = (_historicalMessages ?? Messages)
                .OrderBy(m => m.SentAt)
                .ToList();

            ChatGroups.Clear();

            List<ChatMessage>? currentGroup = null;
            DateTime? currentDay = null;

            foreach (ChatMessage message in ordered)
            {
                if (message.UserId is { } userId && _deletedUserIds.Contains(userId))
                {
                    message.UserId = null;
                    message.DisplayName = ChatMessageResponseDTO.DeletedUserDisplayName;
                }

                if (message.ReplyTo is { UserId: { } replyUserId } reference && _deletedUserIds.Contains(replyUserId))
                    message.ReplyTo = reference with { UserId = null, DisplayName = ChatMessageResponseDTO.DeletedUserDisplayName };

                DateTime day = ToUserTime(message.SentAt).Date;
                bool sameDay = day == currentDay;

                if (currentGroup != null && sameDay && message.UserId != null && currentGroup.Last().UserId == message.UserId)
                {
                    currentGroup.Add(message);
                    continue;
                }

                currentGroup = new List<ChatMessage> { message };
                ChatGroups.Add(new ChatMessageGroup(sameDay ? null : FormatDaySeparator(day), currentGroup));
                currentDay = day;
            }
        }

        private Task ScrollToBottom()
        {
            if (_historicalMessages != null)
                return Task.CompletedTask;

            _scrollAfterRender = true;
            StateHasChanged();
            return Task.CompletedTask;
        }

        public string GetUserChipClass(string userId)
        {
            return userId == currentUser?.Id ? "user-chip own-chip" : "user-chip";
        }

        private async Task HandleKeyDown(KeyboardEventArgs e)
        {
            if (e.Key == "Enter" && !e.ShiftKey && CanSend)
            {
                await SendMessage();
                await SendMessageTextField.FocusAsync();
            }
        }

        private bool CanChangeReply => !_loading && !_recordingAudio && !_banned && !_deleted;

        private async Task StartReplyAsync(ChatMessage message)
        {
            if (!CanChangeReply || !(_historicalMessages ?? Messages).Contains(message)) return;

            _replyTarget = message;
            await SendMessageTextField.FocusAsync();
        }

        private async Task CancelReplyAsync()
        {
            if (!CanChangeReply) return;

            _replyTarget = null;
            await SendMessageTextField.FocusAsync();
        }

        private static string ReplyPreview(string? text, bool isSticker, int attachmentCount, string? contentType)
        {
            if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
            if (isSticker) return "Figurinha";
            if (attachmentCount > 1) return $"{attachmentCount} anexos";
            if (contentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true) return "Imagem";
            if (contentType?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) == true) return "Áudio";
            return "Anexo";
        }

        private async Task SignOut()
        {
            ChatService.LeaveChat();
            await AuthService.LogoutAsync();
            Navigation.NavigateTo("/");
        }

        #region Files

        private async Task OpenImages(int selectedIndex, List<ChatMessageAttachment> attachments)
        {
            foreach (ChatMessageAttachment attachment in attachments)
            {
                if (attachment.ConversationId != _activeConversationId) return;
                PressignedURL? result = await ValidatePressignedURL(attachment);
                if (result == null || attachment.ConversationId != _activeConversationId) return;

                attachment.PresignedURL = result;
            }

            var dialog = await DialogService.ShowAsync<MediaViewerDialog>(
                "",
                new DialogParameters
                {
                    ["Attachments"] = attachments,
                    ["InitialIndex"] = selectedIndex,
                    [nameof(MediaViewerDialog.OnImageError)] = EventCallback.Factory.Create<ChatMessageAttachment>(this, RenewAttachmentURL)
                },
                new DialogOptions
                {
                    CloseOnEscapeKey = true,
                    MaxWidth = MaxWidth.Medium,
                    FullWidth = true,
                    CloseButton = true
                });
            await TrackConversationDialogAsync(dialog);
        }

        private async Task OpenFile(ChatMessageAttachment attachment)
        {
            if (attachment.ConversationId != _activeConversationId) return;
            PressignedURL? result = await ValidatePressignedURL(attachment);
            if (result == null || attachment.ConversationId != _activeConversationId) return;

            attachment.PresignedURL = result;

            if (IsPdf(attachment.ContentType))
            {
                var dialog = await DialogService.ShowAsync<PdfViewerDialog>(
                    attachment.Name,
                    new DialogParameters<PdfViewerDialog>
                    {
                        { dialog => dialog.FileName, attachment.Name },
                        { dialog => dialog.Url, result.URL }
                    },
                    new DialogOptions
                    {
                        CloseOnEscapeKey = true,
                        CloseButton = true,
                        MaxWidth = MaxWidth.Large,
                        FullWidth = true
                    });
                await TrackConversationDialogAsync(dialog);
                return;
            }

            await JSRuntime.InvokeVoidAsync("open", result.URL, "_blank");
        }

        /// <summary>Antecedência com que uma URL pré-assinada é renovada ao abrir o anexo, para não expirar logo depois de aberta.</summary>
        private static readonly TimeSpan PressignedURLRenewalMargin = TimeSpan.FromMinutes(1);

        /// <summary>URL obtida pela última renovação de cada anexo. Se ela falhar antes de expirar, não há nova tentativa.</summary>
        private readonly Dictionary<long, string> _renewedAttachmentURLs = [];

        /// <summary>Faz uma renovação por vez quando vários anexos falham ao mesmo tempo.</summary>
        private readonly SemaphoreSlim _renewAttachmentLock = new(1, 1);

        /// <summary>
        /// Renova a URL pré-assinada quando uma imagem ou um áudio não carrega.
        /// Tenta uma vez por anexo até a URL renovada expirar.
        /// </summary>
        private async Task RenewAttachmentURL(ChatMessageAttachment attachment)
        {
            // Miniatura que não carrega (ex.: expirou): volta ao original, que tem renovação própria se também falhar.
            if (attachment.ThumbnailURL != null)
            {
                attachment.ThumbnailURL = null;
                return;
            }

            string failedURL = attachment.PresignedURL.URL;
            if (_renewedAttachmentURLs.TryGetValue(attachment.Id, out string? renewedURL) && renewedURL == failedURL
                && attachment.PresignedURL.ExpirationDate > DateTime.UtcNow)
                return;

            await _renewAttachmentLock.WaitAsync();
            try
            {
                // Outro erro do mesmo anexo (ex.: no chat e no visualizador) já trocou a URL enquanto esta chamada esperava.
                if (attachment.PresignedURL.URL != failedURL) return;

                string? token = await AuthService.GetValidTokenAsync();
                var result = await ChatService.GetAttachmentURL(attachment.StorageKey, token, attachment.ConversationId);
                if (!result.Success) return;

                attachment.PresignedURL = result.Data!;
                _renewedAttachmentURLs[attachment.Id] = result.Data!.URL;
            }
            catch (Exception)
            {
                // Mantém a URL anterior caso a renovação falhe.
            }
            finally
            {
                _renewAttachmentLock.Release();
            }
        }

        private async Task<PressignedURL?> ValidatePressignedURL(ChatMessageAttachment attachment)
        {
            if (attachment.PresignedURL.ExpirationDate < DateTime.UtcNow.Add(PressignedURLRenewalMargin))
            {
                string? token = await AuthService.GetValidTokenAsync();
                var result = await ChatService.GetAttachmentURL(attachment.StorageKey, token, attachment.ConversationId);

                if (!result.Success)
                    Snackbar.Add(result.Errors[0], Severity.Error);

                return result.Data;
            }
            return attachment.PresignedURL;
        }

        private static bool IsImage(ChatMessageAttachment attachment) =>
            attachment.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

        private static bool IsPdf(string contentType) =>
            contentType.Split(';', 2)[0].Trim().Equals("application/pdf", StringComparison.OrdinalIgnoreCase);

        private static string GetAttachmentIcon(string extension, string contentType)
        {
            if (AttachmentRules.IsSourceCodeExtension(extension))
                return Icons.Material.Filled.Code;

            string mediaType = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
            return (extension.ToLowerInvariant(), mediaType) switch
            {
                (".pdf", _) or (_, "application/pdf") => Icons.Material.Filled.PictureAsPdf,
                (".zip" or ".rar", _) or (_, "application/zip" or "application/x-zip-compressed"
                    or "application/rar" or "application/vnd.rar" or "application/x-rar-compressed") => Icons.Material.Filled.Archive,
                _ => Icons.Material.Filled.InsertDriveFile
            };
        }

        private string FormatSize(long bytes)
        {
            if (bytes < 1024)
                return $"{bytes} B";

            if (bytes < 1024 * 1024)
                return $"{bytes / 1024d:F1} KB";

            return $"{bytes / (1024d * 1024d):F1} MB";
        }

        public async Task ShowUploadAttachmentsDialog()
        {
            if (!CanEditAttachments) return;

            DialogOptions dialogOptions = new()
            {
                CloseOnEscapeKey = true,
                CloseButton = true,
                MaxWidth = MaxWidth.Medium,
                FullWidth = true,
                BackdropClick = false
            };

            _editingAttachments = true;
            try
            {
                var dialog = await DialogService.ShowAsync<AttachmentUploadDialog>(
                    "Adicionar Arquivos",
                    new DialogParameters { [nameof(AttachmentUploadDialog.Initial)] = selectedFiles },
                    dialogOptions
                );
                DialogResult? result = await dialog.Result;

                if (result != null && !result.Canceled)
                {
                    selectedFiles = (List<UploadAttachment>)result.Data!;
                    await ReleaseRemovedImagePreviewsAsync();
                }
            }
            finally
            {
                _editingAttachments = false;
            }
        }

        #endregion

        private bool CanEditAttachments => !_switchingConversation && !_loading && !_recordingAudio && !_pastingImages && !_editingAttachments && !_banned && !_deleted;
        private bool CanSend => CanEditAttachments && ActiveConversation?.Blocked != true
            && (!string.IsNullOrWhiteSpace(messageInput) || selectedFiles.Count > 0);

        private void SetRecordingAudio(bool recording) => _recordingAudio = recording;

        private async Task OnAudioRecorded((UploadAttachment Audio, bool Send) recording)
        {
            if (selectedFiles.Count >= AttachmentRules.MaxFiles)
            {
                Snackbar.Add($"Limite de {AttachmentRules.MaxFiles} arquivos por mensagem.", Severity.Warning);
                return;
            }

            selectedFiles.Add(recording.Audio);
            if (recording.Send)
                await SendMessage();
        }

        private async Task SendMessage()
        {
            if (!CanSend) return;

            if (messageInput?.Length > MaxMessageLength)
            {
                Snackbar.Add("A mensagem não pode exceder 1000 caracteres.", Severity.Warning);
                return;
            }

            _loading = true;
            try
            {
                using MultipartFormDataContent multipartMessage = GenerateMultipartMessage();
                var result = await ChatService.SendMessage(multipartMessage, _activeConversationId);

                if (!result.Success)
                {
                    Snackbar.Add(result.Errors[0], Severity.Error);
                    return;
                }

                // Limpa o valor do componente (e não só o campo ligado): no Enter o MudTextField mantinha o texto antigo.
                StopTyping();
                _replyTarget = null;
                messageInput = string.Empty;
                selectedFiles = [];
                await ReleaseRemovedImagePreviewsAsync();
                await SendMessageTextField.Clear();
                await ClearMessageInputElementAsync();
                await ScrollToBottom();
            }
            catch (Exception)
            {
                Snackbar.Add("Não foi possível enviar a mensagem.", Severity.Error);
            }
            finally
            {
                _loading = false;
            }
        }

        private async Task SendSticker(long stickerId)
        {
            if (!CanEditAttachments)
            {
                Snackbar.Add("Aguarde para enviar a figurinha.", Severity.Warning);
                return;
            }

            _loading = true;
            try
            {
                var result = await ChatService.SendSticker(stickerId, _replyTarget?.Id, _activeConversationId);
                if (!result.Success)
                    Snackbar.Add(result.Errors[0], Severity.Error);
                else
                    _replyTarget = null;
            }
            catch (Exception)
            {
                Snackbar.Add("Não foi possível enviar a figurinha.", Severity.Error);
            }
            finally
            {
                _loading = false;
            }
        }

        private async Task SendGif(string gifId)
        {
            if (!CanEditAttachments)
            {
                Snackbar.Add("Aguarde para enviar o GIF.", Severity.Warning);
                return;
            }

            _loading = true;
            try
            {
                var result = await ChatService.SendGif(gifId, _replyTarget?.Id, _activeConversationId);
                if (!result.Success)
                    Snackbar.Add(result.Errors[0], Severity.Error);
                else
                {
                    _replyTarget = null;
                    await ScrollToBottom();
                }
            }
            catch (Exception)
            {
                Snackbar.Add("Não foi possível enviar o GIF.", Severity.Error);
            }
            finally
            {
                _loading = false;
            }
        }
        /// <summary>
        /// Apaga o texto direto no elemento do navegador. Com <c>Immediate</c>, o texto digitado não passa pela árvore de
        /// renderização; se ela ainda guarda o valor vazio do último envio, o Blazor não vê diferença e não atualiza o DOM.
        /// </summary>
        private async Task ClearMessageInputElementAsync()
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("eval",
                    "document.querySelectorAll('.chat-input textarea, .chat-input input').forEach(el => el.value = '')");
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Sem o navegador, não há campo para limpar.
            }
        }

        private MultipartFormDataContent GenerateMultipartMessage()
        {
            var content = new MultipartFormDataContent
            {
                { new StringContent(messageInput ?? string.Empty), "textMessage" }
            };

            foreach (var file in selectedFiles)
                AddAttachment(content, file);

            AddReplyReference(content);
            return content;
        }

        private void AddReplyReference(MultipartFormDataContent content)
        {
            if (_replyTarget is { } target)
                content.Add(new StringContent(target.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)), "replyToMessageId");
        }

        private static void AddAttachment(MultipartFormDataContent content, UploadAttachment file)
        {
            var fileContent = new ByteArrayContent(file.Bytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            content.Add(fileContent, "files", file.Name);
        }

        public async ValueTask DisposeAsync()
        {
            _historyReady = false;
            _historyGeneration++;
            CircuitConnection.Reconnected -= OnConnectionRestored;
            ChatService.OnMessageReceived -= OnMessageReceived;
            ChatService.OnMessageUpdated -= OnMessageUpdated;
            ChatService.OnPollUpdated -= OnPollUpdated;
            ChatService.OnConversationChanged -= OnConversationChanged;
            ChatService.OnConversationRead -= OnConversationRead;
            ChatService.OnPeerConversationRead -= OnPeerConversationRead;
            ChatService.OnStateChanged -= OnStateChanged;
            ChatService.OnMessageDeleted -= OnMessageDeleted;
            ChatService.OnChatCleared -= OnChatCleared;
            ChatService.OnRolesChanged -= OnRolesChanged;
            ChatService.OnUserRenamed -= OnUserRenamed;
            ChatService.OnUserDeleted -= OnUserDeleted;
            ChatService.OnAccountRemoved -= OnAccountRemoved;
            ChatService.OnSessionsDisconnected -= OnSessionsDisconnected;
            ChatService.OnTypingChanged -= OnTypingChanged;
            ChatService.OnVoiceChanged -= OnVoiceChanged;
            DisposeThreads();
            DisposeTypingTimer();
            StopTyping();

            // O ChatService pertence ao circuito (o contêiner o descarta); a tela só sai do chat.
            ChatService.LeaveChat();
            await DisposeConversationVisibilityAsync();
            try
            {
                await JSRuntime.InvokeVoidAsync("starChatHistory.stopFollowing");
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
            {
                // O navegador pode já ter encerrado o circuito.
            }
            await DisposeImagePasteAsync();
            await DisposePresenceAsync();
        }
    }
}
