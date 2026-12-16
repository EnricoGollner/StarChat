using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    /// <summary>Registro de chamadas não atendidas nas conversas diretas. SQLite em memória, storage simulado.</summary>
    public sealed class CallLogTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly ChatService _chat;
        private readonly ConversationService _conversations;

        public CallLogTests()
        {
            _connection.Open();
            _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
            _context.Database.EnsureCreated();
            _context.Users.AddRange(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "Ana" },
                new ApplicationUser { Id = "u2", UserName = "bia", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", UserName = "caio", DisplayName = "Caio" });
            _context.SaveChanges();

            var storage = Substitute.For<IFileStorageService>();
            storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _chat = new ChatService(_context, storage, NullLogger<ChatService>.Instance);
            _conversations = new ConversationService(_context);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private async Task<long> Direct() => (await _conversations.StartDirect("u1", "u2", default))!.Value;

        [Fact]
        public async Task Chamada_perdida_vira_mensagem_de_quem_ligou_e_conta_como_nao_lida_para_quem_recebeu()
        {
            long direct = await Direct();

            var result = await _chat.RecordCall("u1", direct, new(Guid.NewGuid(), CallOutcome.Missed), default);

            Assert.True(result.Success);
            var message = result.Data!;
            Assert.Equal((CallOutcome.Missed, "u1", "Ana", "📞 Chamada perdida"), (message.Call, message.UserId, message.DisplayName, message.Text));
            var history = Assert.Single(await _chat.GetMessages(null, 10, default, direct));
            Assert.Equal(CallOutcome.Missed, history.Call);

            var forCallee = (await _conversations.List("u2", false, default)).Single(c => c.Id == direct);
            Assert.Equal((1, message.Id), (forCallee.UnreadCount, forCallee.FirstUnreadMessageId));
            Assert.Equal(0, (await _conversations.List("u1", false, default)).Single(c => c.Id == direct).UnreadCount);
        }

        [Fact]
        public async Task A_mesma_chamada_e_registrada_uma_unica_vez()
        {
            long direct = await Direct();
            var callId = Guid.NewGuid();

            var first = await _chat.RecordCall("u1", direct, new(callId, CallOutcome.Declined), default);
            var again = await _chat.RecordCall("u1", direct, new(callId, CallOutcome.Missed), default);

            Assert.Equal(first.Data!.Id, again.Data!.Id);
            Assert.Equal((CallOutcome.Declined, "📞 Chamada recusada"), (again.Data.Call, again.Data.Text));
            Assert.Single(await _chat.GetMessages(null, 10, default, direct));

            // O id de uma chamada já registrada não serve para outra pessoa nem para outra conversa.
            Assert.False((await _chat.RecordCall("u2", direct, new(callId, CallOutcome.Missed), default)).Success);
            long other = (await _conversations.StartDirect("u1", "u3", default))!.Value;
            Assert.False((await _chat.RecordCall("u1", other, new(callId, CallOutcome.Missed), default)).Success);
        }

        [Fact]
        public async Task So_conversa_direta_de_que_o_usuario_participa_e_pedido_valido()
        {
            long direct = await Direct();
            long room = (await _conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;

            Assert.Equal(ChatService.CallConversationMessage,
                (await _chat.RecordCall("u1", room, new(Guid.NewGuid(), CallOutcome.Missed), default)).Errors[0]);
            Assert.Equal(ChatService.CallConversationMessage,
                (await _chat.RecordCall("u1", ConversationDTO.GeneralId, new(Guid.NewGuid(), CallOutcome.Missed), default)).Errors[0]);
            Assert.Equal(ChatService.CallConversationMessage,
                (await _chat.RecordCall("u3", direct, new(Guid.NewGuid(), CallOutcome.Missed), default)).Errors[0]);
            Assert.Equal(ChatService.CallInvalidMessage,
                (await _chat.RecordCall("u1", direct, new(Guid.Empty, CallOutcome.Missed), default)).Errors[0]);
            Assert.Equal(ChatService.CallInvalidMessage,
                (await _chat.RecordCall("u1", direct, new(Guid.NewGuid(), (CallOutcome)99), default)).Errors[0]);

            Assert.Empty(await _chat.GetMessages(null, 10, default, direct));
        }

        [Fact]
        public async Task Registro_de_chamada_nao_pode_ser_editado_nem_encaminhado()
        {
            long direct = await Direct();
            var message = (await _chat.RecordCall("u1", direct, new(Guid.NewGuid(), CallOutcome.Missed), default)).Data!;

            Assert.Null(await _chat.EditMessage(message.Id, "u1", "Atendi, sim", default, direct));
            Assert.Equal("📞 Chamada perdida", Assert.Single(await _chat.GetMessages(null, 10, default, direct)).Text);

            var forward = await _chat.ForwardMessage("u1", direct, message.Id, ConversationDTO.GeneralId, default);
            Assert.Equal(ChatService.ForwardCallMessage, forward.Errors[0]);
        }
    }
}
