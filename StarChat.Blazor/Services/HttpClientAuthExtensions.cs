using System.Net.Http.Headers;

namespace StarChat.Blazor.Services
{
    /// <summary>Envio de requisições autenticadas à API sem mexer nos cabeçalhos padrão do HttpClient.</summary>
    public static class HttpClientAuthExtensions
    {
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
