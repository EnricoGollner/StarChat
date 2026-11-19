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
        private readonly AuthService _authService;

        public UserAdminService(IHttpClientFactory httpClientFactory, AuthService authService)
        {
            _httpClient = httpClientFactory.CreateClient("BaseClient");
            _authService = authService;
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

        public Task<Result> UpdateUserAsync(string userId, string newUserName, string newDisplayName) =>
            SendAsync(HttpMethod.Put, $"users/{Uri.EscapeDataString(userId)}", "alterar o usuário", JsonContent.Create(new UpdateUserDTO { UserName = newUserName, DisplayName = newDisplayName }));

        public Task<Result> BanUserAsync(string userId) =>
            SendAsync(HttpMethod.Put, $"users/{Uri.EscapeDataString(userId)}/ban", "banir o usuário");

        public Task<Result> UnbanUserAsync(string userId) =>
            SendAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}/ban", "remover o banimento");

        public Task<Result> DeleteUserAsync(string userId) =>
            SendAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}", "excluir o usuário");

        /// <summary>Envia a requisição e converte a resposta em Result, repassando os motivos de recusa (400) devolvidos pela API.</summary>
        private async Task<Result> SendAsync(HttpMethod method, string uri, string action, HttpContent? content = null)
        {
            try
            {
                using var request = await CreateRequest(method, uri);
                if (request == null)
                    return Result.Fail("Usuário não autenticado.");

                request.Content = content;
                var response = await _httpClient.SendAsync(request);

                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Somente administradores podem gerenciar usuários.");
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result.Fail(body?.Data is { Count: > 0 } errors ? errors : [$"Não foi possível {action}."]);
                }
                if (!response.IsSuccessStatusCode)
                    return Result.Fail($"Não foi possível {action}.");

                return Result.Ok();
            }
            catch (Exception ex)
            {
                return Result.Fail(ex.Message);
            }
        }

        private async Task<HttpRequestMessage?> CreateRequest(HttpMethod method, string uri)
        {
            string? token = await _authService.GetValidTokenAsync();
            if (string.IsNullOrEmpty(token))
                return null;

            var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return request;
        }
    }
}
