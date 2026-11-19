namespace StarChat.Core.Data.DTOs.Authentication
{
    public class UserToken
    {
        /// <summary>JWT de curta duração enviado nas requisições.</summary>
        public string Token { get; set; } = null!;
        public DateTime Expiration { get; set; }

        /// <summary>Token opaco de longa duração, usado apenas para obter um novo JWT. Nulo quando a resposta não o renova (ex.: troca de nome).</summary>
        public string? RefreshToken { get; set; }
        public DateTime? RefreshTokenExpiration { get; set; }
    }
}
