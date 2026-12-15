using System.Net;
using System.Net.Sockets;

namespace StarChat.API.Services.LinkPreview
{
    /// <summary>Regras de destino permitido (anti-SSRF). Puras e testáveis.</summary>
    public static class UrlSafety
    {
        public const int MaxUrlLength = 2048;

        /// <summary>Aceita só http/https absoluto, sem credenciais, com host e porta permitidos.</summary>
        public static bool TryParse(string? value, LinkPreviewOptions options, out Uri uri)
        {
            uri = null!;
            if (string.IsNullOrWhiteSpace(value) || value.Length > MaxUrlLength) return false;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed)) return false;
            if (!IsAllowedUri(parsed, options)) return false;
            uri = parsed;
            return true;
        }

        public static bool IsAllowedUri(Uri uri, LinkPreviewOptions options) =>
            uri.Scheme is "http" or "https" && !string.IsNullOrEmpty(uri.Host) && string.IsNullOrEmpty(uri.UserInfo)
            && options.AllowedPorts.Contains(uri.Port);

        public static bool IsAllowedAddress(IPAddress address, LinkPreviewMode mode)
        {
            if (mode == LinkPreviewMode.Off) return false;
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            bool isPrivate = IsPrivate(address);
            if (mode == LinkPreviewMode.Lan) return isPrivate;
            return !isPrivate && IsGlobal(address);
        }

        private static bool IsPrivate(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
            return ip.AddressFamily == AddressFamily.InterNetworkV6 && (b[0] & 0xFE) == 0xFC;
        }

        private static bool IsGlobal(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
            var b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                return !(b[0] == 0 || b[0] == 127
                    || (b[0] == 100 && b[1] is >= 64 and <= 127)
                    || (b[0] == 169 && b[1] == 254)
                    || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)
                    || (b[0] == 192 && b[1] == 88 && b[2] == 99)
                    || (b[0] == 198 && b[1] is 18 or 19)
                    || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                    || (b[0] == 203 && b[1] == 0 && b[2] == 113)
                    || b[0] >= 224);
            }
            if (ip.AddressFamily != AddressFamily.InterNetworkV6) return false;
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return false;
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return false; // documentação
            if (b[0] == 0x20 && b[1] == 0x02) return false;                                  // 6to4 (2002::/16)
            if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00) return false; // Teredo (2001::/32)
            if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B) return false;  // NAT64
            return (b[0] & 0xE0) == 0x20; // apenas 2000::/3 (unicast global)
        }
    }
}
