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
    /// <summary>Threads (respostas em fio). SQLite em memória, storage simulado.</summary>
    public sealed class ChatThreadTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly ChatService _chat;
        private readonly ConversationService _conversations;

        public ChatThreadTests()
        {
            _connection.Open();
            _connection.AddStarChatFunctions();
            _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
            _context.Database.EnsureCreated();
            _context.Users.AddRange(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "Ana" },
                new ApplicationUser { Id = "u2", UserName = "bia", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", UserName = "caio", DisplayName = "Caio" });
            _context.SaveChanges();
            _storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _chat = new ChatService(_context, _storage, NullLogger<ChatService>.Instance);
            _conversations = new ConversationService(_context);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private async Task<long> Send(string user, string text, long? root = null, long conversation = ConversationDTO.GeneralId) =>
            (await _chat.SaveMessage(user, text, [], default, conversationId: conversation, threadRootId: root)).Data!.Id;

        [Fact]
        public async Task Resposta_no_fio_fica_fora_da_linha_do_tempo_e_das_nao_lidas_da_conversa()
        {
            long root = await Send("u1", "pergunta");
            long reply = await Send("u2", "resposta", root);
            long main = await Send("u2", "outra");

            Assert.Equal([root, main], (await _chat.GetMessages(null, 50, default)).Select(m => m.Id));
            Assert.Equal([main], (await _chat.GetMessagesAfter(root, 50, default)).Select(m => m.Id));
            Assert.Empty((await _chat.SearchMessages(new() { Text = "resposta" }, default)).Messages);

            var general = Assert.Single(await _conversations.List("u1", false, default), c => c.Id == ConversationDTO.GeneralId);
            Assert.Equal(1, general.UnreadCount);
            Assert.Equal(root, (await _chat.GetThread(ConversationDTO.GeneralId, root, default))!.Root.Id);
            Assert.Equal(reply, Assert.Single((await _chat.GetThread(ConversationDTO.GeneralId, root, default))!.Replies).Id);
        }

        [Fact]
        public async Task Fio_so_aceita_raiz_da_mesma_conversa_e_que_nao_seja_resposta()
        {
            long root = await Send("u1", "pergunta");
            long reply = await Send("u2", "resposta", root);
            long room = (await _conversations.CreateRoom("u1", new("Equipe", false, []), default))!.Value;

            Assert.False((await _chat.SaveMessage("u2", "x", [], default, threadRootId: reply)).Success);
            Assert.False((await _chat.SaveMessage("u2", "x", [], default, conversationId: room, threadRootId: root)).Success);
            Assert.False((await _chat.SaveMessage("u2", "x", [], default, threadRootId: 9999)).Success);
            Assert.Null(await _chat.GetThread(ConversationDTO.GeneralId, reply, default));
        }

        [Fact]
        public async Task Resumo_conta_respostas_e_nao_lidas_apenas_para_quem_participa_do_fio()
        {
            long root = await Send("u1", "pergunta");
            await Send("u2", "r1", root);
            long last = await Send("u2", "r2", root);

            var author = Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u1", default));
            Assert.Equal((root, 2, 2), (author.RootId, author.ReplyCount, author.UnreadCount));
            // u2 respondeu: as próprias respostas não contam como não lidas. u3 não participa: sem não lidas.
            Assert.Equal(0, Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u2", default)).UnreadCount);
            var outsider = Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u3", default));
            Assert.Equal((2, 0), (outsider.ReplyCount, outsider.UnreadCount));

            Assert.True(await _chat.MarkThreadRead(ConversationDTO.GeneralId, root, "u1", last - 1, default));
            Assert.Equal(1, Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u1", default)).UnreadCount);
            Assert.True(await _chat.MarkThreadRead(ConversationDTO.GeneralId, root, "u1", last, default));
            Assert.True(await _chat.MarkThreadRead(ConversationDTO.GeneralId, root, "u1", last - 1, default));
            Assert.Equal(0, Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u1", default)).UnreadCount);
            Assert.False(await _chat.MarkThreadRead(ConversationDTO.GeneralId, root, "u1", root, default));

            // Abrir o fio sem ter participado passa a acompanhá-lo.
            await Send("u2", "r3", root);
            Assert.True(await _chat.MarkThreadRead(ConversationDTO.GeneralId, root, "u3", last, default));
            Assert.Equal(1, Assert.Single(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u3", default)).UnreadCount);
        }

        [Fact]
        public async Task Marcar_conversa_como_lida_ignora_respostas_de_fio_e_excluir_a_raiz_apaga_o_fio()
        {
            long root = await Send("u1", "pergunta");
            long reply = await Send("u2", "resposta", root);

            Assert.False(await _conversations.MarkRead(ConversationDTO.GeneralId, "u1", reply, default));

            var message = await _chat.GetMessageById(root, default);
            await _chat.DeleteMessage(message!, default);
            Assert.False(await _context.ChatMessages.AnyAsync(m => m.Id == reply));
            Assert.Empty(await _chat.GetThreadSummaries(ConversationDTO.GeneralId, "u1", default));
        }
    }
}
