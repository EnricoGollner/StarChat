using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public class TokenProvider : ITokenProvider
    {
        private const string TokenKey = "AuthToken";
        private const string RefreshTokenKey = "AuthRefreshToken";
        private readonly ProtectedLocalStorage _storage;

        public TokenProvider(ProtectedLocalStorage storage)
        {
            _storage = storage;
        }

        public Task<string?> GetTokenAsync() => ReadAsync(TokenKey);

        public async Task SetTokenAsync(string token)
        {
            await _storage.SetAsync(TokenKey, token);
        }

        public Task<string?> GetRefreshTokenAsync() => ReadAsync(RefreshTokenKey);

        public async Task SetRefreshTokenAsync(string refreshToken)
        {
            await _storage.SetAsync(RefreshTokenKey, refreshToken);
        }

        public async Task RemoveTokenAsync()
        {
            await _storage.DeleteAsync(TokenKey);
            await _storage.DeleteAsync(RefreshTokenKey);
        }

        private async Task<string?> ReadAsync(string key)
        {
            try
            {
                var result = await _storage.GetAsync<string>(key);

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
    }
}
