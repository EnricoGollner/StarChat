using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services
{
    /// <summary>
    /// Barramento de eventos do chat em memória, compartilhado por todos os circuitos (singleton). Substitui o hub SignalR:
    /// como todos os circuitos rodam no mesmo processo, basta avisar os <see cref="ChatService"/> inscritos.
    /// Só deve ser chamado depois de a API confirmar a operação; os eventos não validam nada.
    /// Também guarda a presença (quem está no chat), indexada por sessão (instância do <see cref="ChatService"/>, uma por circuito),
    /// para que um usuário com várias abas conte uma vez só.
    /// </summary>
    public class ChatEventBus
    {
        private readonly ILogger<ChatEventBus> _logger;

        /// <summary>Usuário de cada sessão no chat. Os <see cref="UserDTO"/> guardados nunca são alterados, apenas substituídos.</summary>
        private readonly Dictionary<Guid, UserDTO> _sessions = [];
        private readonly Dictionary<string, long> _sessionVersions = [];
        /// <summary>Sessões sem atividade há um tempo; o usuário só aparece como ausente quando todas as sessões dele estão assim.</summary>
        private readonly HashSet<Guid> _idleSessions = [];
        /// <summary>Quando cada usuário saiu do chat pela última vez (em memória; zera ao reiniciar o servidor).</summary>
        private readonly Dictionary<string, DateTime> _lastSeen = [];
        private readonly Lock _presenceLock = new();

        public ChatEventBus(ILogger<ChatEventBus> logger)
        {
            _logger = logger;
        }

        /// <summary>Mensagem salva na API (cada assinante monta a própria cópia da mensagem).</summary>
        public event Action<ChatMessageResponseDTO>? MessageReceived;
        public event Action<ChatMessageUpdateDTO>? MessageUpdated;
        /// <summary>Votos ou encerramento de uma enquete da sala Geral (o estado completo da enquete).</summary>
        public event Action<PollUpdateDTO>? PollUpdated;
        public event Action<long, bool>? ConversationChanged;
        public event Action<string>? ConversationRead;
        /// <summary>Mensagem excluída na API (recebe o id).</summary>
        public event Action<long>? MessageDeleted;
        /// <summary>Histórico apagado na API.</summary>
        public event Action? ChatCleared;
        /// <summary>Os papéis de um usuário mudaram (recebe o id); o circuito dele relê os papéis na API.</summary>
        public event Action<string>? RolesChanged;
        /// <summary>
        /// A foto de perfil de um usuário mudou (recebe o id). Não carrega o endereço: cada circuito busca o seu na API,
        /// com o próprio token e adaptado ao esquema da própria página.
        /// </summary>
        public event Action<string>? AvatarChanged;
        /// <summary>O perfil de administrador de algum usuário online mudou (a estrela na lista de conectados).</summary>
        public event Action? AdminsChanged;
        /// <summary>Usuário trocou de nome: id, nome antigo e nome novo.</summary>
        public event Action<string, string, string>? UserRenamed;
        /// <summary>Conta excluída ou banida por um administrador: id do usuário, motivo e se foi banimento.</summary>
        public event Action<string, string, bool>? AccountRemoved;
        public event Action<string, long>? SessionsDisconnected;
        /// <summary>Usuário entrou no chat (primeira sessão) ou saiu (última sessão): nome de exibição e se entrou.</summary>
        public event Action<string, bool>? UserConnectionChanged;
        /// <summary>O status ou o texto de status de algum usuário online mudou (a lista de conectados é redesenhada).</summary>
        public event Action? StatusChanged;
        /// <summary>Usuário começou ou parou de digitar em uma conversa: id da conversa, id e nome do usuário e se está digitando.</summary>
        public event Action<long, string, string, bool>? TypingChanged;
        /// <summary>Um fio recebeu resposta: id da conversa e da mensagem raiz. Não carrega conteúdo; cada circuito relê a API.</summary>
        public event Action<long, long>? ThreadChanged;

        #region Publicação

        /// <summary>Publica uma mensagem que a API acabou de salvar.</summary>
        public void PublishMessageReceived(ChatMessageResponseDTO message) => Raise(MessageReceived, h => h(message), nameof(MessageReceived));
        public void PublishMessageUpdated(ChatMessageUpdateDTO update) => Raise(MessageUpdated, h => h(update), nameof(MessageUpdated));
        public void PublishPollUpdated(PollUpdateDTO update) => Raise(PollUpdated, h => h(update), nameof(PollUpdated));
        public void PublishThreadChanged(long conversationId, long rootId) =>
            Raise(ThreadChanged, h => h(conversationId, rootId), nameof(ThreadChanged));
        public void PublishConversationChanged(long id, bool reload) =>
            Raise(ConversationChanged, h => h(id, reload), nameof(ConversationChanged));
        public void PublishConversationRead(string userId) =>
            Raise(ConversationRead, h => h(userId), nameof(ConversationRead));

        /// <summary>Publica a exclusão de uma mensagem confirmada pela API.</summary>
        public void PublishMessageDeleted(long messageId) => Raise(MessageDeleted, h => h(messageId), nameof(MessageDeleted));

        /// <summary>Publica que a API apagou todo o histórico.</summary>
        public void PublishChatCleared() => Raise(ChatCleared, h => h(), nameof(ChatCleared));

        /// <summary>Avisa o usuário (em todas as abas) de que os papéis dele mudaram. Não carrega dado nenhum: o destino confirma na API.</summary>
        public void PublishRolesChanged(string userId) => Raise(RolesChanged, h => h(userId), nameof(RolesChanged));

        /// <summary>Avisa todos os circuitos de que a foto do usuário mudou, depois de a API confirmar o envio ou a remoção.</summary>
        public void PublishAvatarChanged(string userId) => Raise(AvatarChanged, h => h(userId), nameof(AvatarChanged));

        /// <summary>
        /// Avisa que o usuário da sessão está (ou deixou de estar) digitando. A identidade vem da presença (confirmada na API),
        /// nunca de quem chama; sessão fora do chat não publica nada. Quem recebe só exibe conversas da própria lista.
        /// </summary>
        public void PublishTyping(Guid sessionId, long conversationId, bool typing)
        {
            UserDTO? user;
            lock (_presenceLock)
                _sessions.TryGetValue(sessionId, out user);

            if (user != null)
                Raise(TypingChanged, h => h(conversationId, user.Id, user.DisplayName, typing), nameof(TypingChanged));
        }

        public void PublishSessionsDisconnected(string userId, long sessionVersion)
        {
            lock (_presenceLock)
            {
                if (_sessionVersions.GetValueOrDefault(userId) >= sessionVersion)
                    return;

                _sessionVersions[userId] = sessionVersion;
            }

            Raise(SessionsDisconnected, h => h(userId, sessionVersion), nameof(SessionsDisconnected));
        }

        #endregion

        #region Presença

        /// <summary>Usuários no chat, sem repetir quem está com mais de uma aba aberta.</summary>
        public IReadOnlyList<UserDTO> GetOnlineUsers()
        {
            lock (_presenceLock)
            {
                return _sessions.GroupBy(s => s.Value.Id).Select(group =>
                {
                    UserDTO user = group.First().Value;
                    bool allIdle = group.All(s => _idleSessions.Contains(s.Key));
                    return user.Status == UserStatus.Online && allIdle ? Copy(user, user.DisplayName, user.IsAdmin, UserStatus.Away, user.StatusText) : user;
                }).ToList();
            }
        }

        /// <summary>Última vez (UTC) em que o usuário saiu do chat, ou null se nunca saiu desde que o servidor iniciou.</summary>
        public DateTime? GetLastSeen(string userId)
        {
            lock (_presenceLock)
                return _lastSeen.TryGetValue(userId, out DateTime seen) ? seen : null;
        }

        /// <summary>Registra a sessão no chat e avisa a entrada se for a primeira sessão do usuário.</summary>
        public bool TryJoin(Guid sessionId, UserDTO user, long sessionVersion)
        {
            UserDTO entry = Copy(user, user.DisplayName, user.IsAdmin);
            bool firstSession;

            lock (_presenceLock)
            {
                _idleSessions.Remove(sessionId);
                if (_sessionVersions.GetValueOrDefault(user.Id) > sessionVersion)
                    return false;

                firstSession = !_sessions.Any(s => s.Key != sessionId && s.Value.Id == entry.Id);
                _sessions[sessionId] = entry;
            }

            if (firstSession && entry.Status != UserStatus.Invisible)
                RaiseUserConnection(entry.DisplayName, true);

            return true;
        }

        /// <summary>Remove a sessão do chat e avisa a saída se era a última sessão do usuário. Pode ser chamado mais de uma vez.</summary>
        public void Leave(Guid sessionId)
        {
            string displayName;
            bool lastSession;
            bool invisible;

            lock (_presenceLock)
            {
                _idleSessions.Remove(sessionId);
                if (!_sessions.Remove(sessionId, out UserDTO? removed))
                    return;

                invisible = removed.Status == UserStatus.Invisible;
                string userId = removed.Id;
                displayName = removed.DisplayName;
                lastSession = !_sessions.Values.Any(u => u.Id == userId);
                if (lastSession)
                    _lastSeen[userId] = DateTime.UtcNow;
            }

            if (lastSession && !invisible)
                RaiseUserConnection(displayName, false);
        }

        /// <summary>Atualiza o status e o texto de status em todas as sessões do usuário e avisa os demais. Entrar ou sair do modo invisível conta como entrar ou sair do chat.</summary>
        public void SetStatus(string userId, UserStatus status, string? statusText)
        {
            string? displayName = null;
            UserStatus? previous = null;

            lock (_presenceLock)
            {
                foreach (var (sessionId, user) in _sessions.Where(s => s.Value.Id == userId).ToList())
                {
                    displayName = user.DisplayName;
                    previous = user.Status;
                    _sessions[sessionId] = Copy(user, user.DisplayName, user.IsAdmin, status, statusText);
                }
            }

            if (displayName == null)
                return;

            if (previous == UserStatus.Invisible && status != UserStatus.Invisible)
                RaiseUserConnection(displayName, true);
            else if (previous != UserStatus.Invisible && status == UserStatus.Invisible)
                RaiseUserConnection(displayName, false);

            Raise(StatusChanged, h => h(), nameof(StatusChanged));
        }

        /// <summary>Marca a sessão como parada (sem atividade) ou ativa de novo, o que pode mudar o usuário entre online e ausente.</summary>
        public void SetSessionIdle(Guid sessionId, bool idle)
        {
            lock (_presenceLock)
            {
                if (!_sessions.ContainsKey(sessionId) || (idle ? !_idleSessions.Add(sessionId) : !_idleSessions.Remove(sessionId)))
                    return;
            }

            Raise(StatusChanged, h => h(), nameof(StatusChanged));
        }

        /// <summary>Atualiza o nome de exibição em todas as sessões do usuário e avisa a troca. Não faz nada se ele não estiver online ou o nome não mudou.</summary>
        public void RenameUser(string userId, string newDisplayName)
        {
            string? previousName = null;

            lock (_presenceLock)
            {
                foreach (var (sessionId, user) in _sessions.Where(s => s.Value.Id == userId).ToList())
                {
                    previousName = user.DisplayName;
                    _sessions[sessionId] = Copy(user, newDisplayName, user.IsAdmin);
                }
            }

            if (previousName is { } oldName && oldName != newDisplayName)
                Raise(UserRenamed, h => h(userId, oldName, newDisplayName), nameof(UserRenamed));
        }

        /// <summary>Atualiza o perfil de administrador em todas as sessões do usuário e avisa os demais para redesenhar a lista.</summary>
        public void SetAdmin(string userId, bool isAdmin)
        {
            lock (_presenceLock)
            {
                foreach (var (sessionId, user) in _sessions.Where(s => s.Value.Id == userId).ToList())
                    _sessions[sessionId] = Copy(user, user.DisplayName, isAdmin);
            }

            Raise(AdminsChanged, h => h(), nameof(AdminsChanged));
        }

        /// <summary>Avisa o usuário de que a conta foi excluída ou banida, tira todas as sessões dele do chat e avisa a saída se ele estava online.</summary>
        public void RemoveUser(string userId, string reason, bool banned)
        {
            Raise(AccountRemoved, h => h(userId, reason, banned), nameof(AccountRemoved));

            string? displayName = null;
            bool invisible = false;
            lock (_presenceLock)
            {
                foreach (var (sessionId, user) in _sessions.Where(s => s.Value.Id == userId).ToList())
                {
                    displayName = user.DisplayName;
                    invisible = user.Status == UserStatus.Invisible;
                    _sessions.Remove(sessionId);
                    _idleSessions.Remove(sessionId);
                }
            }

            if (displayName is { } name && !invisible)
                RaiseUserConnection(name, false);
        }

        /// <summary>Cópia com apenas os dados exibidos na lista de conectados (sem token).</summary>
        private static UserDTO Copy(UserDTO user, string displayName, bool isAdmin) =>
            Copy(user, displayName, isAdmin, user.Status, user.StatusText);

        private static UserDTO Copy(UserDTO user, string displayName, bool isAdmin, UserStatus status, string? statusText) =>
            new() { Id = user.Id, UserName = user.UserName, DisplayName = displayName, IsAdmin = isAdmin, Status = status, StatusText = statusText };

        private void RaiseUserConnection(string displayName, bool joined) =>
            Raise(UserConnectionChanged, h => h(displayName, joined), nameof(UserConnectionChanged));

        #endregion

        /// <summary>
        /// Chama cada assinante separadamente: a falha de um (ex.: circuito já encerrado) é registrada e não impede os demais.
        /// Os eventos são disparados fora do lock da presença, na thread de quem publicou.
        /// </summary>
        private void Raise<THandler>(THandler? handler, Action<THandler> invoke, string eventName) where THandler : Delegate
        {
            if (handler == null)
                return;

            foreach (THandler subscriber in handler.GetInvocationList().Cast<THandler>())
            {
                try
                {
                    invoke(subscriber);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Falha em um assinante do evento {Event} do chat.", eventName);
                }
            }
        }
    }
}
