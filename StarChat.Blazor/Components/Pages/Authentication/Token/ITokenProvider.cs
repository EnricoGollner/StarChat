namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public interface ITokenProvider
    {
        Task<string?> GetTokenAsync();
        Task SetTokenAsync(string token);
        Task RemoveTokenAsync();
    }
}
