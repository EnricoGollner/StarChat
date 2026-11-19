using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using StarChat.API.Data;
using StarChat.API.Extensions;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class AdminSeederTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public AdminSeederTests()
        {
            _connection.Open();

            var services = new ServiceCollection();
            services.AddDbContext<AppDBContext>(o => o.UseSqlite(_connection));
            services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
            }).AddEntityFrameworkStores<AppDBContext>();
            services.AddLogging();
            _provider = services.BuildServiceProvider();

            using var scope = _provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<AppDBContext>().Database.EnsureCreated();
        }

        public void Dispose()
        {
            _provider.Dispose();
            _connection.Dispose();
        }

        private static IConfiguration Config(string? user, string? password) =>
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Admin:UserName"] = user,
                ["Admin:Password"] = password,
            }).Build();

        private async Task Seed(string? user, string? password)
        {
            using var scope = _provider.CreateScope();
            await AdminSeeder.EnsureAdminAsync(scope.ServiceProvider, Config(user, password), NullLogger.Instance);
        }

        private async Task<(ApplicationUser? User, bool IsAdmin)> Find(string name)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByNameAsync(name);
            return (user, user != null && await users.IsInRoleAsync(user, AppRoles.Admin));
        }

        [Fact]
        public async Task Cria_o_papel_e_o_administrador_configurado()
        {
            await Seed("admin", "senha1234");

            var (user, isAdmin) = await Find("admin");
            Assert.NotNull(user);
            Assert.True(isAdmin);
        }

        [Fact]
        public async Task Sem_usuario_configurado_cria_apenas_o_papel()
        {
            await Seed(null, null);

            using var scope = _provider.CreateScope();
            Assert.True(await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().RoleExistsAsync(AppRoles.Admin));
            Assert.Empty(scope.ServiceProvider.GetRequiredService<AppDBContext>().Users);
        }

        [Fact]
        public async Task Sem_senha_nao_cria_o_usuario()
        {
            await Seed("admin", "");

            Assert.Null((await Find("admin")).User);
        }

        [Fact]
        public async Task Senha_fraca_nao_cria_o_usuario()
        {
            await Seed("admin", "abc");

            Assert.Null((await Find("admin")).User);
        }

        [Fact]
        public async Task Usuario_existente_recebe_o_papel_sem_trocar_a_senha()
        {
            using (var scope = _provider.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                await users.CreateAsync(new ApplicationUser { UserName = "ana", DisplayName = "ana" }, "senhaOriginal1");
            }

            await Seed("ana", "outraSenha99");

            var (user, isAdmin) = await Find("ana");
            Assert.True(isAdmin);

            using var check = _provider.CreateScope();
            var manager = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await manager.CheckPasswordAsync(user!, "senhaOriginal1"));
        }

        [Fact]
        public async Task Administrador_configurado_recebe_Admin_e_MasterAdmin()
        {
            await Seed("admin", "senha1234");

            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByNameAsync("admin"))!;
            Assert.True(await users.IsInRoleAsync(user, AppRoles.Admin));
            Assert.True(await users.IsInRoleAsync(user, AppRoles.MasterAdmin));
        }

        [Fact]
        public async Task Renomeado_o_principal_o_boot_seguinte_nao_recria_o_admin_do_env()
        {
            await Seed("admin", "senha1234");

            using (var scope = _provider.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                await users.SetUserNameAsync((await users.FindByNameAsync("admin"))!, "chefe");
            }

            await Seed("admin", "senha1234");

            Assert.Null((await Find("admin")).User);
            using var check = _provider.CreateScope();
            Assert.Equal(1, await check.ServiceProvider.GetRequiredService<AppDBContext>().Users.CountAsync());
            var manager = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Single(await manager.GetUsersInRoleAsync(AppRoles.MasterAdmin));
        }

        [Fact]
        public async Task Com_principal_existente_mudar_o_ADMIN_USERNAME_nao_tem_efeito()
        {
            await Seed("admin", "senha1234");
            await Seed("outro", "senha1234");

            Assert.Null((await Find("outro")).User);
        }

        [Fact]
        public async Task Nome_de_exibicao_ja_usado_nao_cria_o_admin_nem_derruba_a_inicializacao()
        {
            using (var scope = _provider.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                Assert.True((await users.CreateAsync(new ApplicationUser { UserName = "ana", DisplayName = "ADMIN" }, "senha1234")).Succeeded);
            }

            await Seed("admin", "senha1234");

            Assert.Null((await Find("admin")).User);
        }

        [Fact]
        public async Task Executar_duas_vezes_nao_duplica_nada()
        {
            await Seed("admin", "senha1234");
            await Seed("admin", "senha1234");

            using var scope = _provider.CreateScope();
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDBContext>().Users.CountAsync());
        }
    }
}
