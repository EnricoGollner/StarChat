using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    /// <summary>Convites por código para salas restritas. SQLite em memória.</summary>
    public sealed class RoomInviteTests : IDisposable
    {
        private sealed class FakeClock(DateTimeOffset now) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = now;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly FakeClock _clock = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly ConversationService _conversations;
        private readonly RoomInviteService _invites;

        public RoomInviteTests()
        {
            _connection.Open();
            _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
            _context.Database.EnsureCreated();
            _context.Users.AddRange(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "Ana" },
                new ApplicationUser { Id = "u2", UserName = "bia", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", UserName = "caio", DisplayName = "Caio" },
                new ApplicationUser { Id = "adm", UserName = "adm", DisplayName = "Adm" });
            _context.SaveChanges();
            _conversations = new ConversationService(_context);
            _invites = new RoomInviteService(_context, _clock);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private async Task<long> Room(bool restricted = true) =>
            (await _conversations.CreateRoom("u1", new("Equipe", restricted, []), default))!.Value;

        [Fact]
        public async Task So_o_dono_ou_admin_gera_lista_e_revoga_em_sala_restrita()
        {
            long room = await Room();
            Assert.Null(await _invites.Create(room, "u2", false, new(), default));
            Assert.Null(await _invites.List(room, "u2", false, default));

            var invite = await _invites.Create(room, "u1", false, new(), default);
            Assert.NotNull(invite);
            Assert.Equal(RoomInviteRules.CodeLength, invite.Code.Length);
            Assert.Single((await _invites.List(room, "u1", false, default))!);

            // Admin que não participa de sala restrita não a enxerga; sala pública não tem convite.
            Assert.Null(await _invites.Create(room, "adm", true, new(), default));
            Assert.Null(await _invites.Create(await Room(false), "u1", false, new(), default));
            Assert.Null(await _invites.Create(ConversationDTO.GeneralId, "u1", true, new(), default));

            Assert.False(await _invites.Revoke(room, invite.Id, "u2", false, default));
            Assert.True(await _invites.Revoke(room, invite.Id, "u1", false, default));
            Assert.Empty((await _invites.List(room, "u1", false, default))!);
        }

        [Fact]
        public async Task Entrar_pelo_codigo_ou_link_inclui_na_sala_e_nao_gasta_uso_de_quem_ja_participa()
        {
            long room = await Room();
            var invite = (await _invites.Create(room, "u1", false, new(MaxUses: 1), default))!;

            var joined = await _invites.Join("u1", invite.Code, default);
            Assert.True(joined.Success);
            Assert.Equal(0, (await _invites.List(room, "u1", false, default))![0].Uses);

            joined = await _invites.Join("u2", $"https://chat.local/chat?convite={invite.Code.ToLowerInvariant()}", default);
            Assert.True(joined.Success);
            Assert.Equal(room, joined.Data);
            Assert.True(await _conversations.CanAccess(room, "u2", default));

            // Limite de usos atingido: u3 não entra.
            Assert.False((await _invites.Join("u3", invite.Code, default)).Success);
            Assert.False(await _conversations.CanAccess(room, "u3", default));
        }

        [Fact]
        public async Task Convite_expirado_revogado_ou_desconhecido_e_recusado_com_a_mesma_mensagem()
        {
            long room = await Room();
            var expiring = (await _invites.Create(room, "u1", false, new(ExpiresInHours: 1), default))!;
            var revoked = (await _invites.Create(room, "u1", false, new(), default))!;
            await _invites.Revoke(room, revoked.Id, "u1", false, default);

            Assert.False((await _invites.Join("u2", revoked.Code, default)).Success);
            var unknown = await _invites.Join("u2", "ABCDEFGHJKMN", default);
            var malformed = await _invites.Join("u2", "curto", default);
            Assert.Equal(RoomInviteRules.InvalidMessage, unknown.Errors[0]);
            Assert.Equal(RoomInviteRules.InvalidMessage, malformed.Errors[0]);

            _clock.Now = _clock.Now.AddHours(2);
            Assert.False((await _invites.Join("u2", expiring.Code, default)).Success);
            Assert.Empty((await _invites.List(room, "u1", false, default))!);
        }

        [Fact]
        public async Task Banido_nao_entra_e_sala_excluida_invalida_o_convite()
        {
            long room = await Room();
            var invite = (await _invites.Create(room, "u1", false, new(), default))!;
            var banned = await _context.Users.SingleAsync(u => u.Id == "u3");
            banned.LockoutEnd = DateTimeOffset.MaxValue;
            await _context.SaveChangesAsync();

            Assert.False((await _invites.Join("u3", invite.Code, default)).Success);

            await _context.ChatConversations.Where(c => c.Id == room).ExecuteDeleteAsync();
            Assert.False((await _invites.Join("u2", invite.Code, default)).Success);
        }

        [Fact]
        public void Extrai_codigo_de_link_ou_texto_e_rejeita_o_resto()
        {
            Assert.Equal("ABCDEFGHJKMN", RoomInviteRules.ExtractCode("abcd-efgh-jkmn"));
            Assert.Equal("ABCDEFGHJKMN", RoomInviteRules.ExtractCode("https://x/chat?a=1&convite=ABCDEFGHJKMN"));
            Assert.Null(RoomInviteRules.ExtractCode("ABCDEFGHJKM0"));
            Assert.Null(RoomInviteRules.ExtractCode(null));
        }
    }
}
