namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public interface ITokenProvider
    {
        Task<string?> GetTokenAsync();
        Task SetTokenAsync(string token);
        Task<string?> GetRefreshTokenAsync();
        Task SetRefreshTokenAsync(string refreshToken);

        /// <summary>Apaga o token de acesso e o refresh token (fim da sessão).</summary>
        Task RemoveTokenAsync();
    }
}
