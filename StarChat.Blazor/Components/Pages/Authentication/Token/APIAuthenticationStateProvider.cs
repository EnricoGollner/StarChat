using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public class APIAuthenticationStateProvider : AuthenticationStateProvider
    {
        private ClaimsPrincipal _anonymous = new(new ClaimsIdentity());

        private ClaimsPrincipal _currentUser = new(new ClaimsIdentity());

        public override Task<AuthenticationState> GetAuthenticationStateAsync()
            => Task.FromResult(new AuthenticationState(_currentUser));

        public Task MarkUserAsAuthenticated(string token)
        {
            var identity = new ClaimsIdentity(JWTParser.ParseClaimsFromJwt(token), "jwt");
            _currentUser = new ClaimsPrincipal(identity);

            NotifyAuthenticationStateChanged(
                Task.FromResult(new AuthenticationState(_currentUser)));

            return Task.CompletedTask;
        }

        public Task MarkUserAsLoggedOut()
        {
            _currentUser = _anonymous;

            NotifyAuthenticationStateChanged(
                Task.FromResult(new AuthenticationState(_currentUser)));

            return Task.CompletedTask;
        }
    }
}
