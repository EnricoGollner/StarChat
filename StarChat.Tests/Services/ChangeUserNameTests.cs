using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class ChangeUserNameTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public ChangeUserNameTests()
        {
            _connection.Open();

            var services = new ServiceCollection();
            services.AddDbContext<AppDBContext>(o => o.UseSqlite(_connection));
            services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                o.User.AllowedUserNameCharacters = string.Empty;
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

        private AuthenticateService CreateService(IServiceScope scope) => new(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());

        private async Task<string> CreateUser(string name)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name };
            Assert.True((await users.CreateAsync(user, "senha1234")).Succeeded);
            return user.Id;
        }

        [Fact]
        public async Task Aceita_qualquer_nome_com_espacos_acentos_e_emojis()
        {
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).ChangeUserName(id, "Ana Lúcia ⭐ #1");

            Assert.True(result.Success);
            Assert.Equal("Ana Lúcia ⭐ #1", result.Data!.UserName);
        }

        [Fact]
        public async Task Nome_ja_usado_por_outro_usuario_e_recusado()
        {
            await CreateUser("Bruno");
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).ChangeUserName(id, "bruno");

            Assert.False(result.Success);
        }

        [Fact]
        public async Task Administrador_principal_pode_trocar_de_nome()
        {
            string id = await CreateUser("admin");
            using (var scope = _provider.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole(AppRoles.MasterAdmin));
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                await users.AddToRoleAsync((await users.FindByIdAsync(id))!, AppRoles.MasterAdmin);
            }

            using var check = _provider.CreateScope();
            var result = await CreateService(check).ChangeUserName(id, "chefe");

            Assert.True(result.Success);
            Assert.Equal("chefe", result.Data!.UserName);
        }

        [Fact]
        public async Task Novo_nome_vale_no_login()
        {
            string id = await CreateUser("ana");
            using (var scope = _provider.CreateScope())
                await CreateService(scope).ChangeUserName(id, "Ana Nova");

            using var check = _provider.CreateScope();
            var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Equal(id, (await users.FindByNameAsync("ana nova"))?.Id);
            Assert.Null(await users.FindByNameAsync("ana"));
        }

        [Theory]
        [InlineData("  Ana  ", "Ana")]
        [InlineData("Ana Lúcia", "Ana Lúcia")]
        [InlineData(null, "")]
        public void Normalizacao_remove_apenas_espacos_das_pontas(string? input, string expected)
        {
            Assert.Equal(expected, UserNameRules.Normalize(input));
        }
    }
}
