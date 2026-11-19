using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using System.Net;

namespace StarChat.Blazor.Services
{
    /// <summary>Chamadas da API de gerenciamento de usuários (somente administradores).</summary>
    public class UserAdminService
    {
        private readonly HttpClient _httpClient;
        private readonly AuthService _authService;

        public UserAdminService(IHttpClientFactory httpClientFactory, ClientInfo clientInfo, AuthService authService)
        {
            _httpClient = httpClientFactory.CreateApiClient(clientInfo);
            _authService = authService;
        }

        public async Task<Result<IReadOnlyList<UserSummaryDTO>>> ListUsersAsync()
        {
            try
            {
                var response = await SendAuthorizedAsync(HttpMethod.Get, "users");
                if (response == null)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Usuário não autenticado.");

                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Somente administradores podem ver os usuários.");
                if (!response.IsSuccessStatusCode)
                    return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Não foi possível carregar os usuários.");

                var body = await response.Content.ReadFromJsonAsync<APIResponse<List<UserSummaryDTO>>>();
                return Result<IReadOnlyList<UserSummaryDTO>>.Ok(body?.Data ?? []);
            }
            catch (Exception)
            {
                return Result<IReadOnlyList<UserSummaryDTO>>.Fail("Não foi possível carregar os usuários.");
            }
        }

        /// <summary>
        /// Resumo atual de um usuário. Sucesso com <c>null</c> quando a API responde 404 (o usuário não existe mais);
        /// falha para qualquer outro erro (rede, permissão etc.).
        /// </summary>
        public async Task<Result<UserSummaryDTO?>> GetUserAsync(string userId)
        {
            try
            {
                var response = await SendAuthorizedAsync(HttpMethod.Get, $"users/{Uri.EscapeDataString(userId)}");
                if (response == null)
                    return Result<UserSummaryDTO?>.Fail("Usuário não autenticado.");

                if (response.StatusCode == HttpStatusCode.NotFound)
                    return Result<UserSummaryDTO?>.Ok(null);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result<UserSummaryDTO?>.Fail("Somente administradores podem ver os usuários.");
                if (!response.IsSuccessStatusCode)
                    return Result<UserSummaryDTO?>.Fail("Não foi possível carregar o usuário.");

                var body = await response.Content.ReadFromJsonAsync<APIResponse<UserSummaryDTO>>();
                if (body?.Data == null)
                    return Result<UserSummaryDTO?>.Fail("Resposta inválida vinda do servidor.");

                return Result<UserSummaryDTO?>.Ok(body.Data);
            }
            catch (Exception)
            {
                return Result<UserSummaryDTO?>.Fail("Não foi possível carregar o usuário.");
            }
        }

        public async Task<Result> PromoteToAdminAsync(string userId)
        {
            try
            {
                var response = await SendAuthorizedAsync(HttpMethod.Put, $"users/{Uri.EscapeDataString(userId)}/admin");
                if (response == null)
                    return Result.Fail("Usuário não autenticado.");

                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result.Fail("Somente administradores podem promover usuários.");
                if (!response.IsSuccessStatusCode)
                    return Result.Fail("Não foi possível promover o usuário.");

                return Result.Ok();
            }
            catch (Exception)
            {
                return Result.Fail("Não foi possível promover o usuário.");
            }
        }

        public async Task<Result> DemoteFromAdminAsync(string userId)
        {
            try
            {
                var response = await SendAuthorizedAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}/admin");
                if (response == null)
                    return Result.Fail("Usuário não autenticado.");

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
            catch (Exception)
            {
                return Result.Fail("Não foi possível rebaixar o usuário.");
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
                var response = await SendAuthorizedAsync(method, uri, content);
                if (response == null)
                    return Result.Fail("Usuário não autenticado.");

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
            catch (Exception)
            {
                return Result.Fail($"Não foi possível {action}.");
            }
        }

        /// <summary>Envia a requisição com o token do usuário logado. Retorna null quando não há sessão.</summary>
        private async Task<HttpResponseMessage?> SendAuthorizedAsync(HttpMethod method, string uri, HttpContent? content = null)
        {
            string? token = await _authService.GetValidTokenAsync();
            if (string.IsNullOrEmpty(token))
                return null;

            return await _httpClient.SendAuthorizedAsync(method, uri, token, content);
        }
    }
}
