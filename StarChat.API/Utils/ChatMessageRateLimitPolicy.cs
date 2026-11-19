using Microsoft.AspNetCore.RateLimiting;
using StarChat.Core.Data.DTOs;
using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;

namespace StarChat.API.Utils
{
    public sealed class ChatMessageRateLimitPolicy : IRateLimiterPolicy<string>
    {
        public const string Name = "chat-send";
        private const int WindowSeconds = 10;

        public RateLimitPartition<string> GetPartition(HttpContext context)
        {
            string? userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (context.User.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(userId))
                return RateLimitPartition.GetNoLimiter(string.Empty);

            return RateLimitPartition.GetSlidingWindowLimiter(userId, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromSeconds(WindowSeconds),
                SegmentsPerWindow = WindowSeconds,
                QueueLimit = 0
            });
        }

        public Func<OnRejectedContext, CancellationToken, ValueTask> OnRejected => async (context, cancellationToken) =>
        {
            var response = context.HttpContext.Response;
            // A janela deslizante não informa quanto falta para liberar o próximo envio.
            response.Headers.RetryAfter = WindowSeconds.ToString(CultureInfo.InvariantCulture);
            await response.WriteAsJsonAsync(
                APIResponse<object>.Fail($"Muitas mensagens em sequência. Tente novamente em {WindowSeconds} segundos."),
                cancellationToken);
        };
    }
}
