using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Services;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Data.DTOs;
using StarChat.Blazor.Data.Enums;
using StarChat.Blazor.Models;
using StarChat.Blazor.Services;
using System.Security.Claims;
using System.Threading.Tasks;

namespace StarChat.Blazor.Components.Pages
{
    public partial class Chat : IAsyncDisposable
    {
        [Inject]
        public ITokenProvider TokenProvider{ get; set; } = null!;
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

        private AuthenticationState? authState;
        private UserDTO currentUser = null!;

        private List<ChatMessage> Messages = [];
        private List<List<ChatMessage>> ChatGroups = [];

        private MudTextField<string> sendMessageTextField = null!;
        private string? messageInput;

        private bool _loading = false;

        #region Lifecycle Methods

        protected override async Task OnInitializedAsync()
        {
            await ChatService.InitializeAsync();

            ChatService.OnMessageReceived += OnMessageReceived;
            ChatService.OnStateChanged += OnStateChanged;

            authState = await AuthStateProvider.GetAuthenticationStateAsync();
            currentUser = new UserDTO
            {
                Id = authState.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty,
                UserName = authState.User.Identity?.Name ?? "Não identificado"
            };

            string? token = await TokenProvider.GetTokenAsync();

            var result = await ChatService.GetMessages(token, currentUser.Id);
            if (!result.Success)
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);

            Messages.AddRange(result.Data!);

            var resultJoin = await ChatService.JoinChatAsync(currentUser);
            if (!resultJoin.Success)
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);

            BuildChatGroups();

            await sendMessageTextField.FocusAsync();
            await ScrollToBottom();

            // TODO - VERIFICAR MAIS TRATATIVAS
        }

        #endregion

        private void BuildChatGroups()
        {
            var ordered = Messages
            .OrderBy(m => m.SentAt)
            .ToList();

            ChatGroups.Clear();

            List<ChatMessage>? currentGroup = null;

            foreach (var message in ordered)
            {
                if (currentGroup == null)
                {
                    currentGroup = new List<ChatMessage> { message };
                    ChatGroups.Add(currentGroup);
                    continue;
                }

                var last = currentGroup.Last();

                bool sameUser = last.UserId == message.UserId;
                bool closeInTime = (message.SentAt - last.SentAt).TotalMinutes <= 5;

                if (sameUser && closeInTime)
                {
                    currentGroup.Add(message);
                }
                else
                {
                    currentGroup = new List<ChatMessage> { message };
                    ChatGroups.Add(currentGroup);
                }
            }
        }

        private async Task ScrollToBottom()
        {
            await JSRuntime.InvokeVoidAsync("eval",
                @"setTimeout(() => { 
                    const el = document.querySelector('.chat-messages'); 
                    if(el) el.scrollTop = el.scrollHeight; 
                }, 50)");
        }

        public string GetUserChipClass(string userId)
        {
            return userId == currentUser?.Id ? "user-chip own-chip" : "user-chip";
        }

        public void OnMessageReceived(UserDTO user, ChatMessage message)
        {
            Messages.Add(message);
            BuildChatGroups();
            InvokeAsync(StateHasChanged);
            InvokeAsync(ScrollToBottom);
        }

        public void OnStateChanged()
        {
            InvokeAsync(StateHasChanged);
        }

        private async Task HandleKeyDown(KeyboardEventArgs e)
        {
            if (e.Key == "Enter" && !e.ShiftKey && !string.IsNullOrWhiteSpace(messageInput))
            {
                await SendAsync();
            }
        }

        private async Task SendAsync()
        {
            _loading = true;
            if (!string.IsNullOrWhiteSpace(messageInput))
            {
                var result = await ChatService.SendMessage(currentUser!, messageInput);

                if (!result.Success)
                {
                    Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);
                    _loading = false;
                    return;
                }

                messageInput = string.Empty;
                await ScrollToBottom();
            }
            _loading = false;
        }

        private async Task SignOut()
        {
            await ChatService.LeaveChatAsync(currentUser!);
            await AuthService.LogoutAsync();
            Navigation.NavigateTo("/");
        }

        public bool IsConnected => ChatService.IsConnected;

        public async ValueTask DisposeAsync()
        {
            ChatService.OnMessageReceived -= OnMessageReceived;
            ChatService.OnStateChanged -= OnStateChanged;

            await ChatService.DisposeAsync();
        }

        public void AddArchive()
        {
            Snackbar.Add("Funcionalidade de arquivos não implementada.", Severity.Info);
        }
    }
}
