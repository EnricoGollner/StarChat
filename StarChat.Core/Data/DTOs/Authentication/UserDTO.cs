namespace StarChat.Core.Data.DTOs.Authentication
{
    public class UserDTO
    {
        public string Id { get; set; } = null!;
        public string UserName { get; set; } = null!;
        public string Token { get; set; } = null!;
        public DateTime Expiration { get; set; }
        /// <summary>Indica se o usuário é administrador (usado para destacá-lo na lista de conectados).</summary>
        public bool IsAdmin { get; set; }
    }
}
