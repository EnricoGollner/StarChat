using StarChat.API.Extensions;
using System.Security.Claims;

namespace StarChat.Tests.Services
{
    public class RoleSyncTests
    {
        private static ClaimsPrincipal Principal(params string[] roles) =>
            new(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "u1"), .. roles.Select(r => new Claim(ClaimTypes.Role, r))],
                "test"));

        [Fact]
        public async Task Papel_removido_no_banco_some_do_token_na_hora()
        {
            var principal = Principal("Admin");

            bool ok = await DependencyInjectionJWT.SyncRolesAsync(principal, _ => Task.FromResult<IList<string>?>([]));

            Assert.True(ok);
            Assert.False(principal.IsInRole("Admin"));
        }

        [Fact]
        public async Task Papel_concedido_no_banco_vale_mesmo_com_token_antigo()
        {
            var principal = Principal();

            await DependencyInjectionJWT.SyncRolesAsync(principal, _ => Task.FromResult<IList<string>?>(["Admin"]));

            Assert.True(principal.IsInRole("Admin"));
        }

        [Fact]
        public async Task Usuario_removido_e_rejeitado()
        {
            var principal = Principal("Admin");

            Assert.False(await DependencyInjectionJWT.SyncRolesAsync(principal, _ => Task.FromResult<IList<string>?>(null)));
        }

        [Fact]
        public async Task Token_sem_identificador_e_rejeitado()
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test"));

            Assert.False(await DependencyInjectionJWT.SyncRolesAsync(principal, _ => Task.FromResult<IList<string>?>(["Admin"])));
        }
    }
}
