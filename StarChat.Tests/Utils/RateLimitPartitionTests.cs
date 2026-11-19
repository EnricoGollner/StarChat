using Microsoft.AspNetCore.Http;
using StarChat.API.Utils;

namespace StarChat.Tests.Utils
{
    public class RateLimitPartitionTests
    {
        private static HttpContext CreateContext(string? clientIp)
        {
            var context = new DefaultHttpContext();
            if (clientIp != null)
                context.Request.Headers[ClientIp.HeaderName] = clientIp;
            return context;
        }

        [Theory]
        [InlineData("203.0.113.10", "203.0.113.10")]
        [InlineData(" 203.0.113.10 ", "203.0.113.10")]
        [InlineData("::ffff:203.0.113.10", "203.0.113.10")]
        [InlineData("2001:db8::1", "2001:db8::1")]
        public void Ip_do_cabecalho_vira_a_particao(string header, string expected) =>
            Assert.Equal(expected, ClientIp.GetPartitionKey(CreateContext(header)));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("nao-e-ip")]
        [InlineData("203.0.113.10, 198.51.100.1")]
        public void Sem_ip_valido_cai_na_particao_desconhecido(string? header) =>
            Assert.Equal(ClientIp.UnknownPartition, ClientIp.GetPartitionKey(CreateContext(header)));

        [Fact]
        public void Ips_diferentes_tem_particoes_diferentes() =>
            Assert.NotEqual(ClientIp.GetPartitionKey(CreateContext("203.0.113.10")), ClientIp.GetPartitionKey(CreateContext("203.0.113.11")));
    }
}
