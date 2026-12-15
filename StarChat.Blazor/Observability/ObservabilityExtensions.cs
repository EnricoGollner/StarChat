using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using System.Text.Json;

namespace StarChat.Blazor.Observability
{
    public static class ObservabilityExtensions
    {
        /// <summary>
        /// Serilog: texto legível em Development e JSON (uma linha por evento) nos demais ambientes.
        /// Só são registrados metadados; senhas, tokens JWT e o conteúdo das mensagens do chat não entram nos logs.
        /// </summary>
        public static WebApplicationBuilder AddStructuredLogging(this WebApplicationBuilder builder, string application)
        {
            builder.Host.UseSerilog((context, services, configuration) =>
            {
                configuration
                    .MinimumLevel.Information()
                    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                    .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                    .ReadFrom.Configuration(context.Configuration)
                    .Enrich.FromLogContext()
                    .Enrich.WithProperty("Application", application);

                if (context.HostingEnvironment.IsDevelopment())
                    configuration.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}");
                else
                    configuration.WriteTo.Console(new RenderedCompactJsonFormatter());
            });
            return builder;
        }

        public static WebApplication UseRequestObservability(this WebApplication app)
        {
            app.UseMiddleware<CorrelationIdMiddleware>();
            app.UseSerilogRequestLogging(options =>
            {
                options.GetLevel = (httpContext, _, exception) =>
                    exception != null || httpContext.Response.StatusCode >= 500 ? LogEventLevel.Error
                    : httpContext.Request.Path.StartsWithSegments("/health") || httpContext.Request.Path.StartsWithSegments("/_blazor") || httpContext.Request.Path.StartsWithSegments("/_framework") ? LogEventLevel.Debug
                    : LogEventLevel.Information;
            });
            return app;
        }

        public static IServiceCollection AddStarChatHealthChecks(this IServiceCollection services)
        {
            services.AddMemoryCache();
            services.AddHealthChecks().AddCheck<ApiHealthCheck>("api", tags: ["ready"]);
            return services;
        }

        /// <summary>/health = liveness (processo responde); /health/ready = readiness (a API, que por sua vez verifica banco e S3).</summary>
        public static WebApplication MapStarChatHealthChecks(this WebApplication app)
        {
            app.MapHealthChecks("/health", new() { Predicate = _ => false, ResponseWriter = WriteResponse });
            app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = WriteResponse });
            return app;
        }

        internal static Task WriteResponse(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = "application/json";
            string status = report.Status.ToString();
            object body = IsInternalCaller(context)
                ? new { status, checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()) }
                : new { status };
            return context.Response.WriteAsync(JsonSerializer.Serialize(body));
        }

        /// <summary>
        /// O detalhe por verificação só vai para quem chega de loopback ou rede interna e sem passar por proxy
        /// (sem X-Forwarded-For); os demais recebem apenas o status geral.
        /// </summary>
        internal static bool IsInternalCaller(HttpContext context)
        {
            var ip = context.Connection.RemoteIpAddress;
            if (ip == null || context.Request.Headers.ContainsKey("X-Forwarded-For")) return false;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (System.Net.IPAddress.IsLoopback(ip)) return true;
            var b = ip.GetAddressBytes();
            return ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                ? b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
                : (b[0] & 0xFE) == 0xFC;
        }

    }

    /// <summary>Consulta o /health/ready da API (a mesma base de ApiSettings:BaseUrl usada pelo cliente "BaseClient").</summary>
    public sealed class ApiHealthCheck(IHttpClientFactory factory, IConfiguration configuration, Microsoft.Extensions.Caching.Memory.IMemoryCache cache) : IHealthCheck
    {
        private const string CacheKey = "health:api";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(8);

        /// <summary>O resultado fica em cache por alguns segundos: o endpoint não vira amplificador de requisições para a API.</summary>
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            if (cache.TryGetValue(CacheKey, out HealthCheckResult cached)) return cached;
            var result = await CheckApiAsync(cancellationToken);
            cache.Set(CacheKey, result, CacheDuration);
            return result;
        }

        private async Task<HealthCheckResult> CheckApiAsync(CancellationToken cancellationToken)
        {
            try
            {
                var baseUrl = configuration.GetValue<string>("ApiSettings:BaseUrl")?.TrimEnd('/');
                using var client = factory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(5);
                using var response = await client.GetAsync($"{baseUrl}/health/ready", cancellationToken);
                return response.IsSuccessStatusCode ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy($"API respondeu {(int)response.StatusCode}.");
            }
            catch (Exception exception)
            {
                return HealthCheckResult.Unhealthy("API inacessível.", exception);
            }
        }
    }
}
