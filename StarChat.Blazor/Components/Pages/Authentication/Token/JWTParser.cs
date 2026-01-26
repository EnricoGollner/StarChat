using System.Security.Claims;
using System.Text.Json;

namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public static class JWTParser
    {
        public static IEnumerable<Claim> ParseClaimsFromJwt(string jwt)
        {
            var payload = jwt.Split('.')[1];
            var jsonBytes = ParseBase64WithoutPadding(payload);

            var keyValuePairs = JsonSerializer
                .Deserialize<Dictionary<string, object>>(jsonBytes)!;

            foreach (var kvp in keyValuePairs)
            {
                if (kvp.Key == ClaimTypes.NameIdentifier)
                    yield return new Claim(ClaimTypes.NameIdentifier, kvp.Value.ToString()!);
                else if (kvp.Key == ClaimTypes.Name)
                    yield return new Claim(ClaimTypes.Name, kvp.Value.ToString()!);
                else
                    yield return new Claim(kvp.Key, kvp.Value.ToString()!);
            }
        }

        private static byte[] ParseBase64WithoutPadding(string base64)
        {
            switch (base64.Length % 4)
            {
                case 2: base64 += "=="; break;
                case 3: base64 += "="; break;
            }
            return Convert.FromBase64String(base64);
        }
    }
}
