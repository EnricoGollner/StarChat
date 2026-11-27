using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.JSInterop;
using System.Security.Cryptography;
using System.Text.Json;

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

        public Task SetTokenAsync(string token) => WriteAsync(TokenKey, token);

        public Task<string?> GetRefreshTokenAsync() => ReadAsync(RefreshTokenKey);

        public Task SetRefreshTokenAsync(string refreshToken) => WriteAsync(RefreshTokenKey, refreshToken);

        public async Task RemoveTokenAsync()
        {
            await TryDeleteAsync(TokenKey);
            await TryDeleteAsync(RefreshTokenKey);
        }

        private async Task<string?> ReadAsync(string key)
        {
            try
            {
                var result = await _storage.GetAsync<string>(key);

                return result.Success && !string.IsNullOrWhiteSpace(result.Value)
                        ? result.Value
                        : null;
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            {
                // Chave do Data Protection rotacionada/recriada ou valor corrompido: apaga o item ilegível para não falhar nos próximos acessos.
                await TryDeleteAsync(key);
                return null;
            }
            catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException or TaskCanceledException)
            {
                // Prerender ou circuito desconectado; não há JS disponível — não enviar token.
                return null;
            }
        }

        private async Task WriteAsync(string key, string value)
        {
            try
            {
                await _storage.SetAsync(key, value);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException or TaskCanceledException)
            {
                // Sem JS disponível (prerender ou aba encerrada).
            }
        }

        private async Task TryDeleteAsync(string key)
        {
            try
            {
                await _storage.DeleteAsync(key);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException or TaskCanceledException)
            {
                // Sem JS disponível (prerender ou aba encerrada).
            }
        }
    }
}
