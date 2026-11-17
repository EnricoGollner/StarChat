using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using System.Net;
using System.Net.Http.Headers;

namespace StarChat.Blazor.Services
{
    /// <summary>Chamadas da API de gerenciamento de usuários (somente administradores).</summary>
    public class UserAdminService
    {
        private readonly HttpClient _httpClient;
        private readonly ITokenProvider _tokenProvider;

        public UserAdminService(IHttpClientFactory httpClientFactory, ITokenProvider tokenProvider)
        {
            _httpClient = httpClientFactory.CreateClient("BaseClient");
            _tokenProvider = tokenProvider;
        }

        public async Task<Result<IReadOnlyList<UserSummaryDTO>>> ListUsersAsync()
        {
            try
            {
                using var request = await CreateRequest(HttpMethod.Get, "users");
                if (request == null)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Usuário não autenticado.");

                var response = await _httpClient.SendAsync(request);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Somente administradores podem ver os usuários.");
                if (!response.IsSuccessStatusCode)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Não foi possível carregar os usuários.");

                var body = await response.Content.ReadFromJsonAsync<APIResponse<List<UserSummaryDTO>>>();
                return Result<IReadOnlyList<UserSummaryDTO>>.Ok(body?.Data ?? []);
            }
            catch (Exception ex)
            {
                return Result<IReadOnlyList<UserSummaryDTO>>.Fail(ex.Message);
            }
        }

        public async Task<Result> PromoteToAdminAsync(string userId)
        {
            try
            {
                using var request = await CreateRequest(HttpMethod.Put, $"users/{Uri.EscapeDataString(userId)}/admin");
                if (request == null)
                    return Result.Fail("Usuário não autenticado.");

                var response = await _httpClient.SendAsync(request);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Somente administradores podem promover usuários.");
                if (!response.IsSuccessStatusCode)
                    return Result.Fail("Não foi possível promover o usuário.");

                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail(ex.Message);
            }
        }

        public async Task<Result> DemoteFromAdminAsync(string userId)
        {
            try
            {
                using var request = await CreateRequest(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}/admin");
                if (request == null)
                    return Result.Fail("Usuário não autenticado.");

                var response = await _httpClient.SendAsync(request);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Somente administradores podem rebaixar usuários.");
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result.Fail(body?.Data is { Count: > 0 } errors ? errors : ["Não foi possível rebaixar o usuário."]);
                }
                if (!response.IsSuccessStatusCode)
                    return Result.Fail("Não foi possível rebaixar o usuário.");

                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail(ex.Message);
            }
        }

        private async Task<HttpRequestMessage?> CreateRequest(HttpMethod method, string uri)
        {
            string? token = await _tokenProvider.GetTokenAsync();
            if (string.IsNullOrEmpty(token))
                return null;

            var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return request;
        }
    }
}
