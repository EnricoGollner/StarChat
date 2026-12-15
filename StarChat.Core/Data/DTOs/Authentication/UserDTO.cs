namespace StarChat.Core.Data.DTOs.Authentication
{
    public class UserDTO
    {
        public string Id { get; set; } = null!;
        /// <summary>Nome de login.</summary>
        public string UserName { get; set; } = null!;
        /// <summary>Nome mostrado no chat.</summary>
        public string DisplayName { get; set; } = null!;
        public string Token { get; set; } = null!;
        public DateTime Expiration { get; set; }
        /// <summary>Indica se o usuário é administrador (usado para destacá-lo na lista de conectados).</summary>
        public bool IsAdmin { get; set; }

        /// <summary>Foto de perfil, ou null quando o usuário usa as iniciais.</summary>
        public StarChat.Core.Entities.PressignedURL? Avatar { get; set; }

        /// <summary>Status escolhido pelo usuário.</summary>
        public UserStatus Status { get; set; }

        /// <summary>Texto de status (até <see cref="UpdateStatusDTO.MaxTextLength"/> caracteres), ou null.</summary>
        public string? StatusText { get; set; }
    }
}
