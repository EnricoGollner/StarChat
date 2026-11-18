using Microsoft.AspNetCore.Components.Authorization;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using System.Net;

namespace StarChat.Blazor.Services
{
    public class AuthService
    {
        private readonly HttpClient _httpClient;
        private readonly AuthenticationStateProvider _authenticationStateProvider;
        private readonly ITokenProvider _tokenProvider;

        public AuthService(IHttpClientFactory httpClientFactory, AuthenticationStateProvider authenticationStateProvider, ITokenProvider tokenProvider)
        {
            _httpClient = httpClientFactory.CreateClient("BaseClient");
            _authenticationStateProvider = authenticationStateProvider;
            _tokenProvider = tokenProvider;
        }

        public async Task<Result> AuthenticateAsync(LoginDTO dto)
        {
            try
            {
                var response = await _httpClient.PostAsJsonAsync("auth", dto);

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                    return Result.Fail(["Usuário ou senha inválidos."]);

                if (!response.IsSuccessStatusCode)
                    return Result.Fail(["Ocorreu um erro ao tentar autenticar o usuário."]);

                var result = await response.Content.ReadFromJsonAsync<APIResponse<UserToken>>();

                if (string.IsNullOrEmpty(result?.Data?.Token))
                    return Result.Fail(["Token inválido."]);

                await _tokenProvider.SetTokenAsync(result?.Data?.Token ?? "");

                await ((APIAuthenticationStateProvider)_authenticationStateProvider)
                    .MarkUserAsAuthenticated(result!.Data!.Token);

                return Result.Ok();
            }
            catch (TaskCanceledException)
            {
                return Result.Fail(["Acesso expirado."]);
            }
            catch (Exception ex)
            {
                return Result.Fail([ex.Message]);
            }
        }

        public async Task<Result<string?>> RegisterUser(RegisterDTO dto)
        {
            try
            {
                var response = await _httpClient.PostAsJsonAsync("auth/register", dto);

                var result = await response.Content.ReadFromJsonAsync<APIResponse<IReadOnlyList<string>?>>();

                if (!response.IsSuccessStatusCode)
                    return Result<string?>.Fail(result!.Data!);

                return Result<string?>.Ok(result!.Message);
            }
            catch (TaskCanceledException)
            {
                return Result<string?>.Fail(["Acesso expirado."]);
            }
            catch (Exception ex)
            {
                return Result<string?>.Fail([ex.Message]);
            }
        }

        /// <summary>Troca o nome do usuário logado e guarda o token novo, que já traz o nome atualizado.</summary>
        public async Task<Result<string>> ChangeUserNameAsync(string newUserName)
        {
            try
            {
                string? token = await _tokenProvider.GetTokenAsync();
                if (string.IsNullOrEmpty(token))
                    return Result<string>.Fail("Usuário não autenticado.");

                using var request = new HttpRequestMessage(HttpMethod.Put, "auth/username")
                {
                    Content = JsonContent.Create(new ChangeUserNameDTO { UserName = newUserName })
                };
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

                var response = await _httpClient.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result<string>.Fail(error?.Data is { Count: > 0 } errors ? errors : ["Não foi possível alterar o nome."]);
                }

                var result = await response.Content.ReadFromJsonAsync<APIResponse<UserToken>>();
                string? newToken = result?.Data?.Token;
                if (string.IsNullOrEmpty(newToken))
                    return Result<string>.Fail("Token inválido.");

                await _tokenProvider.SetTokenAsync(newToken);
                await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(newToken);

                return Result<string>.Ok(UserNameRules.Normalize(newUserName));
            }
            catch (Exception ex)
            {
                return Result<string>.Fail(ex.Message);
            }
        }

        public async Task LogoutAsync()
        {
            await _tokenProvider.RemoveTokenAsync();
            await ((APIAuthenticationStateProvider)_authenticationStateProvider)
                .MarkUserAsLoggedOut();
        }
    }
}
