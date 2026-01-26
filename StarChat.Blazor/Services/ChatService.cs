using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Data;
using StarChat.Blazor.Data.DTOs;
using StarChat.Blazor.Data.Enums;
using StarChat.Blazor.Hubs;
using StarChat.Blazor.Models;
using System.Net.Http.Headers;

namespace StarChat.Blazor.Services
{
    public class ChatService : IAsyncDisposable
    {
        private ITokenProvider _tokenProvider;
        private readonly HttpClient _httpClient;
        private readonly NavigationManager _navigationManager;
        private readonly ISnackbar _snackbar;

        private HubConnection? _hubConnection;

        public event Action<UserDTO, ChatMessage>? OnMessageReceived;
        public event Action? OnStateChanged;

        public ICollection<UserDTO> ConnectedUsers => MyHubUsers.GetAllUsers();

        public bool IsConnected => _hubConnection?.State == HubConnectionState.Connected;

        public ChatService(ITokenProvider tokenProvider, IHttpClientFactory httpClientFactory, NavigationManager navigationManager, ISnackbar snackbar)
        {
            _tokenProvider = tokenProvider;
            _httpClient = httpClientFactory.CreateClient("BaseClient");
            _navigationManager = navigationManager;
            _snackbar = snackbar;
        }

        public async Task InitializeAsync()
        {
            _hubConnection = new HubConnectionBuilder()
                .WithUrl(_navigationManager.ToAbsoluteUri("/chatHub"))
                .WithAutomaticReconnect()
                .Build();

            _hubConnection.On<UserDTO, ChatMessage, MessageType>("ReceiveMessage", (user, chatMessage, messageType) =>
            {
                OnMessageReceived?.Invoke(user, chatMessage);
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

        public async Task<Result> JoinChatAsync(UserDTO user)
        {
            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

            if (_hubConnection.State == HubConnectionState.Disconnected)
            {
                await _hubConnection.StartAsync();
                await _hubConnection.InvokeAsync("JoinChat", user);


                OnStateChanged?.Invoke();
                return Result.Ok();
            }

            return Result.Fail(["Erro ao tentar conectar ao chat."]);
        }

        public async Task<Result<List<ChatMessage>>> GetMessages(string? token, string userId)
        {
            if (token == null)
                return Result<List<ChatMessage>>.Fail(["Usuário não autenticado."]);

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var result = await _httpClient.GetAsync("chat");

            if (!result.IsSuccessStatusCode)
                return Result<List<ChatMessage>>.Fail(["Não foi possível obter as mensagens salvas."]);

            var response = await result.Content.ReadFromJsonAsync<ICollection<ChatMessageResponseDTO>>();
            if (response == null)
                return Result<List<ChatMessage>>.Fail(["Resposta inválida vinda do servidor."]);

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
                    UserName = message.UserName,
                    Content = message.Content,
                    SentAt = message.SentAt,
                    Type = MessageType.Text,
                });
            }

            return Result<List<ChatMessage>>.Ok(messages);
        }

        public async Task<Result> SendMessage(UserDTO user, string message)
        {
            ChatMessageSendDTO messageSendDTO = new()
            {
                Content = message,
            };

            var result = await PersistMessage(messageSendDTO, user.Id);
            if (!result.Success)
                return Result.Fail(result.Errors);

            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

            await _hubConnection.InvokeAsync("SendMessage", user, result.Data);

            return Result.Ok();
        }

        private async Task<Result<ChatMessage>> PersistMessage(ChatMessageSendDTO dto, string userId)
        {
            string? token = await _tokenProvider.GetTokenAsync();
            if (token == null)
                return Result<ChatMessage>.Fail(["Usuário não autenticado."]);

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var result = await _httpClient.PostAsJsonAsync("chat", dto);

            if (!result.IsSuccessStatusCode)
            {
                var errorResponse = await result.Content.ReadFromJsonAsync<ValidationErrorResponse>();
                var firstError = errorResponse?.Errors
                    .SelectMany(e => e.Value)
                    .FirstOrDefault();

                return Result<ChatMessage>.Fail(firstError ?? "Não foi possível salvar a mensagem.");
            }
                

            var response = await result.Content.ReadFromJsonAsync<ChatMessageResponseDTO>();
            if (response == null)
                return Result<ChatMessage>.Fail(["Resposta inválida vinda do servidor."]);

            return Result<ChatMessage>.Ok(new ChatMessage()
            {
                Id = response.Id,
                UserId = response.UserId,
                UserName = response.UserName,
                Content = response.Content,
                SentAt = response.SentAt,
                Type = MessageType.Text,
            });
        }

        public async Task<Result> LeaveChatAsync(UserDTO user)
        {
            if (_hubConnection == null)
                return Result.Fail(["Não foi possível estabelecer uma conexão com o servidor do chat."]);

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
