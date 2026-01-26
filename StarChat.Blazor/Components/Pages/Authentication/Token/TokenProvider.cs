using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public class TokenProvider : ITokenProvider
    {
        private const string TokenKey = "AuthToken";
        private readonly ProtectedLocalStorage _storage;

        public TokenProvider(ProtectedLocalStorage storage)
        {
            _storage = storage;
        }

        public async Task<string?> GetTokenAsync()
        {
            try
            {
                var result = await _storage.GetAsync<string>(TokenKey);

                return result.Success
                        ? result.Value
                        : null;
            }
            catch (InvalidOperationException)
            {
                // Estamos em prerender; não há JS disponível — não enviar token
                return null;
            }
        }

        public async Task SetTokenAsync(string token)
        {
            await _storage.SetAsync(TokenKey, token);
        }

        public async Task RemoveTokenAsync()
        {
            await _storage.DeleteAsync(TokenKey);
        }
    }
}
