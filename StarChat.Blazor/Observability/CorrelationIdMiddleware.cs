using Serilog.Context;

namespace StarChat.Blazor.Observability
{
    /// <summary>
    /// Garante um identificador de correlação por requisição: reaproveita o X-Correlation-ID recebido (se for válido) ou gera um novo,
    /// devolve-o na resposta e o adiciona a todos os logs da requisição (propriedade CorrelationId).
    /// </summary>
    public sealed class CorrelationIdMiddleware(RequestDelegate next)
    {
        public const string HeaderName = "X-Correlation-ID";
        public const string PropertyName = "CorrelationId";
        private const int MaxLength = 64;

        public async Task InvokeAsync(HttpContext context)
        {
            string id = Resolve(context.Request.Headers[HeaderName].FirstOrDefault());
            context.TraceIdentifier = id;
            context.Response.Headers[HeaderName] = id;

            using (LogContext.PushProperty(PropertyName, id))
                await next(context);
        }

        /// <summary>Aceita só valores curtos e simples (letras, dígitos, "-" e "_"), para que o cabeçalho não permita injetar texto nos logs.</summary>
        internal static string Resolve(string? incoming)
        {
            if (!string.IsNullOrEmpty(incoming) && incoming.Length <= MaxLength && incoming.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                return incoming;

            return Guid.NewGuid().ToString("N");
        }
    }
}
