using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace StarChat.Blazor.Extensions
{
    public static class DependencyInjectionHubJWT
    {
        private const string HubPath = "/chatHub";

        /// <summary>
        /// Registra a validação do JWT emitido pela API para autenticar as conexões do SignalR Hub.
        /// Usa o mesmo segredo, emissor e audiência da API.
        /// </summary>
        public static IServiceCollection AddInfrastructureHubJWT(this IServiceCollection services, IConfiguration configuration)
        {
            string? jwtSecretKey = configuration["Jwt:SecretKey"];
            if (string.IsNullOrWhiteSpace(jwtSecretKey))
                throw new InvalidOperationException("Configuração 'Jwt:SecretKey' não foi definida ou está vazia");

            services.AddAuthentication()
                .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = configuration["Jwt:Issuer"],
                        ValidAudience = configuration["Jwt:Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
                        ClockSkew = TimeSpan.Zero
                    };

                    // WebSockets não enviam o header Authorization: o SignalR manda o token na query string.
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];
                            if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubPath))
                                context.Token = accessToken;

                            return Task.CompletedTask;
                        }
                    };
                });

            return services;
        }
    }
}
