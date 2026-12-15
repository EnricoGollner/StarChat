using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Entities;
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
            var user = new ApplicationUser { UserName = name, DisplayName = name };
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
        public async Task GetUser_devolve_o_resumo_com_perfil_e_banimento()
        {
            string master = await CreateUser("chefe");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.BanUser(master, ana);

            var chefe = await service.GetUser(master);
            var banned = await service.GetUser(ana);

            Assert.NotNull(chefe);
            Assert.Equal("chefe", chefe.UserName);
            Assert.True(chefe.IsAdmin);
            Assert.True(chefe.IsMaster);
            Assert.False(chefe.IsBanned);
            Assert.NotNull(banned);
            Assert.False(banned.IsAdmin);
            Assert.True(banned.IsBanned);
        }

        [Fact]
        public async Task GetUser_inexistente_devolve_null()
        {
            using var scope = _provider.CreateScope();

            Assert.Null(await CreateService(scope).GetUser("nao-existe"));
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

        [Fact]
        public async Task Editar_troca_login_e_nome_de_exibicao_e_recusa_repetidos()
        {
            string admin = await CreateUser("admin");
            string ana = await CreateUser("ana");
            await CreateUser("bia");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            Assert.True((await service.UpdateUser(admin, ana, "  AnaMaria ", " Ana M ")).Success);
            var edited = (await service.ListUsers()).Single(u => u.UserName == "AnaMaria");
            Assert.Equal("Ana M", edited.DisplayName);
            Assert.False((await service.UpdateUser(admin, ana, "bia", "Ana M")).Success);
            Assert.False((await service.UpdateUser(admin, ana, "AnaMaria", "BIA")).Success);
            Assert.False((await service.UpdateUser(admin, ana, "AnaMaria", "   ")).Success);
            Assert.False((await service.UpdateUser(admin, ana, "   ", "Ana M")).Success);
        }

        [Fact]
        public async Task Banir_marca_o_usuario_e_desbanir_desfaz()
        {
            string admin = await CreateUser("admin");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            Assert.True((await service.BanUser(admin, ana)).Success);
            Assert.True((await service.ListUsers()).Single(u => u.UserName == "ana").IsBanned);

            Assert.True((await service.UnbanUser(admin, ana)).Success);
            Assert.False((await service.ListUsers()).Single(u => u.UserName == "ana").IsBanned);
        }

        [Fact]
        public async Task Banido_perde_o_acesso_porque_os_papeis_deixam_de_existir()
        {
            string admin = await CreateUser("admin");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            var auth = new AuthenticateService(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());

            Assert.NotNull(await auth.GetRoles(ana));
            await service.BanUser(admin, ana);
            Assert.Null(await auth.GetRoles(ana));
            await service.UnbanUser(admin, ana);
            Assert.NotNull(await auth.GetRoles(ana));
        }

        [Fact]
        public async Task Desconectar_invalida_as_sessoes_do_alvo_e_permite_um_novo_login()
        {
            string admin = await CreateUser("admin");
            string ana = await CreateUser("ana");
            string bia = await CreateUser("bia");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await service.PromoteToAdmin(admin);
            var auth = new AuthenticateService(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());
            var refresh = new RefreshTokenService(scope.ServiceProvider.GetRequiredService<AppDBContext>(),
                new ConfigurationBuilder().Build(), TimeProvider.System);
            var firstSession = await refresh.Issue(ana);
            var secondSession = await refresh.Issue(ana);
            var otherUserSession = await refresh.Issue(bia);

            var disconnected = await service.DisconnectUser(admin, ana);

            Assert.True(disconnected.Success);
            Assert.Null(await auth.GetSessionRoles(ana, 0));
            Assert.NotNull(await auth.GetSessionRoles(ana, disconnected.Data));
            Assert.NotNull(await auth.GetSessionRoles(bia, 0));
            Assert.False((await refresh.Rotate(firstSession.Token)).Success);
            Assert.False((await refresh.Rotate(secondSession.Token)).Success);
            Assert.True((await refresh.Rotate(otherUserSession.Token)).Success);

            var newSession = await refresh.Issue(ana, disconnected.Data);
            var renewed = await refresh.Rotate(newSession.Token);
            Assert.True(renewed.Success);
            Assert.Equal(disconnected.Data, renewed.Data!.SessionVersion);
            Assert.False((await service.GetUser(ana))!.IsBanned);
        }

        [Fact]
        public async Task Desconectar_respeita_a_hierarquia_administrativa()
        {
            string master = await CreateUser("chefe");
            string ana = await CreateUser("ana");
            string bia = await CreateUser("bia");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.PromoteToAdmin(ana);
            await service.PromoteToAdmin(bia);

            Assert.False((await service.DisconnectUser(ana, ana)).Success);
            Assert.False((await service.DisconnectUser(ana, master)).Success);
            Assert.False((await service.DisconnectUser(ana, bia)).Success);
            Assert.True((await service.DisconnectUser(master, bia)).Success);
        }

        [Fact]
        public async Task Ninguem_bane_ou_exclui_a_si_mesmo_nem_o_principal()
        {
            string master = await CreateUser("chefe");
            string ana = await CreateUser("ana");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.PromoteToAdmin(ana);

            Assert.False((await service.BanUser(ana, ana)).Success);
            Assert.False((await service.DeleteUser(ana, ana)).Success);
            Assert.False((await service.BanUser(ana, master)).Success);
            Assert.False((await service.DeleteUser(ana, master)).Success);
            Assert.False((await service.UpdateUser(ana, master, "outro", "Outro")).Success);
        }

        [Fact]
        public async Task Somente_o_principal_altera_outros_administradores()
        {
            string master = await CreateUser("chefe");
            string ana = await CreateUser("ana");
            string bia = await CreateUser("bia");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);
            await MakeMaster(scope, master);
            await service.PromoteToAdmin(ana);
            await service.PromoteToAdmin(bia);

            Assert.False((await service.BanUser(ana, bia)).Success);
            Assert.True((await service.BanUser(master, bia)).Success);
        }

        [Fact]
        public async Task Excluir_remove_a_conta_e_preserva_mensagens_anexos_e_respostas()
        {
            string admin = await CreateUser("admin");
            string ana = await CreateUser("ana");
            using (var seed = _provider.CreateScope())
            {
                var context = seed.ServiceProvider.GetRequiredService<AppDBContext>();
                var original = new ChatMessage
                {
                    UserId = ana,
                    Content = "oi",
                    Attachments = [new() { FileName = "imagem.png", ContentType = "image/png", StorageKey = "chat/imagem.png" }]
                };
                context.ChatMessages.Add(original);
                context.ChatMessages.Add(new ChatMessage { UserId = admin, Content = "olá", ReplyToMessage = original });
                await context.SaveChangesAsync();
            }

            using (var scope = _provider.CreateScope())
                Assert.True((await CreateService(scope).DeleteUser(admin, ana)).Success);

            using var check = _provider.CreateScope();
            var db = check.ServiceProvider.GetRequiredService<AppDBContext>();
            Assert.DoesNotContain(db.Users, u => u.Id == ana);
            var storage = Substitute.For<IFileStorageService>();
            storage.GeneratePreSignedURL("chat/imagem.png").Returns(new PressignedURL { URL = "https://example.com/imagem.png" });
            var chat = new ChatService(db, storage, NullLogger<ChatService>.Instance);

            var messages = (await chat.GetMessages(null, 10, default)).ToArray();
            Assert.Equal(["oi", "olá"], messages.Select(m => m.Text));
            Assert.Null(messages[0].UserId);
            Assert.Equal(ChatMessageResponseDTO.DeletedUserDisplayName, messages[0].DisplayName);
            Assert.Equal("chat/imagem.png", Assert.Single(messages[0].Attachments).StorageKey);
            Assert.Equal(admin, messages[1].UserId);
            Assert.Equal(messages[0].Id, messages[1].ReplyTo?.Id);
            Assert.Null(messages[1].ReplyTo?.UserId);
            Assert.Equal(ChatMessageResponseDTO.DeletedUserDisplayName, messages[1].ReplyTo?.DisplayName);

            var reply = await chat.SaveMessage(admin, "nova resposta", [], default, replyToMessageId: messages[0].Id);
            Assert.True(reply.Success);
            Assert.Equal(ChatMessageResponseDTO.DeletedUserDisplayName, reply.Data?.ReplyTo?.DisplayName);
        }

        [Fact]
        public async Task Acoes_em_usuario_inexistente_falham()
        {
            string admin = await CreateUser("admin");
            using var scope = _provider.CreateScope();
            var service = CreateService(scope);

            Assert.False((await service.BanUser(admin, "nao-existe")).Success);
            Assert.False((await service.DeleteUser(admin, "nao-existe")).Success);
            Assert.False((await service.UpdateUser(admin, "nao-existe", "x", "x")).Success);
        }

        [Fact]
        public async Task RemoveAvatar_administrador_remove_a_foto_de_usuario_comum_mas_nao_a_do_principal()
        {
            string master = await CreateUser("mestre");
            string admin = await CreateUser("adm");
            string user = await CreateUser("comum");
            var avatars = Substitute.For<IAvatarService>();
            avatars.RemoveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());

            using var scope = _provider.CreateScope();
            await MakeMaster(scope, master);
            var service = new UserAdminService(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(), avatars: avatars);
            Assert.True((await service.PromoteToAdmin(admin)).Success);

            Assert.True((await service.RemoveAvatar(admin, user)).Success);
            Assert.False((await service.RemoveAvatar(admin, master)).Success);

            await avatars.Received(1).RemoveAsync(user, Arg.Any<CancellationToken>());
            await avatars.DidNotReceive().RemoveAsync(master, Arg.Any<CancellationToken>());
        }
    }
}
