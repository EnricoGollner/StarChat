using Amazon.S3;
using Amazon.S3.Util;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using StarChat.API.Data;
using StarChat.API.Services.S3;
using System.Text.Json;

namespace StarChat.API.Observability
{
    public static class ObservabilityExtensions
    {
        /// <summary>
        /// Serilog: texto legível em Development e JSON (uma linha por evento) nos demais ambientes.
        /// Só são registrados metadados (rota, status, duração, ids); corpos, cabeçalhos, senhas, tokens e mensagens não entram nos logs.
        /// O texto das consultas SQL (que carrega parâmetros) fica em Warning.
        /// </summary>
        public static WebApplicationBuilder AddStructuredLogging(this WebApplicationBuilder builder, string application)
        {
            builder.Host.UseSerilog((context, services, configuration) =>
            {
                configuration
                    .MinimumLevel.Information()
                    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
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

        /// <summary>Correlação por requisição e um log de acesso por requisição (health checks ficam em Debug para não poluir).</summary>
        public static WebApplication UseRequestObservability(this WebApplication app)
        {
            app.UseMiddleware<CorrelationIdMiddleware>();
            app.UseSerilogRequestLogging(options =>
            {
                options.GetLevel = (httpContext, _, exception) =>
                    exception != null || httpContext.Response.StatusCode >= 500 ? LogEventLevel.Error
                    : httpContext.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Debug
                    : LogEventLevel.Information;
            });
            return app;
        }

        public static IServiceCollection AddStarChatHealthChecks(this IServiceCollection services)
        {
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"])
                .AddCheck<S3HealthCheck>("s3", tags: ["ready"]);
            return services;
        }

        /// <summary>/health = liveness (o processo responde, sem dependências); /health/ready = readiness (PostgreSQL e, se configurado, S3).</summary>
        public static WebApplication MapStarChatHealthChecks(this WebApplication app)
        {
            app.MapHealthChecks("/health", new() { Predicate = _ => false, ResponseWriter = WriteResponse }).DisableRateLimiting();
            app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = WriteResponse }).DisableRateLimiting();
            return app;
        }

        /// <summary>Resposta JSON só com nomes e status: mensagens de exceção (que podem trazer host ou usuário do banco) não são expostas.</summary>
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

    /// <summary>Verifica se o PostgreSQL responde pelo EF Core.</summary>
    public sealed class DatabaseHealthCheck(AppDBContext db) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                return await db.Database.CanConnectAsync(cancellationToken)
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy("Sem conexão com o banco.");
            }
            catch (Exception exception)
            {
                return HealthCheckResult.Unhealthy("Falha ao consultar o banco.", exception);
            }
        }
    }

    /// <summary>Verifica o bucket de anexos. Sem S3 configurado (sem chave de acesso), a verificação é ignorada e conta como saudável.</summary>
    public sealed class S3HealthCheck(IAmazonS3 s3, IOptions<S3Settings> options) : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            S3Settings settings = options.Value;
            if (string.IsNullOrWhiteSpace(settings.AccessKey) || string.IsNullOrWhiteSpace(settings.BucketName))
                return HealthCheckResult.Healthy("S3 não configurado.");

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                return await AmazonS3Util.DoesS3BucketExistV2Async(s3, settings.BucketName)
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy("Bucket de anexos inexistente.");
            }
            catch (Exception exception)
            {
                return HealthCheckResult.Unhealthy("Falha ao consultar o S3.", exception);
            }
        }
    }
}
