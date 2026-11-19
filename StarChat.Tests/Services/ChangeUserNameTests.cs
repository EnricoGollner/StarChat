using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Utils;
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
            var user = new ApplicationUser { UserName = name, DisplayName = name };
            Assert.True((await users.CreateAsync(user, "senha1234")).Succeeded);
            return user.Id;
        }

        [Fact]
        public async Task Aceita_qualquer_nome_com_espacos_acentos_e_emojis()
        {
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).UpdateProfile(id, "Ana Lúcia ⭐ #1", "ana");

            Assert.True(result.Success);
            Assert.Equal("Ana Lúcia ⭐ #1", result.Data!.UserName);
        }

        [Fact]
        public async Task Nome_ja_usado_por_outro_usuario_e_recusado()
        {
            await CreateUser("Bruno");
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).UpdateProfile(id, "bruno", "ana");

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
            var result = await CreateService(check).UpdateProfile(id, "chefe", "admin");

            Assert.True(result.Success);
            Assert.Equal("chefe", result.Data!.UserName);
        }

        [Fact]
        public async Task Novo_nome_vale_no_login()
        {
            string id = await CreateUser("ana");
            using (var scope = _provider.CreateScope())
                await CreateService(scope).UpdateProfile(id, "Ana Nova", "ana");

            using var check = _provider.CreateScope();
            var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Equal(id, (await users.FindByNameAsync("ana nova"))?.Id);
            Assert.Null(await users.FindByNameAsync("ana"));
        }

        [Fact]
        public async Task Nome_de_exibicao_vale_no_chat_sem_mudar_o_login()
        {
            string id = await CreateUser("ana");
            using (var scope = _provider.CreateScope())
                Assert.True((await CreateService(scope).UpdateProfile(id, "ana", "Aninha ⭐")).Success);

            using var check = _provider.CreateScope();
            var users = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByNameAsync("ana"))!;
            Assert.Equal("Aninha ⭐", user.DisplayName);
        }

        [Fact]
        public async Task Nome_de_exibicao_ja_usado_e_recusado_sem_diferenciar_maiusculas()
        {
            await CreateUser("Bruno");
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).UpdateProfile(id, "ana", "BRUNO");

            Assert.False(result.Success);
        }

        [Fact]
        public async Task Cadastro_sem_nome_de_exibicao_usa_o_login_e_recusa_nome_repetido()
        {
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            Assert.True((await service.RegisterUser("carla", "senha1234")).Success);
            Assert.True((await service.RegisterUser("outra", "senha1234", "Carla 2")).Success);
            Assert.False((await service.RegisterUser("carla2", "senha1234", "CARLA")).Success);

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.Equal("carla", (await users.FindByNameAsync("carla"))!.DisplayName);
        }

        [Fact]
        public async Task Banco_recusa_nomes_de_exibicao_que_diferem_so_em_maiusculas()
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
            db.Users.Add(new ApplicationUser { UserName = "ana1", DisplayName = "Ana" });
            await db.SaveChangesAsync();
            db.Users.Add(new ApplicationUser { UserName = "ana2", DisplayName = "ana" });

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        [Fact]
        public async Task Indice_barra_cadastro_que_pula_a_checagem_do_codigo()
        {
            await CreateUser("Ana");
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await Assert.ThrowsAsync<DbUpdateException>(() => users.CreateAsync(new ApplicationUser { UserName = "outra", DisplayName = "ANA" }, "senha1234"));
        }

        [Fact]
        public async Task Violacao_do_indice_vira_a_mensagem_de_nome_ja_usado()
        {
            await CreateUser("Bruno");
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "outro", DisplayName = "BRUNO" };

            // Simula a corrida: a gravação acontece sem a checagem prévia, como se o outro cadastro tivesse chegado no meio.
            var result = await UserProfileUpdater.SaveHandlingDisplayNameConflict(users, user.DisplayName, null, () => users.CreateAsync(user, "senha1234"));

            Assert.False(result.Success);
            Assert.Equal(UserProfileUpdater.DisplayNameTakenError, Assert.Single(result.Errors));
        }

        [Fact]
        public async Task Normalizacao_acompanha_a_troca_do_nome_de_exibicao()
        {
            string id = await CreateUser("ana");
            using (var scope = _provider.CreateScope())
                Assert.True((await CreateService(scope).UpdateProfile(id, "ana", "Aninha ⭐")).Success);

            using var check = _provider.CreateScope();
            var stored = await check.ServiceProvider.GetRequiredService<AppDBContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id);
            Assert.Equal("ANINHA ⭐", stored.NormalizedDisplayName);

            // O nome antigo fica livre para outro usuário.
            Assert.True((await CreateService(check).RegisterUser("outra", "senha1234", "ANA")).Success);
        }

        [Fact]
        public async Task Trocar_so_as_maiusculas_do_proprio_nome_de_exibicao_e_aceito()
        {
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            var result = await CreateService(scope).UpdateProfile(id, "ana", "Ana");

            Assert.True(result.Success);
            Assert.Equal("ANA", result.Data!.NormalizedDisplayName);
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
