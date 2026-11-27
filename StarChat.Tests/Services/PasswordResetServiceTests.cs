using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Data;
using StarChat.API.Data.Entities;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class PasswordResetServiceTests : IDisposable
    {
        private sealed class FakeTime(DateTimeOffset start) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = start;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;
        private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        public PasswordResetServiceTests()
        {
            _connection.Open();

            IConfiguration configuration = new ConfigurationBuilder().Build();
            var services = new ServiceCollection();
            services.AddDbContext<AppDBContext>(o => o.UseSqlite(_connection));
            services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
            })
                .AddEntityFrameworkStores<AppDBContext>()
                .AddDefaultTokenProviders();
            services.AddLogging();
            services.AddSingleton(configuration);
            services.AddSingleton<TimeProvider>(_time);
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();
            services.AddScoped<IPasswordResetService, PasswordResetService>();
            _provider = services.BuildServiceProvider();

            using var scope = _provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<AppDBContext>().Database.EnsureCreated();
        }

        public void Dispose()
        {
            _provider.Dispose();
            _connection.Dispose();
        }

        private async Task<string> CreateUser(string name, params string[] roles)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            foreach (string role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                    await roleManager.CreateAsync(new IdentityRole(role));
            }

            var user = new ApplicationUser { UserName = name, DisplayName = name };
            await users.CreateAsync(user, "senha1234");
            if (roles.Length > 0)
                await users.AddToRolesAsync(user, roles);

            return user.Id;
        }

        private async Task<bool> CheckPassword(string userId, string password)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId);
            return user != null && await users.CheckPasswordAsync(user, password);
        }

        [Fact]
        public async Task SetPasswordByMasterAsync_altera_senha_incrementa_sessao_e_revoga_refresh_tokens()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");

            using (var scope = _provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<IRefreshTokenService>().Issue(userId, 0);

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var result = await service.SetPasswordByMasterAsync(masterId, userId, "novasenha99");

                Assert.True(result.Success);
                Assert.Equal(1, result.Data);
            }

            Assert.True(await CheckPassword(userId, "novasenha99"));
            Assert.False(await CheckPassword(userId, "senha1234"));

            using (var scope = _provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
                Assert.All(db.RefreshTokens.Where(t => t.UserId == userId), t => Assert.NotNull(t.RevokedAt));
            }
        }

        [Fact]
        public async Task SetPasswordByMasterAsync_recusa_admin_comum()
        {
            string adminId = await CreateUser("mod", AppRoles.Admin);
            string userId = await CreateUser("ana");

            using var scope = _provider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
            var result = await service.SetPasswordByMasterAsync(adminId, userId, "novasenha99");

            Assert.False(result.Success);
            Assert.True(await CheckPassword(userId, "senha1234"));
        }

        [Fact]
        public async Task SetPasswordByMasterAsync_recusa_propria_conta_ou_outro_master()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);

            using var scope = _provider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
            var selfResult = await service.SetPasswordByMasterAsync(masterId, masterId, "novasenha99");

            Assert.False(selfResult.Success);
            Assert.True(await CheckPassword(masterId, "senha1234"));
        }

        [Fact]
        public async Task CreateResetLinkAsync_e_CompleteResetAsync_redefinem_senha_uma_unica_vez()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");

            string token;
            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var linkResult = await service.CreateResetLinkAsync(masterId, userId);

                Assert.True(linkResult.Success);
                Assert.False(string.IsNullOrWhiteSpace(linkResult.Data!.Token));
                token = linkResult.Data.Token;
            }

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var firstUse = await service.CompleteResetAsync("ana", token, "novasenha99");
                Assert.True(firstUse.Success);

                var secondUse = await service.CompleteResetAsync("ana", token, "outrasenha99");
                Assert.False(secondUse.Success);
                Assert.Equal(PasswordResetService.InvalidLinkMessage, secondUse.Errors[0]);
            }

            Assert.True(await CheckPassword(userId, "novasenha99"));
        }

        [Fact]
        public async Task CompleteResetAsync_rejeita_token_expirado_ou_usuario_errado()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");
            await CreateUser("bruno");

            string token;
            using (var scope = _provider.CreateScope())
            {
                var link = await scope.ServiceProvider.GetRequiredService<IPasswordResetService>().CreateResetLinkAsync(masterId, userId);
                token = link.Data!.Token;
            }

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var wrongUser = await service.CompleteResetAsync("bruno", token, "novasenha99");
                Assert.False(wrongUser.Success);
                Assert.Equal(PasswordResetService.InvalidLinkMessage, wrongUser.Errors[0]);
            }

            _time.Now = _time.Now.AddMinutes(PasswordResetService.DefaultExpirationMinutes + 1);

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var expired = await service.CompleteResetAsync("ana", token, "novasenha99");
                Assert.False(expired.Success);
                Assert.Equal(PasswordResetService.InvalidLinkMessage, expired.Errors[0]);
            }

            Assert.True(await CheckPassword(userId, "senha1234"));
        }

        [Fact]
        public async Task CompleteResetAsync_senha_fraca_nao_consome_o_link()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");

            string token;
            using (var scope = _provider.CreateScope())
            {
                var link = await scope.ServiceProvider.GetRequiredService<IPasswordResetService>().CreateResetLinkAsync(masterId, userId);
                token = link.Data!.Token;
            }

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var weak = await service.CompleteResetAsync("ana", token, "curta");
                Assert.False(weak.Success);

                var valid = await service.CompleteResetAsync("ana", token, "novasenha99");
                Assert.True(valid.Success);
            }

            Assert.True(await CheckPassword(userId, "novasenha99"));
        }

        [Fact]
        public async Task CreateResetLinkAsync_invalida_link_anterior_do_mesmo_usuario()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");

            string firstToken;
            string secondToken;
            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                firstToken = (await service.CreateResetLinkAsync(masterId, userId)).Data!.Token;
                secondToken = (await service.CreateResetLinkAsync(masterId, userId)).Data!.Token;
            }

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                Assert.False((await service.CompleteResetAsync("ana", firstToken, "novasenha99")).Success);
                Assert.True((await service.CompleteResetAsync("ana", secondToken, "novasenha99")).Success);
            }
        }

        [Fact]
        public async Task CreateResetLinkAsync_recusa_usuario_banido()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);
            string userId = await CreateUser("ana");

            using (var scope = _provider.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var user = (await users.FindByIdAsync(userId))!;
                await users.SetLockoutEnabledAsync(user, true);
                await users.SetLockoutEndDateAsync(user, UserAdminService.BanEnd);

                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var result = await service.CreateResetLinkAsync(masterId, userId);
                Assert.False(result.Success);
            }
        }

        [Fact]
        public async Task ResetMasterPasswordAsync_redefine_senha_do_master_e_derruba_sessoes()
        {
            string masterId = await CreateUser("chefe", AppRoles.Admin, AppRoles.MasterAdmin);

            using (var scope = _provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<IRefreshTokenService>().Issue(masterId, 0);

            using (var scope = _provider.CreateScope())
            {
                var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
                var result = await service.ResetMasterPasswordAsync("emergencia99");

                Assert.True(result.Success);
                Assert.Equal("chefe", result.Data);
            }

            Assert.True(await CheckPassword(masterId, "emergencia99"));

            using (var scope = _provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
                var master = db.Users.Single(u => u.Id == masterId);
                Assert.Equal(1, master.SessionVersion);
                Assert.All(db.RefreshTokens.Where(t => t.UserId == masterId), t => Assert.NotNull(t.RevokedAt));
            }
        }

        [Fact]
        public async Task ResetMasterPasswordAsync_falha_quando_nao_ha_master()
        {
            await CreateUser("ana");

            using var scope = _provider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IPasswordResetService>();
            var result = await service.ResetMasterPasswordAsync("emergencia99");

            Assert.False(result.Success);
        }
    }
}
