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

        /// <summary>Remove a foto de perfil do usuário (moderação).</summary>
        public Task<Result> RemoveAvatarAsync(string userId) =>
            SendAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}/avatar", "remover a foto");

        public Task<Result> DeleteUserAsync(string userId) =>
            SendAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}", "excluir o usuário");

        public async Task<Result<long>> DisconnectUserAsync(string userId)
        {
            const string error = "Não foi possível desconectar o usuário.";
            try
            {
                var result = await SendAdminRequestAsync(HttpMethod.Delete, $"users/{Uri.EscapeDataString(userId)}/sessions",
                    "desconectar o usuário");
                if (!result.Success)
                    return Result<long>.Fail(result.Errors);

                using var response = result.Data!;
                var body = await response.Content.ReadFromJsonAsync<APIResponse<long>>();
                return body is { Data: > 0 } ? Result<long>.Ok(body.Data) : Result<long>.Fail(error);
            }
            catch (Exception)
            {
                return Result<long>.Fail(error);
            }
        }

        public async Task<Result<long>> ResetUserPasswordAsync(string userId, string newPassword, string confirmPassword)
        {
            const string error = "Não foi possível alterar a senha do usuário.";
            try
            {
                var content = JsonContent.Create(new AdminResetPasswordDTO
                {
                    NewPassword = newPassword,
                    ConfirmPassword = confirmPassword
                });
                var result = await SendAdminRequestAsync(HttpMethod.Put, $"users/{Uri.EscapeDataString(userId)}/password",
                    "alterar a senha do usuário", content);
                if (!result.Success)
                    return Result<long>.Fail(result.Errors);

                using var response = result.Data!;
                var body = await response.Content.ReadFromJsonAsync<APIResponse<long>>();
                return body is { Data: > 0 } ? Result<long>.Ok(body.Data) : Result<long>.Fail(error);
            }
            catch (Exception)
            {
                return Result<long>.Fail(error);
            }
        }

        public async Task<Result<PasswordResetLinkDTO>> CreatePasswordResetLinkAsync(string userId)
        {
            const string error = "Não foi possível gerar o link de redefinição.";
            try
            {
                var result = await SendAdminRequestAsync(HttpMethod.Post, $"users/{Uri.EscapeDataString(userId)}/password-reset-link",
                    "gerar o link de redefinição");
                if (!result.Success)
                    return Result<PasswordResetLinkDTO>.Fail(result.Errors);

                using var response = result.Data!;
                var body = await response.Content.ReadFromJsonAsync<APIResponse<PasswordResetLinkDTO>>();
                return body?.Data != null ? Result<PasswordResetLinkDTO>.Ok(body.Data) : Result<PasswordResetLinkDTO>.Fail(error);
            }
            catch (Exception)
            {
                return Result<PasswordResetLinkDTO>.Fail(error);
            }
        }

        private async Task<Result> SendAsync(HttpMethod method, string uri, string action, HttpContent? content = null)
        {
            var result = await SendAdminRequestAsync(method, uri, action, content);
            result.Data?.Dispose();
            return result.Success ? Result.Ok() : Result.Fail(result.Errors);
        }

        /// <summary>Envia a requisição e converte a resposta em Result, repassando os motivos de recusa (400) devolvidos pela API.</summary>
        private async Task<Result<HttpResponseMessage>> SendAdminRequestAsync(HttpMethod method, string uri, string action, HttpContent? content = null)
        {
            HttpResponseMessage? response = null;
            try
            {
                response = await SendAuthorizedAsync(method, uri, content);
                if (response == null)
                    return Result<HttpResponseMessage>.Fail("Usuário não autenticado.");

                if (response.StatusCode == HttpStatusCode.Forbidden)
                    return Result<HttpResponseMessage>.Fail("Somente administradores podem gerenciar usuários.");
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result<HttpResponseMessage>.Fail(body?.Data is { Count: > 0 } errors ? errors : [$"Não foi possível {action}."]);
                }
                if (!response.IsSuccessStatusCode)
                    return Result<HttpResponseMessage>.Fail($"Não foi possível {action}.");

                return Result<HttpResponseMessage>.Ok(response);
            }
            catch (Exception)
            {
                return Result<HttpResponseMessage>.Fail($"Não foi possível {action}.");
            }
            finally
            {
                if (response is { IsSuccessStatusCode: false })
                    response.Dispose();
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
