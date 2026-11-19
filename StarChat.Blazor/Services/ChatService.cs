using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Data.Entity;
using StarChat.Blazor.Hubs;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Entities;

namespace StarChat.Blazor.Services
{
    public class ChatService : IAsyncDisposable
    {
        private readonly AuthService _authService;
        private readonly HttpClient _httpClient;
        private readonly NavigationManager _navigationManager;
        private readonly ISnackbar _snackbar;

        private HubConnection? _hubConnection;

        public event Action<UserDTO, ChatMessage>? OnMessageReceived;
        public event Action? OnStateChanged;
        public event Action<long>? OnMessageDeleted;
        public event Action? OnChatCleared;
        public event Action? OnRolesChanged;
        /// <summary>Usuário trocou de nome: id, nome antigo e nome novo.</summary>
        public event Action<string, string, string>? OnUserRenamed;
        /// <summary>A conta do usuário atual foi excluída ou banida por um administrador (recebe o motivo e se foi banimento).</summary>
        public event Action<string, bool>? OnAccountRemoved;
        /// <summary>A conexão com o hub voltou depois de uma queda: a tela deve buscar as mensagens que chegaram nesse intervalo.</summary>
        public event Action? OnReconnected;

        /// <summary>Usuário que entrou no chat, reaproveitado para entrar de novo quando a conexão é refeita.</summary>
        private UserDTO? _joinedUser;

        public ICollection<UserDTO> ConnectedUsers => MyHubUsers.GetAllUsers();

        public bool IsConnected => _hubConnection?.State == HubConnectionState.Connected;

        /// <summary>A conexão caiu e está sendo refeita automaticamente.</summary>
        public bool IsReconnecting => _hubConnection?.State == HubConnectionState.Reconnecting;

        /// <summary>O usuário entrou no chat, mas a conexão caiu de vez (a reconexão automática desistiu).</summary>
        public bool IsConnectionLost => _joinedUser != null && _hubConnection?.State == HubConnectionState.Disconnected;

        private readonly string _hubBaseUrl;

        public ChatService(AuthService authService, IHttpClientFactory httpClientFactory, NavigationManager navigationManager, ISnackbar snackbar, IConfiguration configuration)
        {
            // O hub é acessado pelo próprio servidor Blazor; usar o endereço interno evita depender do host/porta
            // vistos pelo navegador (que mudam atrás de um proxy reverso).
            _hubBaseUrl = configuration["HubSettings:InternalUrl"] ?? "http://127.0.0.1:8080";
            _authService = authService;
            _httpClient = httpClientFactory.CreateClient("BaseClient");
            _navigationManager = navigationManager;
            _snackbar = snackbar;
        }

        public async Task InitializeAsync()
        {
            _hubConnection = new HubConnectionBuilder()
                .WithUrl($"{_hubBaseUrl.TrimEnd('/')}/chatHub", options =>
                {
                    options.AccessTokenProvider = () => GetValidTokenAsync();
                })
                .WithAutomaticReconnect()
                .Build();

            _hubConnection.Reconnecting += _ =>
            {
                OnStateChanged?.Invoke();
                return Task.CompletedTask;
            };

            // A conexão refeita ganha outro ConnectionId e o hub já removeu a antiga: sem um novo JoinChat o usuário some da lista de online.
            _hubConnection.Reconnected += async _ =>
            {
                if (_joinedUser != null)
                {
                    try
                    {
                        await _hubConnection.InvokeAsync("JoinChat", _joinedUser);
                    }
                    catch (HubException)
                    {
                        _snackbar.Add("Não foi possível voltar ao chat. Recarregue a página.", Severity.Error);
                    }
                }

                OnReconnected?.Invoke();
                OnStateChanged?.Invoke();
            };

            _hubConnection.Closed += _ =>
            {
                OnStateChanged?.Invoke();
                return Task.CompletedTask;
            };

            _hubConnection.On<UserDTO, ChatMessage>("ReceiveMessage", (user, chatMessage) =>
            {
                OnMessageReceived?.Invoke(user, chatMessage);
                OnStateChanged?.Invoke();
            });

            _hubConnection.On<long>("MessageDeleted", messageId =>
            {
                OnMessageDeleted?.Invoke(messageId);
                OnStateChanged?.Invoke();
            });

            _hubConnection.On("ChatCleared", () =>
            {
                OnChatCleared?.Invoke();
                OnStateChanged?.Invoke();
            });

            _hubConnection.On("RolesChanged", () =>
            {
                OnRolesChanged?.Invoke();
            });

            _hubConnection.On<string, bool>("AccountRemoved", (reason, banned) => OnAccountRemoved?.Invoke(reason, banned));

            _hubConnection.On("AdminsChanged", () => OnStateChanged?.Invoke());

            _hubConnection.On<string, string, string>("UserRenamed", (userId, oldName, newName) =>
            {
                OnUserRenamed?.Invoke(userId, oldName, newName);
                OnStateChanged?.Invoke();
            });

            _hubConnection.On<string, bool>("UserConnection", (userName, join) =>
            {
                if (join)
                    _snackbar.Add($"{userName} entrou no chat", Severity.Info);
                else
                    _snackbar.Add($"{userName} saiu do chat", Severity.Error);
                OnStateChanged?.Invoke();
            });
        }

        /// <summary>Token de acesso válido, renovado pelo refresh token quando está para vencer. A reconexão do hub e cada chamada à API usam este caminho.</summary>
        private Task<string?> GetValidTokenAsync() => _authService.GetValidTokenAsync();

        public async Task<Result> JoinChatAsync(UserDTO user)
        {
            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

            if (_hubConnection.State == HubConnectionState.Disconnected)
            {
                await _hubConnection.StartAsync();
                await _hubConnection.InvokeAsync("JoinChat", user);
                _joinedUser = user;


                OnStateChanged?.Invoke();
                return Result.Ok();
            }

            return Result.Fail(["Erro ao tentar conectar ao chat."]);
        }

        /// <summary>
        /// Busca mensagens salvas: as mais recentes, as anteriores a <paramref name="before"/> ou as posteriores a <paramref name="after"/>
        /// (sempre em ordem cronológica crescente).
        /// </summary>
        public async Task<Result<List<ChatMessage>>> GetMessages(string? token, long? before = null, int limit = PageSize, long? after = null)
        {
            if (token == null)
                return Result<List<ChatMessage>>.Fail("Usuário não autenticado.");

            var url = after != null ? $"chat?after={after}&limit={limit}"
                : before != null ? $"chat?before={before}&limit={limit}"
                : $"chat?limit={limit}";
            var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, url, token);

            if (!result.IsSuccessStatusCode)
                return Result<List<ChatMessage>>.Fail(["Não foi possível obter as mensagens salvas."]);

            var response = await result.Content.ReadFromJsonAsync<ICollection<ChatMessageResponseDTO>>();
            if (response == null)
                return Result<List<ChatMessage>>.Fail("Resposta inválida vinda do servidor.");

            List<ChatMessage> messages = [];

            var list = response.ToList();
            for (int i = 0; i < response.Count; i++)
            {
                var message = list[i];
                var previousMessage = i > 0 ? list[i - 1] : null;

                messages.Add(new ChatMessage
                {
                    Id = message.Id,
                    UserId = message.UserId,
                    DisplayName = message.DisplayName,
                    Text = message.Text,
                    Attachments = message.Attachments.Select(m => new ChatMessageAttachment()
                    {
                       Id = m.Id,
                       Name = m.Name,
                       ContentType = m.ContentType,
                       Size = m.Size,
                       StorageKey = m.StorageKey,
                       PresignedURL = AdaptUrlToPageScheme(m.PresignedURL)
                    }).ToList(),
                    SentAt = message.SentAt,
                });
            }

            return Result<List<ChatMessage>>.Ok(messages);
        }

        public const int PageSize = 50;

        public async Task<Result> DeleteMessage(long messageId)
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, $"chat/{messageId}", token);
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return Result.Fail("Você só pode excluir suas próprias mensagens.");
            if (!response.IsSuccessStatusCode)
                return Result.Fail("Não foi possível excluir a mensagem.");

            if (_hubConnection != null)
                await _hubConnection.InvokeAsync("DeleteMessage", messageId, token);

            return Result.Ok();
        }

        /// <summary>Apaga todo o histórico (somente administradores) e avisa os demais clientes.</summary>
        public async Task<Result> ClearChat()
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, "chat", token);
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                return Result.Fail("Somente administradores podem apagar o chat.");
            if (!response.IsSuccessStatusCode)
                return Result.Fail("Não foi possível apagar o chat.");

            if (_hubConnection != null)
                await _hubConnection.InvokeAsync("ClearChat", token);

            return Result.Ok();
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

        /// <summary>Avisa o usuário de que o perfil dele mudou, para a tela dele se atualizar na hora.</summary>
        /// <summary>Avisa os demais clientes que o usuário atual trocou de nome (o hub confirma o nome na API).</summary>
        public async Task NotifyUserRenamedAsync()
        {
            if (_hubConnection?.State == HubConnectionState.Connected && await GetValidTokenAsync() is { } token)
                await _hubConnection.InvokeAsync("UserRenamed", token);
        }

        /// <summary>Dados atuais do usuário (login e nome de exibição) na API (o token pode estar desatualizado após uma troca feita por um administrador).</summary>
        public async Task<UserDTO?> GetCurrentUserAsync()
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (token == null)
                    return null;

                var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "auth/me", token);
                if (!response.IsSuccessStatusCode)
                    return null;

                var body = await response.Content.ReadFromJsonAsync<APIResponse<UserDTO>>();
                return body?.Data;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Avisa o hub de que um administrador alterou o usuário (renomeou, baniu ou excluiu), para refletir ao vivo.</summary>
        public async Task NotifyUserChangedAsync(string userId)
        {
            if (_hubConnection?.State == HubConnectionState.Connected && await GetValidTokenAsync() is { } token)
                await _hubConnection.InvokeAsync("NotifyUserChanged", userId, token);
        }

        public async Task NotifyRolesChangedAsync(string userId)
        {
            if (_hubConnection?.State == HubConnectionState.Connected && await GetValidTokenAsync() is { } token)
                await _hubConnection.InvokeAsync("NotifyRolesChanged", userId, token);
        }

        /// <summary>
        /// Quando a página é acessada por HTTP, o navegador bloqueia anexos vindos de HTTPS (conteúdo misto);
        /// nesse caso troca o endereço assinado (https:9443) pelo equivalente HTTP do proxy (http:9080).
        /// </summary>
        private PressignedURL AdaptUrlToPageScheme(PressignedURL url)
        {
            if (_navigationManager.BaseUri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && url.URL.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && url.URL.Contains(":9443/", StringComparison.Ordinal))
            {
                url.URL = "http://" + url.URL["https://".Length..].Replace(":9443/", ":9080/", StringComparison.Ordinal);
            }

            return url;
        }

        public async Task<Result<PressignedURL>> GetAttachmentURL(string attachmentKey, string? token)
        {
            var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, $"chat/attachment/{attachmentKey}", token);

            if (!result.IsSuccessStatusCode)
                return Result<PressignedURL>.Fail($"Não foi possível gerar uma URL para o arquivo: {result.ReasonPhrase}");

            var response = await result.Content.ReadFromJsonAsync<PressignedURL>();
            if (response == null)
                return Result<PressignedURL>.Fail("Resposta inválida vinda do servidor.");

            return Result<PressignedURL>.Ok(AdaptUrlToPageScheme(response));
        }

        public async Task<Result> SendMessage(UserDTO user, MultipartFormDataContent multipartMessage)
        {
            var result = await PersistMessage(multipartMessage);

            if (!result.Success)
                return Result.Fail(result.Errors);

            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

            await _hubConnection.InvokeAsync("SendMessage", user, result.Data);

            return Result.Ok();
        }

        public async Task<Result<ChatMessage>> PersistMessage(MultipartFormDataContent multipartMessage)
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result<ChatMessage>.Fail("Usuário não autenticado.");

            var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Post, "chat", token, multipartMessage);

            if (!result.IsSuccessStatusCode)
            {
                var errorResponse = await result.Content.ReadFromJsonAsync<APIResponse<object>>();
                return Result<ChatMessage>.Fail(errorResponse?.Message ?? "Não foi possível salvar a mensagem.");
            }

            var response = await result.Content.ReadFromJsonAsync<APIResponse<ChatMessageResponseDTO>>();
            if (response == null)
                return Result<ChatMessage>.Fail("Resposta inválida vinda do servidor.");

            var messageResponse = response.Data!;
            return Result<ChatMessage>.Ok(new ChatMessage()
            {
                Id = messageResponse.Id,
                UserId = messageResponse.UserId,
                DisplayName = messageResponse.DisplayName,
                Text = messageResponse.Text,
                Attachments = messageResponse.Attachments.Select(a => new ChatMessageAttachment
                {
                    Id = a.Id,
                    Name = a.Name,
                    ContentType = a.ContentType,
                    Size = a.Size,
                    StorageKey = a.StorageKey,
                    PresignedURL = AdaptUrlToPageScheme(a.PresignedURL)
                }).ToList(),
                SentAt = messageResponse.SentAt,
            });
        }

        public async Task<Result> LeaveChatAsync(UserDTO user)
        {
            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

            _joinedUser = null;
            await _hubConnection.StopAsync();
            OnStateChanged?.Invoke();
            return Result.Ok();
        }

        public async ValueTask DisposeAsync()
        {
            if (_hubConnection != null)
                await _hubConnection.DisposeAsync();
        }
    }
}
