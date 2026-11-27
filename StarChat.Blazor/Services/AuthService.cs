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



                if (!response.IsSuccessStatusCode)

                {

                    var error = await ReadErrorsAsync(response);

                    return Result<string?>.Fail(error ?? ["Não foi possível cadastrar o usuário."]);

                }



                var result = await response.Content.ReadFromJsonAsync<APIResponse<object>>();



                return Result<string?>.Ok(result?.Message);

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
                    var errors = await ReadErrorsAsync(response);
                    return Result<UpdateUserDTO>.Fail(errors ?? ["Não foi possível alterar o perfil."]);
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
                    var errors = await ReadErrorsAsync(response);
                    return Result.Fail(errors ?? ["Não foi possível redefinir a senha."]);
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

            await ClearLocalSessionAsync();
        }

        /// <summary>Apaga os tokens guardados no navegador e marca o circuito como deslogado, sem chamar a API.</summary>
        public async Task ClearLocalSessionAsync()
        {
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
            if (!string.IsNullOrWhiteSpace(token) && !IsExpiringSoon(token))
                return token;

            await _refreshLock.WaitAsync();
            try
            {
                // Outra chamada (neste circuito ou em outra aba) pode ter renovado enquanto esta esperava a vez.
                token = await _tokenProvider.GetTokenAsync();
                if (!string.IsNullOrWhiteSpace(token) && !IsExpiringSoon(token))
                    return token;

                string? renewed = await RefreshAsync();
                if (renewed != null)
                    return renewed;

                // Falha passageira (API fora do ar): o token atual ainda serve se não venceu de fato.
                if (!string.IsNullOrWhiteSpace(token) && !IsExpired(token))
                    return token;

                // Token vencido (ou inválido) e sem refresh token para tentar depois: limpa o resíduo salvo localmente.
                if (token != null && string.IsNullOrEmpty(await _tokenProvider.GetRefreshTokenAsync()))
                    await ClearLocalSessionAsync();

                return null;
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
                    await ClearLocalSessionAsync();
                    return false;
                }

                if (!response.IsSuccessStatusCode)
                {
                    await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsLoggedOut();
                    return false;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Falha passageira: mantém os tokens guardados para a próxima consulta, mas não entra no chat sem confirmar na API.
                await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsLoggedOut();
                return false;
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
            try
            {
                string? refreshToken = await _tokenProvider.GetRefreshTokenAsync();
                if (string.IsNullOrEmpty(refreshToken))
                    return null;

                using var response = await _httpClient.PostAsJsonAsync("auth/refresh", new RefreshTokenDTO { RefreshToken = refreshToken });

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // Outra aba pode ter rotacionado o mesmo refresh token instantes antes e já salvo o par novo no navegador.
                    string? currentRefresh = await _tokenProvider.GetRefreshTokenAsync();
                    string? currentAccess = await _tokenProvider.GetTokenAsync();
                    if (!string.IsNullOrWhiteSpace(currentAccess) && !IsExpired(currentAccess)
                        && ((!string.IsNullOrEmpty(currentRefresh) && currentRefresh != refreshToken) || !IsExpiringSoon(currentAccess)))
                    {
                        await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(currentAccess);
                        return currentAccess;
                    }

                    await ClearLocalSessionAsync();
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
            if (!string.IsNullOrEmpty(session.RefreshToken))
                await _tokenProvider.SetRefreshTokenAsync(session.RefreshToken);
            await _tokenProvider.SetTokenAsync(session.Token);

            await ((APIAuthenticationStateProvider)_authenticationStateProvider).MarkUserAsAuthenticated(session.Token);
        }

        private static async Task<List<string>?> ReadErrorsAsync(HttpResponseMessage response)
        {
            try
            {
                var body = await response.Content.ReadFromJsonAsync<APIResponse<List<string>>>();
                return body?.Data is { Count: > 0 } errors ? errors : null;
            }
            catch (Exception)
            {
                return null;
            }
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

