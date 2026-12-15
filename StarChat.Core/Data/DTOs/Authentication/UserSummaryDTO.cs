namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Resumo de um usuário para a tela de administração (sem dados sensíveis).</summary>
    public class UserSummaryDTO
    {
        public string Id { get; set; } = null!;
        /// <summary>Nome de login.</summary>
        public string UserName { get; set; } = null!;
        /// <summary>Nome mostrado no chat.</summary>
        public string DisplayName { get; set; } = null!;
        public bool IsAdmin { get; set; }
        /// <summary>Administrador principal (papel MasterAdmin): não pode ser rebaixado.</summary>
        public bool IsMaster { get; set; }
        /// <summary>Conta banida: não consegue entrar nem usar a API.</summary>
        public bool IsBanned { get; set; }

        /// <summary>Foto de perfil, ou null quando o usuário usa as iniciais.</summary>
        public StarChat.Core.Entities.PressignedURL? Avatar { get; set; }
    }
}
