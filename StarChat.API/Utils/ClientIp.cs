using System.Net;

namespace StarChat.API.Utils
{
    /// <summary>
    /// Identifica o navegador que originou a requisição. Todas as chamadas chegam do StarChat.Blazor (mesmo IP de origem),
    /// que informa o IP real do navegador no cabeçalho <see cref="HeaderName"/>.
    /// Confiar no cabeçalho é aceitável porque a API só é acessível pela rede interna do docker compose: quem a chama é o Blazor,
    /// e o navegador não fala com a API diretamente. Se a API for exposta, este cabeçalho passa a ser forjável.
    /// </summary>
    public static class ClientIp
    {
        /// <summary>Cabeçalho com o IP do navegador (o mesmo nome é usado no StarChat.Blazor).</summary>
        public const string HeaderName = "X-Client-IP";

        /// <summary>Partição usada quando o cabeçalho não veio ou não contém um IP válido.</summary>
        public const string UnknownPartition = "desconhecido";

        /// <summary>
        /// Chave de partição do limitador de requisições: o IP do cabeçalho normalizado, ou <see cref="UnknownPartition"/>.
        /// Só aceita IPs válidos, para que valores arbitrários não criem uma partição nova cada.
        /// </summary>
        public static string GetPartitionKey(HttpContext context)
        {
            string? value = context.Request.Headers[HeaderName].FirstOrDefault()?.Trim();
            if (string.IsNullOrEmpty(value) || !IPAddress.TryParse(value, out var address))
                return UnknownPartition;

            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }
}
