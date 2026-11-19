using System.Net.Http.Headers;

namespace StarChat.Blazor.Services
{
    /// <summary>Envio de requisições autenticadas à API sem mexer nos cabeçalhos padrão do HttpClient.</summary>
    public static class HttpClientAuthExtensions
    {
        /// <summary>Cabeçalho com o IP do navegador, usado pela API para limitar requisições por pessoa (mesmo nome do StarChat.API).</summary>
        public const string ClientIpHeader = "X-Client-IP";

        /// <summary>
        /// Cria o cliente da API para um serviço do circuito, já com o IP do navegador nos cabeçalhos padrão. Isso cobre também as
        /// chamadas sem token (login, cadastro, refresh, logout). Os cabeçalhos são definidos uma única vez, antes de qualquer envio,
        /// e cada CreateClient devolve uma instância nova, então não há disputa entre requisições nem vazamento entre circuitos.
        /// Os serviços são criados pelos componentes dentro de Routes, que já gravou o IP em <paramref name="clientInfo"/>.
        /// </summary>
        public static HttpClient CreateApiClient(this IHttpClientFactory httpClientFactory, ClientInfo clientInfo)
        {
            var httpClient = httpClientFactory.CreateClient("BaseClient");
            if (!string.IsNullOrEmpty(clientInfo.IpAddress))
                httpClient.DefaultRequestHeaders.TryAddWithoutValidation(ClientIpHeader, clientInfo.IpAddress);

            return httpClient;
        }

        /// <summary>
        /// Envia uma requisição com o token no cabeçalho da própria requisição. Alterar DefaultRequestHeaders não é seguro
        /// com chamadas simultâneas no mesmo circuito (uma pode enviar o token da outra) e deixa o cliente com estado sujo.
        /// </summary>
        public static async Task<HttpResponseMessage> SendAuthorizedAsync(this HttpClient httpClient, HttpMethod method, string uri, string? token, HttpContent? content = null)
        {
            using var request = new HttpRequestMessage(method, uri) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await httpClient.SendAsync(request);
        }
    }
}
