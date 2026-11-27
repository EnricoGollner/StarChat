using Microsoft.AspNetCore.WebUtilities;
using System.Security.Claims;
using System.Text.Json;

namespace StarChat.Blazor.Components.Pages.Authentication.Token
{
    public static class JWTParser
    {
        public static IEnumerable<Claim> ParseClaimsFromJwt(string? jwt)
        {
            if (string.IsNullOrWhiteSpace(jwt))
                return [];

            string[] parts = jwt.Split('.');
            if (parts.Length < 2)
                return [];

            Dictionary<string, object>? keyValuePairs;
            try
            {
                byte[] jsonBytes = WebEncoders.Base64UrlDecode(parts[1]);
                keyValuePairs = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonBytes);
            }
            catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
            {
                return [];
            }

            return keyValuePairs == null ? [] : ExtractClaims(keyValuePairs);
        }

        private static IEnumerable<Claim> ExtractClaims(Dictionary<string, object> keyValuePairs)
        {
            foreach (var kvp in keyValuePairs)
            {
                if (kvp.Value == null)
                    continue;

                if (kvp.Key == ClaimTypes.NameIdentifier)
                    yield return new Claim(ClaimTypes.NameIdentifier, kvp.Value.ToString()!);
                else if (kvp.Key == ClaimTypes.Name)
                    yield return new Claim(ClaimTypes.Name, kvp.Value.ToString()!);
                else if (kvp.Key is "role" or ClaimTypes.Role)
                {
                    // Um papel vem como texto; vários papéis vêm como lista JSON.
                    foreach (string role in ExtractRoles(kvp.Value))
                        yield return new Claim(ClaimTypes.Role, role);
                }
                else
                    yield return new Claim(kvp.Key, kvp.Value.ToString()!);
            }
        }

        private static IEnumerable<string> ExtractRoles(object value)
        {
            if (value is JsonElement { ValueKind: JsonValueKind.Array } array)
                return array.EnumerateArray().Select(e => e.ToString());

            return [value.ToString()!];
        }
    }
}
