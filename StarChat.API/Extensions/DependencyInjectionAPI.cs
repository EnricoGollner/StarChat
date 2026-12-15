using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Gifs;
using StarChat.API.Services.LinkPreview;
using StarChat.API.Services.Interfaces;
using StarChat.API.Services.S3;
using StarChat.API.Utils;
using StarChat.Data;
using System.Net;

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
                options.User.AllowedUserNameCharacters = string.Empty; // qualquer caractere é aceito no nome de usuário
                options.SignIn.RequireConfirmedAccount = false;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 8;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
                .AddErrorDescriber<IdentityErrorDescriberPtBr>()
                .AddEntityFrameworkStores<AppDBContext>()
                .AddDefaultTokenProviders();

            // AWS S3
            var awsS3Settings = configuration.GetSection("AWS:S3");
            services.Configure<S3Settings>(awsS3Settings);
            // Cliente interno: upload e exclusão (ex.: http://minio:9000).
            services.AddSingleton<IAmazonS3>(sp => CreateS3Client(sp.GetRequiredService<IOptions<S3Settings>>().Value, sp.GetRequiredService<IOptions<S3Settings>>().Value.ServiceUrl));

            // Cliente "público": apenas assina URLs de download com o endereço que os navegadores enxergam.
            services.AddKeyedSingleton<IAmazonS3>(S3FileStorageService.PublicClientKey, (sp, _) =>
            {
                var settings = sp.GetRequiredService<IOptions<S3Settings>>().Value;
                return CreateS3Client(settings, string.IsNullOrWhiteSpace(settings.PublicUrl) ? settings.ServiceUrl : settings.PublicUrl);
            });

            services.AddScoped<IFileStorageService, S3FileStorageService>();

            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IAuthenticateService, AuthenticateService>();
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();
            services.AddScoped<IPasswordResetService, PasswordResetService>();
            services.AddScoped<IChatService, ChatService>();
            services.AddScoped<ConversationService>();
            services.AddScoped<RoomInviteService>();
            services.AddScoped<IStickerService, StickerService>();
            services.AddScoped<IAvatarService, AvatarService>();
            services.AddScoped<IProfileCardService, ProfileCardService>();

            // Catálogo de GIFs (GIPHY). Sem Giphy:ApiKey o seletor de GIFs informa que está indisponível.
            services.Configure<GiphySettings>(configuration.GetSection("Giphy"));
            services.AddHttpClient<IGifCatalogService, GiphyCatalogService>(client => client.Timeout = TimeSpan.FromSeconds(15));
            services.AddScoped<IUserAdminService, UserAdminService>();

            // Pré-visualização de links: desligada por padrão (LinkPreview:Mode = Off | Lan | Public).
            services.AddLinkPreview(configuration);

            // Limpeza periódica de anexos órfãos no storage e de refresh tokens expirados.
            services.AddHostedService<MaintenanceService>();

            return services;
        }

        private static AmazonS3Client CreateS3Client(S3Settings settings, string? serviceUrl)
        {
            var credentials = new BasicAWSCredentials(settings.AccessKey, settings.SecretKey);
            var s3Config = new AmazonS3Config();

            if (string.IsNullOrWhiteSpace(serviceUrl))
            {
                s3Config.RegionEndpoint = RegionEndpoint.GetBySystemName(settings.Region);
            }
            else
            {
                // S3 compatível (ex.: RustFS): endpoint próprio e URLs no formato path-style.
                s3Config.ServiceURL = serviceUrl;
                s3Config.ForcePathStyle = true;
                s3Config.AuthenticationRegion = string.IsNullOrWhiteSpace(settings.Region) ? "us-east-1" : settings.Region;
            }

            return new AmazonS3Client(credentials, s3Config);
        }
    }
}
