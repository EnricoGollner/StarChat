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
    }
}
