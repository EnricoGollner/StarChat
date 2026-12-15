using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using MudBlazor;
using NSubstitute;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;

namespace StarChat.Tests.Services
{
    public sealed class BlazorAuthFlowTests
    {
        private sealed class FakeLocalStorageJsRuntime : IJSRuntime
        {
            public Dictionary<string, string?> Store { get; } = [];
            public bool Disconnected { get; set; }

            public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
                InvokeAsync<TValue>(identifier, CancellationToken.None, args);

            public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            {
                if (Disconnected)
                    throw new JSDisconnectedException("Circuito desconectado.");

                string key = args is { Length: > 0 } && args[0] is string k ? k : string.Empty;
                switch (identifier)
                {
                    case "localStorage.getItem":
                        Store.TryGetValue(key, out string? value);
                        return new ValueTask<TValue>((TValue)(object?)value!);
                    case "localStorage.setItem":
                        Store[key] = args is { Length: > 1 } ? args[1]?.ToString() : null;
                        return new ValueTask<TValue>(default(TValue)!);
                    case "localStorage.removeItem":
                        Store.Remove(key);
                        return new ValueTask<TValue>(default(TValue)!);
                    default:
                        throw new NotSupportedException(identifier);
                }
            }
        }

        private sealed class InMemoryTokenProvider : ITokenProvider
        {
            public string? Token { get; set; }
            public string? RefreshToken { get; set; }
            public int RemoveCalls { get; private set; }

            public Task<string?> GetTokenAsync() => Task.FromResult(Token);
            public Task SetTokenAsync(string token) { Token = token; return Task.CompletedTask; }
            public Task<string?> GetRefreshTokenAsync() => Task.FromResult(RefreshToken);
            public Task SetRefreshTokenAsync(string refreshToken) { RefreshToken = refreshToken; return Task.CompletedTask; }
            public Task RemoveTokenAsync()
            {
                RemoveCalls++;
                Token = null;
                RefreshToken = null;
                return Task.CompletedTask;
            }
        }

        private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(responder(request));
        }

        private sealed class FakeNavigationManager : NavigationManager
        {
            public FakeNavigationManager() => Initialize("https://localhost/", "https://localhost/chat");
            protected override void NavigateToCore(string uri, bool forceLoad) => Uri = ToAbsoluteUri(uri).ToString();
        }

        private static string CreateJwt(DateTime expiresUtc, string userId = "u1", string userName = "ana")
        {
            var token = new JwtSecurityToken(
                issuer: "StarChat",
                audience: "StarChat",
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, userId),
                    new Claim(ClaimTypes.Name, userName),
                    new Claim(AppClaims.DisplayName, userName),
                ],
                expires: expiresUtc);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private static IHttpClientFactory CreateFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            var factory = Substitute.For<IHttpClientFactory>();
            factory.CreateClient("BaseClient").Returns(_ => new HttpClient(new StubHttpMessageHandler(responder))
            {
                BaseAddress = new Uri("http://localhost:5000/api/v1/")
            });
            return factory;
        }

        [Fact]
        public async Task TokenProvider_com_chave_DataProtection_antiga_nao_lanca_excecao_e_limpa_storage()
        {
            var js = new FakeLocalStorageJsRuntime();

            // Sessão gravada com um chaveiro antigo (ex.: antes de recriar o volume dp_keys).
            var oldStorage = new ProtectedLocalStorage(js, new EphemeralDataProtectionProvider());
            await new TokenProvider(oldStorage).SetTokenAsync("jwt-antigo");
            Assert.True(js.Store.ContainsKey("AuthToken"));

            // Aplicação sobe com outro chaveiro: ler não deve estourar CryptographicException e deve remover a chave ilegível.
            var newStorage = new ProtectedLocalStorage(js, new EphemeralDataProtectionProvider());
            var provider = new TokenProvider(newStorage);

            string? read = await provider.GetTokenAsync();

            Assert.Null(read);
            Assert.False(js.Store.ContainsKey("AuthToken"));
        }

        [Fact]
        public async Task TokenProvider_ignora_circuito_desconectado_sem_lancar_excecao()
        {
            var js = new FakeLocalStorageJsRuntime { Disconnected = true };
            var provider = new TokenProvider(new ProtectedLocalStorage(js, new EphemeralDataProtectionProvider()));

            Assert.Null(await provider.GetTokenAsync());
            await provider.SetTokenAsync("x");
            await provider.RemoveTokenAsync();
        }

        [Fact]
        public async Task GetValidTokenAsync_remove_token_expirado_quando_nao_ha_refresh_token()
        {
            var tokens = new InMemoryTokenProvider
            {
                Token = CreateJwt(DateTime.UtcNow.AddMinutes(-10)),
                RefreshToken = null
            };
            var authState = new APIAuthenticationStateProvider();
            var auth = new AuthService(CreateFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)), new ClientInfo(), authState, tokens);

            string? valid = await auth.GetValidTokenAsync();

            Assert.Null(valid);
            Assert.Null(tokens.Token);
            Assert.Equal(1, tokens.RemoveCalls);
        }

        [Fact]
        public async Task RefreshAsync_preserva_sessao_quando_outra_aba_ja_rotacionou_o_refresh_token()
        {
            string freshAccess = CreateJwt(DateTime.UtcNow.AddMinutes(15));
            var tokens = new InMemoryTokenProvider
            {
                Token = CreateJwt(DateTime.UtcNow.AddMinutes(-5)),
                RefreshToken = "rt-antigo"
            };
            var authState = new APIAuthenticationStateProvider();

            var factory = CreateFactory(req =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/auth/refresh", StringComparison.Ordinal))
                {
                    // Simula outra aba vencendo a corrida antes desta receber o 401 da API.
                    tokens.RefreshToken = "rt-novo";
                    tokens.Token = freshAccess;
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                return new HttpResponseMessage(HttpStatusCode.OK);
            });

            var auth = new AuthService(factory, new ClientInfo(), authState, tokens);

            string? result = await auth.GetValidTokenAsync();

            Assert.Equal(freshAccess, result);
            Assert.Equal("rt-novo", tokens.RefreshToken);
            Assert.Equal(0, tokens.RemoveCalls);
            Assert.True((await authState.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
        }

        [Fact]
        public async Task RefreshAsync_limpa_sessao_quando_401_e_genuino()
        {
            var tokens = new InMemoryTokenProvider
            {
                Token = CreateJwt(DateTime.UtcNow.AddMinutes(-5)),
                RefreshToken = "rt-expirado"
            };
            var authState = new APIAuthenticationStateProvider();
            await authState.MarkUserAsAuthenticated(CreateJwt(DateTime.UtcNow.AddMinutes(5)));

            var factory = CreateFactory(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
            var auth = new AuthService(factory, new ClientInfo(), authState, tokens);

            string? result = await auth.GetValidTokenAsync();

            Assert.Null(result);
            Assert.Null(tokens.Token);
            Assert.Null(tokens.RefreshToken);
            Assert.False((await authState.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
        }

        [Fact]
        public async Task TryRestoreSessionAsync_nao_autentica_em_falha_de_rede_mas_preserva_tokens()
        {
            string access = CreateJwt(DateTime.UtcNow.AddMinutes(15));
            var tokens = new InMemoryTokenProvider { Token = access, RefreshToken = "rt-valido" };
            var authState = new APIAuthenticationStateProvider();

            var factory = CreateFactory(_ => throw new HttpRequestException("API indisponível"));
            var auth = new AuthService(factory, new ClientInfo(), authState, tokens);

            bool restored = await auth.TryRestoreSessionAsync();

            Assert.False(restored);
            Assert.Equal(access, tokens.Token);
            Assert.Equal("rt-valido", tokens.RefreshToken);
            Assert.False((await authState.GetAuthenticationStateAsync()).User.Identity?.IsAuthenticated);
        }

        [Fact]
        public async Task ChatService_trata_401_e_429_texto_puro_sem_lancar_JsonException()
        {
            var tokens = new InMemoryTokenProvider { Token = CreateJwt(DateTime.UtcNow.AddMinutes(15)) };
            var authState = new APIAuthenticationStateProvider();
            var clientInfo = new ClientInfo();

            HttpStatusCode statusToReturn = HttpStatusCode.Unauthorized;
            var factory = CreateFactory(_ => new HttpResponseMessage(statusToReturn)
            {
                Content = new StringContent($"Status Code: {(int)statusToReturn}", Encoding.UTF8, "text/plain")
            });

            var auth = new AuthService(factory, clientInfo, authState, tokens);
            var userAdmin = new UserAdminService(factory, clientInfo, auth);
            var eventBus = new ChatEventBus(NullLogger<ChatEventBus>.Instance);
            var chat = new ChatService(auth, userAdmin, eventBus, factory, clientInfo, new FakeNavigationManager(), Substitute.For<ISnackbar>());

            using var multipart = new MultipartFormDataContent { { new StringContent("oi"), "message" } };
            Result send401 = await chat.SendMessage(multipart);
            var gifs401 = await chat.SearchGifsAsync("gato");

            statusToReturn = HttpStatusCode.TooManyRequests;
            var stickers429 = await chat.GetStickersAsync();

            Assert.False(send401.Success);
            Assert.Contains("Sessão expirada", send401.Errors[0]);
            Assert.False(gifs401.Success);
            Assert.Contains("Sessão expirada", gifs401.Errors[0]);
            Assert.False(stickers429.Success);
            Assert.Contains("Muitas tentativas", stickers429.Errors[0]);
        }

        [Fact]
        public async Task ChatService_troca_de_foto_avisa_os_outros_circuitos_sem_refazer_a_busca_no_proprio()
        {
            var tokens = new InMemoryTokenProvider { Token = CreateJwt(DateTime.UtcNow.AddMinutes(15)) };
            var clientInfo = new ClientInfo();
            var factory = CreateFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(APIResponse<StarChat.Core.Entities.PressignedURL>.Success(
                    new() { URL = "https://s3/chat/nova.jpg?sig=1", ExpirationDate = DateTime.UtcNow.AddMinutes(10) }))
            });
            var eventBus = new ChatEventBus(NullLogger<ChatEventBus>.Instance);

            ChatService CreateCircuit()
            {
                var auth = new AuthService(factory, clientInfo, new APIAuthenticationStateProvider(), tokens);
                return new ChatService(auth, new UserAdminService(factory, clientInfo, auth), eventBus, factory, clientInfo,
                    new FakeNavigationManager(), Substitute.For<ISnackbar>());
            }

            ChatService uploader = CreateCircuit();
            ChatService viewer = CreateCircuit();
            await uploader.InitializeAsync();
            await viewer.InitializeAsync();
            var old = new StarChat.Core.Entities.PressignedURL { URL = "https://s3/chat/antiga.jpg?sig=0", ExpirationDate = DateTime.UtcNow.AddMinutes(10) };
            uploader.RememberAvatar("u1", old);
            viewer.RememberAvatar("u1", old);
            var viewerChanges = new List<string>();
            viewer.Avatars.Changed += viewerChanges.Add;

            Result result = await uploader.UploadAvatarAsync("u1", "foto.jfif", "", [0xFF, 0xD8, 0xFF]);

            Assert.True(result.Success);
            Assert.True(uploader.Avatars.TryGet("u1", out string? own));
            Assert.Equal("https://s3/chat/nova.jpg?sig=1", own);
            Assert.Equal(["u1"], viewerChanges);
            Assert.False(viewer.Avatars.TryGet("u1", out _));
        }
    }
}
