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

        /// <summary>Folga antes do vencimento em que o token de acesso já é renovado (evita enviar um token que vence no meio da requisição).</summary>
        private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

        /// <summary>Serializa as renovações: o refresh token é de uso único, então duas renovações simultâneas se invalidariam.</summary>
        private readonly SemaphoreSlim _refreshLock = new(1, 1);



        public AuthService(IHttpClientFactory httpClientFactory, ClientInfo clientInfo, AuthenticationStateProvider authenticationStateProvider, ITokenProvider tokenProvider)

        {

            _httpClient = httpClientFactory.CreateApiClient(clientInfo);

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



                await StoreSessionAsync(result.Data);



                return Result.Ok();

            }

            catch (TaskCanceledException)

            {

                return Result.Fail(["Acesso expirado."]);

            }

            catch (Exception)

            {

                return Result.Fail(["Ocorreu um erro ao tentar autenticar o usuário."]);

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

            catch (Exception)

            {

                return Result<string?>.Fail(["Não foi possível cadastrar o usuário."]);

            }

        }



        /// <summary>Troca o nome de usuário (login) e o nome de exibição do usuário logado e guarda o token novo, que já traz os nomes atualizados.</summary>
        public async Task<Result<UpdateUserDTO>> UpdateProfileAsync(string newUserName, string newDisplayName)
        {
            try
            {
                string? token = await GetValidTokenAsync();
                if (string.IsNullOrEmpty(token))
                    return Result<UpdateUserDTO>.Fail("Usuário não autenticado.");

                var content = JsonContent.Create(new UpdateUserDTO { UserName = newUserName, DisplayName = newDisplayName });
                var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Put, "auth/profile", token, content);

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result<UpdateUserDTO>.Fail(error?.Data is { Count: > 0 } errors ? errors : ["Não foi possível alterar o perfil."]);
                }

                var result = await response.Content.ReadFromJsonAsync<APIResponse<UserToken>>();
                string? newToken = result?.Data?.Token;
                if (string.IsNullOrEmpty(newToken))
                    return Result<UpdateUserDTO>.Fail("Token inválido.");

                await _tokenProvider.SetTokenAsync(newToken);
                await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(newToken);

                return Result<UpdateUserDTO>.Ok(new UpdateUserDTO { UserName = UserNameRules.Normalize(newUserName), DisplayName = UserNameRules.Normalize(newDisplayName) });
            }
            catch (Exception)
            {
                return Result<UpdateUserDTO>.Fail("Não foi possível alterar o perfil.");
            }
        }

        /// <summary>Conclui a redefinição de senha com um token de uso único gerado pelo administrador principal.</summary>
        public async Task<Result> CompletePasswordResetAsync(CompletePasswordResetDTO dto)
        {
            try
            {
                var response = await _httpClient.PostAsJsonAsync("auth/reset-password", dto);
                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                    return Result.Fail(body?.Data is { Count: > 0 } errors ? errors : ["Não foi possível redefinir a senha."]);
                }

                return Result.Ok();
            }
            catch (TaskCanceledException)
            {
                return Result.Fail(["Acesso expirado."]);
            }
            catch (Exception)
            {
                return Result.Fail(["Não foi possível redefinir a senha."]);
            }
        }

        /// <summary>Encerra a sessão: revoga o refresh token na API (melhor esforço) e apaga os tokens locais.</summary>
        public async Task LogoutAsync()
        {
            try
            {
                string? refreshToken = await _tokenProvider.GetRefreshTokenAsync();
                if (!string.IsNullOrEmpty(refreshToken))
                    await _httpClient.PostAsJsonAsync("auth/logout", new RefreshTokenDTO { RefreshToken = refreshToken });
            }
            catch
            {
                // Sem conexão com a API: a sessão local é encerrada mesmo assim e o token expira sozinho.
            }

            await _tokenProvider.RemoveTokenAsync();
            await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsLoggedOut();
        }

        /// <summary>
        /// Devolve um token de acesso válido para chamar a API, renovando-o pelo refresh token quando já venceu ou está para vencer.
        /// Retorna null quando não há sessão (ou ela expirou).
        /// </summary>
        public async Task<string?> GetValidTokenAsync()
        {
            string? token = await _tokenProvider.GetTokenAsync();
            if (token != null && !IsExpiringSoon(token))
                return token;

            await _refreshLock.WaitAsync();
            try
            {
                // Outra chamada pode ter renovado enquanto esta esperava a vez.
                token = await _tokenProvider.GetTokenAsync();
                if (token != null && !IsExpiringSoon(token))
                    return token;

                string? renewed = await RefreshAsync();
                if (renewed != null)
                    return renewed;

                // Falha passageira (API fora do ar): o token atual ainda serve se não venceu de fato.
                return token != null && !IsExpired(token) ? token : null;
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        /// <summary>Retoma a sessão guardada no navegador (ex.: depois de recarregar a página). Retorna true se há sessão válida.</summary>
        public async Task<bool> TryRestoreSessionAsync()
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return false;

            try
            {
                using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "auth/roles", token);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    await _tokenProvider.RemoveTokenAsync();
                    await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsLoggedOut();
                    return false;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Falha passageira: mantém a sessão guardada até a próxima consulta.
            }

            await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(token);
            return true;
        }

        /// <summary>
        /// Troca o refresh token guardado por um par novo. Retorna o novo token de acesso, ou null se não foi possível.
        /// Só encerra a sessão quando a API recusa o refresh token (expirado, revogado, conta banida ou excluída).
        /// </summary>
        private async Task<string?> RefreshAsync()
        {
            string? refreshToken = await _tokenProvider.GetRefreshTokenAsync();
            if (string.IsNullOrEmpty(refreshToken))
                return null;

            try
            {
                var response = await _httpClient.PostAsJsonAsync("auth/refresh", new RefreshTokenDTO { RefreshToken = refreshToken });

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    await _tokenProvider.RemoveTokenAsync();
                    await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsLoggedOut();
                    return null;
                }

                if (!response.IsSuccessStatusCode)
                    return null;

                var body = await response.Content.ReadFromJsonAsync<APIResponse<UserToken>>();
                if (string.IsNullOrEmpty(body?.Data?.Token))
                    return null;

                await StoreSessionAsync(body.Data);
                return body.Data.Token;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private async Task StoreSessionAsync(UserToken session)
        {
            await _tokenProvider.SetTokenAsync(session.Token);
            if (!string.IsNullOrEmpty(session.RefreshToken))
                await _tokenProvider.SetRefreshTokenAsync(session.RefreshToken);

            await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(session.Token);
        }

        private static bool IsExpiringSoon(string token) => ExpiresIn(token) < RefreshMargin;

        private static bool IsExpired(string token) => ExpiresIn(token) <= TimeSpan.Zero;

        private static TimeSpan ExpiresIn(string token)
        {
            string? exp = JWTParser.ParseClaimsFromJwt(token).FirstOrDefault(c => c.Type == "exp")?.Value;
            return long.TryParse(exp, out long seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds) - DateTimeOffset.UtcNow
                : TimeSpan.Zero;
        }

    }

}

