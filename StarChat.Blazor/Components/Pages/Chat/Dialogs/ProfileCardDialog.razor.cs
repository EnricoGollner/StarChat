using Microsoft.AspNetCore.Components;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Cartão de perfil de um usuário: capa, foto, nome, status e cor de destaque. O status só existe para quem está online.</summary>
    public partial class ProfileCardDialog
    {
        [Inject]
        ChatService ChatService { get; set; } = null!;

        [Parameter]
        public string UserId { get; set; } = string.Empty;

        [Parameter]
        public string DisplayName { get; set; } = string.Empty;

        [Parameter]
        public bool IsAdmin { get; set; }

        private ProfileCardDTO? _card;
        private bool _loading = true;

        /// <summary>Presença atual do usuário (null quando ele não está online).</summary>
        private UserDTO? Presence => ChatService.ConnectedUsers.FirstOrDefault(u => u.Id == UserId);

        private string StatusLabel => Presence?.Status switch
        {
            null => "Offline",
            UserStatus.Away => "Ausente",
            UserStatus.DoNotDisturb => "Não perturbe",
            UserStatus.Invisible => "Invisível",
            _ => "Online",
        };

        private string StatusClass => Presence?.Status switch
        {
            null => "status-invisible",
            UserStatus.Away => "status-away",
            UserStatus.DoNotDisturb => "status-dnd",
            UserStatus.Invisible => "status-invisible",
            _ => "status-online",
        };

        protected override async Task OnInitializedAsync()
        {
            _card = await ChatService.GetProfileCardAsync(UserId);
            if (_card != null)
                DisplayName = _card.DisplayName;
            _loading = false;
        }
    }
}
