using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Controllers;
using StarChat.API.Utils;
using StarChat.Core.Data.DTOs;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;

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

        [Fact]
        public async Task Envios_simultaneos_compartilham_o_limite_por_conta()
        {
            var policy = new ChatMessageRateLimitPolicy();
            using var limiter = PartitionedRateLimiter.Create<HttpContext, string>(policy.GetPartition);
            var envios = Enumerable.Range(10, 8).Select(n => Task.Run(() =>
            {
                var context = CreateChatContext("usuario-1", $"203.0.113.{n}");
                using var lease = limiter.AttemptAcquire(context);
                return lease.IsAcquired;
            }));

            Assert.Equal(5, (await Task.WhenAll(envios)).Count(accepted => accepted));

            using var otherUser = limiter.AttemptAcquire(CreateChatContext("usuario-2", "203.0.113.10"));
            Assert.True(otherUser.IsAcquired);
        }

        [Fact]
        public async Task Envio_acima_do_limite_retorna_429_com_aviso_e_retry_after()
        {
            var services = new ServiceCollection().AddLogging().AddMetrics().AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.AddPolicy<string, ChatMessageRateLimitPolicy>(ChatMessageRateLimitPolicy.Name);
            });
            using var provider = services.BuildServiceProvider();
            var app = new ApplicationBuilder(provider);
            app.UseRateLimiter();
            app.Run(context =>
            {
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return Task.CompletedTask;
            });

            var pipeline = app.Build();
            var metadata = typeof(ChatController).GetMethod(nameof(ChatController.SaveMessage))!.GetCustomAttributes();
            var endpoint = new Endpoint(null, new EndpointMetadataCollection(metadata), nameof(ChatController.SaveMessage));

            for (int i = 0; i < 5; i++)
            {
                var allowed = CreateChatContext("usuario-1", "203.0.113.10");
                allowed.SetEndpoint(endpoint);
                await pipeline(allowed);
                Assert.Equal(StatusCodes.Status204NoContent, allowed.Response.StatusCode);
            }

            var rejected = CreateChatContext("usuario-1", "203.0.113.10");
            rejected.SetEndpoint(endpoint);
            using var body = new MemoryStream();
            rejected.Response.Body = body;
            await pipeline(rejected);

            Assert.Equal(StatusCodes.Status429TooManyRequests, rejected.Response.StatusCode);
            Assert.Equal("10", rejected.Response.Headers.RetryAfter.ToString());
            body.Position = 0;
            var response = await JsonSerializer.DeserializeAsync<APIResponse<object>>(body, JsonSerializerOptions.Web);
            Assert.Contains("Tente novamente em 10 segundos", response!.Message);
        }

        private static HttpContext CreateChatContext(string userId, string clientIp)
        {
            var context = CreateContext(clientIp);
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Bearer"));
            return context;
        }
    }
}
