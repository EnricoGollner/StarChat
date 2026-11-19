using System.Net;

namespace StarChat.Blazor.Services
{
    /// <summary>
    /// Dados do navegador do circuito atual (scoped). O HttpContext só existe na requisição inicial (render estático do App.razor),
    /// então o IP é capturado lá e repassado ao componente interativo raiz (Routes), que o grava aqui.
    /// </summary>
    public class ClientInfo
    {
        /// <summary>IP real do navegador (já resolvido pelo UseForwardedHeaders a partir do Caddy), ou null se desconhecido.</summary>
        public string? IpAddress { get; set; }

        /// <summary>Formata o IP remoto da conexão, convertendo IPv4 mapeado em IPv6 (::ffff:1.2.3.4) para IPv4.</summary>
        public static string? FormatIp(IPAddress? address)
        {
            if (address == null)
                return null;

            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }
}
