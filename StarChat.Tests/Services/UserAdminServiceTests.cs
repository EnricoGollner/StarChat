using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class UserAdminServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;

        public UserAdminServiceTests()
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

        private async Task<string> CreateUser(string name)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name };
            await users.CreateAsync(user, "senha1234");
            return user.Id;
        }

        private UserAdminService CreateService(IServiceScope scope) => new(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());

        /// <summary>Dá ao usuário os papéis Admin e MasterAdmin, como o AdminSeeder faz.</summary>
        private async Task MakeMaster(IServiceScope scope, string id)
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (string role in new[] { AppRoles.Admin, AppRoles.MasterAdmin })
            {
                if (!await roles.RoleExistsAsync(role))
                    await roles.CreateAsync(new IdentityRole(role));
            }
            await users.AddToRolesAsync((await users.FindByIdAsync(id))!, [AppRoles.Admin, AppRoles.MasterAdmin]);
        }

        [Fact]
        public async Task Promover_usuario_concede_o_papel_Admin()
        {
            string id = await CreateUser("ana");

            using (var scope = _provider.CreateScope())
                Assert.True((await CreateService(scope).PromoteToAdmin(id)).Success);

            using var check = _provider.CreateScope();
            var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(id))!, AppRoles.Admin));
        }

        [Fact]
        public async Task Promover_quem_ja_e_admin_nao_falha()
        {
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            await service.PromoteToAdmin(id);

            Assert.True((await service.PromoteToAdmin(id)).Success);
        }

        [Fact]
        public async Task Promover_usuario_inexistente_falha()
        {
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).PromoteToAdmin("nao-existe");

            Assert.False(result.Success);
        }

        [Fact]
        public async Task Listar_ordena_por_nome_e_marca_os_administradores()
        {
            string bia = await CreateUser("bia");
            await CreateUser("ana");

            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await service.PromoteToAdmin(bia);

            var list = await service.ListUsers();

            Assert.Equal(["ana", "bia"], list.Select(u => u.UserName));
            Assert.False(list[0].IsAdmin);
            Assert.True(list[1].IsAdmin);
        }

        [Fact]
        public async Task Rebaixar_remove_o_papel_Admin()
        {
            string master = await CreateUser("admin");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.PromoteToAdmin(ana);

            Assert.True((await service.DemoteFromAdmin(ana)).Success);

            Assert.False((await service.ListUsers()).Single(u => u.UserName == "ana").IsAdmin);
        }

        [Fact]
        public async Task Administrador_principal_nunca_e_rebaixado()
        {
            string master = await CreateUser("chefe");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.PromoteToAdmin(ana);

            Assert.False((await service.DemoteFromAdmin(master)).Success);

            var list = await service.ListUsers();
            Assert.True(list.Single(u => u.UserName == "chefe").IsAdmin);
            Assert.True(list.Single(u => u.UserName == "chefe").IsMaster);
            Assert.False(list.Single(u => u.UserName == "ana").IsMaster);
        }

        [Fact]
        public async Task Sem_principal_configurado_nao_rebaixa_o_ultimo_admin()
        {
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await service.PromoteToAdmin(ana);

            Assert.False((await service.DemoteFromAdmin(ana)).Success);
        }

        [Fact]
        public async Task Rebaixar_quem_nao_e_admin_ou_nao_existe()
        {
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            Assert.True((await service.DemoteFromAdmin(ana)).Success);
            Assert.False((await service.DemoteFromAdmin("nao-existe")).Success);
        }
    }
}
