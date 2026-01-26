using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Models;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Data;

namespace StarChat.API.Extensions
{
    public static class DependencyInjectionAPI
    {
        public static IServiceCollection AddInfrastructureAPI(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("Database");
            services.AddDbContext<AppDBContext>(options => options.UseNpgsql(connectionString));

            services.AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 6;
            })
                .AddErrorDescriber<IdentityErrorDescriberPtBr>()
                .AddEntityFrameworkStores<AppDBContext>()
                .AddDefaultTokenProviders();

            services.AddScoped<IAuthenticateService, AuthenticateService>();
            services.AddScoped<IChatService, ChatService>();

            return services;
        }
    }
}
