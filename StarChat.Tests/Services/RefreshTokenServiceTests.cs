using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class RefreshTokenServiceTests : IDisposable
    {
        private sealed class FakeTime(DateTimeOffset start) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = start;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;
        private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        public RefreshTokenServiceTests()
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

        private RefreshTokenService CreateService(IServiceScope scope, int days = 30) => new(
            scope.ServiceProvider.GetRequiredService<AppDBContext>(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:RefreshTokenDays"] = days.ToString() }).Build(),
            _time);

        private async Task<string> CreateUser(string name)
        {
            using var scope = _provider.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = name, DisplayName = name };
            Assert.True((await users.CreateAsync(user, "senha1234")).Succeeded);
            return user.Id;
        }

        private async Task<IssuedRefreshToken> Issue(string userId)
        {
            using var scope = _provider.CreateScope();
            return await CreateService(scope).Issue(userId);
        }

        private async Task<StarChat.Core.Result<RotatedRefreshToken>> Rotate(string token)
        {
            using var scope = _provider.CreateScope();
            return await CreateService(scope).Rotate(token);
        }

        [Fact]
        public async Task Banco_guarda_apenas_o_hash_do_token()
        {
            string id = await CreateUser("ana");

            IssuedRefreshToken issued = await Issue(id);

            using var scope = _provider.CreateScope();
            var stored = await scope.ServiceProvider.GetRequiredService<AppDBContext>().RefreshTokens.SingleAsync();
            Assert.NotEqual(issued.Token, stored.TokenHash);
            Assert.DoesNotContain(issued.Token, stored.TokenHash);
            Assert.Equal(_time.Now.UtcDateTime.AddDays(30), issued.ExpiresAt);
        }

        [Fact]
        public async Task Rotacao_devolve_token_novo_e_invalida_o_antigo()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken first = await Issue(id);

            var rotated = await Rotate(first.Token);

            Assert.True(rotated.Success);
            Assert.Equal(id, rotated.Data!.UserId);
            Assert.NotEqual(first.Token, rotated.Data.Token);
            Assert.True((await Rotate(rotated.Data.Token)).Success);
        }

        [Fact]
        public async Task Token_desconhecido_e_recusado()
        {
            Assert.False((await Rotate("qualquer-coisa")).Success);
        }

        [Fact]
        public async Task Token_expirado_e_recusado()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken issued = await Issue(id);

            _time.Now = _time.Now.AddDays(31);

            Assert.False((await Rotate(issued.Token)).Success);
        }

        [Fact]
        public async Task Validade_segue_a_configuracao()
        {
            string id = await CreateUser("ana");
            using var scope = _provider.CreateScope();

            IssuedRefreshToken issued = await CreateService(scope, days: 7).Issue(id);

            Assert.Equal(_time.Now.UtcDateTime.AddDays(7), issued.ExpiresAt);
        }

        [Fact]
        public async Task Reuso_de_token_ja_rotacionado_revoga_todas_as_sessoes_do_usuario()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken stolen = await Issue(id);
            IssuedRefreshToken otherDevice = await Issue(id);
            var legit = await Rotate(stolen.Token);

            _time.Now = _time.Now.AddSeconds(RefreshTokenService.ReuseGracePeriod.TotalSeconds + 1);
            var replay = await Rotate(stolen.Token);

            Assert.False(replay.Success);
            Assert.False((await Rotate(legit.Data!.Token)).Success);
            Assert.False((await Rotate(otherDevice.Token)).Success);
        }

        [Fact]
        public async Task Reuso_dentro_da_janela_de_tolerancia_so_recusa_a_perdedora()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken issued = await Issue(id);
            var winner = await Rotate(issued.Token);

            _time.Now = _time.Now.AddSeconds(5);
            var loser = await Rotate(issued.Token);

            Assert.False(loser.Success);
            Assert.True((await Rotate(winner.Data!.Token)).Success);
        }

        [Fact]
        public async Task Logout_revoga_apenas_o_token_informado()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken loggedOut = await Issue(id);
            IssuedRefreshToken otherDevice = await Issue(id);

            using (var scope = _provider.CreateScope())
                await CreateService(scope).Revoke(loggedOut.Token);

            _time.Now = _time.Now.AddMinutes(10);
            Assert.False((await Rotate(loggedOut.Token)).Success);
            Assert.True((await Rotate(otherDevice.Token)).Success);
        }

        [Fact]
        public async Task RevokeAll_derruba_todas_as_sessoes_do_usuario_e_preserva_as_de_outros()
        {
            string ana = await CreateUser("ana");
            string bruno = await CreateUser("bruno");
            IssuedRefreshToken a1 = await Issue(ana);
            IssuedRefreshToken a2 = await Issue(ana);
            IssuedRefreshToken b1 = await Issue(bruno);

            using (var scope = _provider.CreateScope())
                await CreateService(scope).RevokeAll(ana);

            Assert.False((await Rotate(a1.Token)).Success);
            Assert.False((await Rotate(a2.Token)).Success);
            Assert.True((await Rotate(b1.Token)).Success);
        }

        [Fact]
        public async Task Emitir_descarta_tokens_expirados_do_usuario()
        {
            string id = await CreateUser("ana");
            await Issue(id);

            _time.Now = _time.Now.AddDays(31);
            await Issue(id);

            using var scope = _provider.CreateScope();
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDBContext>().RefreshTokens.CountAsync());
        }

        [Fact]
        public async Task DeleteExpired_remove_os_expirados_de_todos_os_usuarios_e_preserva_os_validos()
        {
            string ana = await CreateUser("ana");
            string bruno = await CreateUser("bruno");
            await Issue(ana);
            await Issue(bruno);

            _time.Now = _time.Now.AddDays(31);
            IssuedRefreshToken valid = await Issue(ana);

            int removed;
            using (var scope = _provider.CreateScope())
                removed = await CreateService(scope).DeleteExpired();

            Assert.Equal(1, removed); // o expirado da ana já foi descartado ao emitir o novo; resta o do bruno
            using (var scope = _provider.CreateScope())
                Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDBContext>().RefreshTokens.CountAsync());
            Assert.True((await Rotate(valid.Token)).Success);
        }

        [Fact]
        public async Task Excluir_o_usuario_remove_os_refresh_tokens_dele()
        {
            string id = await CreateUser("ana");
            IssuedRefreshToken issued = await Issue(id);

            using (var scope = _provider.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                Assert.True((await users.DeleteAsync((await users.FindByIdAsync(id))!)).Succeeded);
            }

            Assert.False((await Rotate(issued.Token)).Success);
        }
    }
}
