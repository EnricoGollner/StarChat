using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Core;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace StarChat.Tests.Services
{
    public class JwtParserTests
    {
        [Theory]
        [InlineData("luquinha")]
        [InlineData("luquinha1")]
        [InlineData("luquinha12")]
        public void ParseClaimsFromJwt_preserva_nome_de_exibicao_com_emojis(string userName)
        {
            const string displayName = "Luquinha 🍆😊😂🤣❤️😍😒👌😘💕😁👍🙌";
            var jwt = new JwtSecurityToken(
                issuer: "StarChat",
                audience: "StarChat",
                claims:
                [
                    new Claim(ClaimTypes.NameIdentifier, "u1"),
                    new Claim(ClaimTypes.Name, userName),
                    new Claim(AppClaims.DisplayName, displayName),
                    new Claim(ClaimTypes.Role, AppRoles.Admin)
                ],
                expires: new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            string token = new JwtSecurityTokenHandler().WriteToken(jwt);

            var identity = new ClaimsIdentity(JWTParser.ParseClaimsFromJwt(token), "jwt");

            Assert.Equal(userName, identity.Name);
            Assert.Equal(displayName, identity.FindFirst(AppClaims.DisplayName)?.Value);
            Assert.True(new ClaimsPrincipal(identity).IsInRole(AppRoles.Admin));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("sem-pontos")]
        [InlineData("a.!!!base64invalido!!!.c")]
        [InlineData("a.bmFvLWUtanNvbg.c")]
        public async Task ParseClaimsFromJwt_e_AuthStateProvider_ignoram_tokens_malformados_sem_lancar_excecao(string? malformed)
        {
            Assert.Empty(JWTParser.ParseClaimsFromJwt(malformed));

            var provider = new APIAuthenticationStateProvider();
            await provider.MarkUserAsAuthenticated(malformed ?? string.Empty);
            var state = await provider.GetAuthenticationStateAsync();

            Assert.False(state.User.Identity?.IsAuthenticated ?? false);
        }
    }
}
