using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using StarChat.API.Services.Interfaces;
using System.Security.Claims;
using System.Text;

namespace StarChat.API.Extensions
{
    public static class DependencyInjectionJWT
    {
        public static IServiceCollection AddInfrastructureJWT(this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddAuthentication(opt =>
            {
                opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                string? jwtSecretKey = configuration["Jwt:SecretKey"];
                if (string.IsNullOrWhiteSpace(jwtSecretKey))
                    throw new InvalidOperationException("Configuração 'Jwt:SecretKey' não foi definida ou está vazia");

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

                // Os papéis do token podem estar desatualizados (o token dura horas): a cada requisição eles são relidos
                // do banco, então promover/rebaixar um usuário vale na hora e usuário removido perde o acesso.
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var authentication = context.HttpContext.RequestServices.GetRequiredService<IAuthenticateService>();

                        if (!await SyncRolesAsync(context.Principal, authentication.GetRoles))
                            context.Fail("Usuário não existe mais ou foi banido.");
                    }
                };
            });

            return services;
        }

        /// <summary>
        /// Troca os papéis do token pelos papéis atuais do banco. Retorna false quando o usuário não existe mais ou foi banido.
        /// </summary>
        public static async Task<bool> SyncRolesAsync(ClaimsPrincipal? principal, Func<string, Task<IList<string>?>> getRoles)
        {
            string? userId = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (principal?.Identity is not ClaimsIdentity identity || string.IsNullOrEmpty(userId))
                return false;

            IList<string>? roles = await getRoles(userId);
            if (roles == null)
                return false;

            foreach (Claim stale in identity.FindAll(identity.RoleClaimType).ToList())
                identity.RemoveClaim(stale);

            foreach (string role in roles)
                identity.AddClaim(new Claim(identity.RoleClaimType, role));

            return true;
        }
    }
}
