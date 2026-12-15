using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Blazor.Components.Pages.Chat;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    /// <summary>Silenciar conversas, confirmação de leitura nas diretas e encaminhamento. SQLite em memória, storage simulado.</summary>
    public sealed class ConversationFeaturesTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly ChatService _chat;
        private readonly ConversationService _conversations;

        public ConversationFeaturesTests()
        {
            _connection.Open();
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

        private async Task<ConversationDTO> Find(string userId, long id) =>
            Assert.Single(await _conversations.List(userId, false, default), c => c.Id == id);

        [Fact]
        public async Task Silenciar_e_por_usuario_cria_o_registro_na_sala_publica_e_mantem_o_contador()
        {
            Assert.True(await _conversations.SetMuted(ConversationDTO.GeneralId, "u2", true, default));
            Assert.True((await Find("u2", ConversationDTO.GeneralId)).Muted);
            Assert.False((await Find("u1", ConversationDTO.GeneralId)).Muted);

            var message = (await _chat.SaveMessage("u1", "oi", [], default)).Data!;
            Assert.Equal(1, (await Find("u2", ConversationDTO.GeneralId)).UnreadCount);

            Assert.True(await _conversations.MarkRead(ConversationDTO.GeneralId, "u2", message.Id, default));
            var read = await Find("u2", ConversationDTO.GeneralId);
            Assert.True(read.Muted);
            Assert.Equal(message.Id, read.LastReadMessageId);

            Assert.True(await _conversations.SetMuted(ConversationDTO.GeneralId, "u2", false, default));
            Assert.False((await Find("u2", ConversationDTO.GeneralId)).Muted);
        }

        [Fact]
        public async Task Silenciar_exige_participar_de_sala_restrita_e_de_conversa_direta()
        {
            long room = (await _conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;
            Assert.False(await _conversations.SetMuted(room, "u3", true, default));
            Assert.True(await _conversations.SetMuted(room, "u2", true, default));
            Assert.True((await Find("u2", room)).Muted);
            Assert.False((await Find("u1", room)).Muted);

            long direct = (await _conversations.StartDirect("u1", "u2", default))!.Value;
            Assert.False(await _conversations.SetMuted(direct, "u3", true, default));
            Assert.True(await _conversations.SetMuted(direct, "u1", true, default));
            Assert.False((await Find("u2", direct)).Muted);
            Assert.False(await _conversations.SetMuted(9999, "u1", true, default));
        }

        [Fact]
        public void Conversa_silenciada_nao_gera_notificacao_mas_o_contador_continua_valendo()
        {
            ConversationDTO Room(int unread, bool muted) =>
                new(2, "Sala", ConversationKind.Public, false, false, 0, unread, 0, null, null, Muted: muted);

            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            notifications.ForConversations([Room(0, true)]);
            Assert.Empty(notifications.ForConversations([Room(2, true)]));
            Assert.Single(notifications.ForConversations([Room(3, false)]));

            Assert.Null(notifications.ForGeneralMessage(1, "u1", "Ana", [], "Olá", "me", "Geral", muted: true));
            Assert.NotNull(notifications.ForGeneralMessage(1, "u1", "Ana", [], "Olá", "me", "Geral"));
        }

        [Fact]
        public async Task Visto_nas_diretas_expoe_ate_onde_a_outra_pessoa_leu()
        {
            long direct = (await _conversations.StartDirect("u1", "u2", default))!.Value;
            var first = (await _chat.SaveMessage("u1", "um", [], default, conversationId: direct)).Data!;
            var second = (await _chat.SaveMessage("u1", "dois", [], default, conversationId: direct)).Data!;

            Assert.Equal(0, (await Find("u1", direct)).PeerLastReadMessageId);
            Assert.True(await _conversations.MarkRead(direct, "u2", first.Id, default));
            Assert.Equal(first.Id, (await Find("u1", direct)).PeerLastReadMessageId);
            // O que eu li não vira "visto" para mim mesmo.
            Assert.Equal(0, (await Find("u2", direct)).PeerLastReadMessageId);

            Assert.True(await _conversations.MarkRead(direct, "u2", second.Id, default));
            Assert.Equal(second.Id, (await Find("u1", direct)).PeerLastReadMessageId);
            Assert.Equal(0, (await Find("u1", ConversationDTO.GeneralId)).PeerLastReadMessageId);
        }

        private static Microsoft.AspNetCore.Http.IFormFile File(string name, string type, byte[] content) =>
            new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(content), 0, content.Length, "file", name)
            { Headers = new Microsoft.AspNetCore.Http.HeaderDictionary(), ContentType = type };

        [Fact]
        public async Task Encaminhar_copia_texto_e_anexos_para_outra_conversa_marcando_como_encaminhada()
        {
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "chat/" + call.ArgAt<string>(1));
            _storage.CopyFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "copia/" + call.ArgAt<string>(1));
            long room = (await _conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;
            var original = (await _chat.SaveMessage("u2", "Veja @Ana", [File("nota.txt", "text/plain", [65, 66])], default, conversationId: room)).Data!;

            var result = await _chat.ForwardMessage("u1", room, original.Id, ConversationDTO.GeneralId, default);

            Assert.True(result.Success);
            var forwarded = result.Data!;
            Assert.True(forwarded.Forwarded);
            Assert.Equal(ConversationDTO.GeneralId, forwarded.ConversationId);
            Assert.Equal("u1", forwarded.UserId);
            Assert.Equal("Veja @Ana", forwarded.Text);
            Assert.Empty(forwarded.MentionedUserIds);
            Assert.Null(forwarded.ReplyTo);
            var copy = Assert.Single(forwarded.Attachments);
            Assert.Equal("copia/nota.txt", copy.StorageKey);
            Assert.NotEqual(Assert.Single(original.Attachments).StorageKey, copy.StorageKey);

            Assert.False((await _chat.GetMessages(null, 10, default, room)).Single().Forwarded);
            Assert.True((await _chat.GetMessages(null, 10, default)).Single().Forwarded);
        }

        [Fact]
        public async Task Encaminhar_falha_sem_a_mensagem_original_e_limpa_as_copias_se_o_banco_falhar()
        {
            Assert.False((await _chat.ForwardMessage("u1", ConversationDTO.GeneralId, 12345, ConversationDTO.GeneralId, default)).Success);

            _storage.CopyFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "copia/" + call.ArgAt<string>(1));
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "chat/" + call.ArgAt<string>(1));
            var original = (await _chat.SaveMessage("u1", "oi", [File("a.txt", "text/plain", [1])], default)).Data!;

            // Conversa de destino inexistente: a gravação viola a chave estrangeira e os arquivos copiados são removidos.
            var failed = await _chat.ForwardMessage("u1", ConversationDTO.GeneralId, original.Id, 9999, default);
            Assert.False(failed.Success);
            await _storage.Received(1).DeleteFileAsync("copia/a.txt", Arg.Any<CancellationToken>());
        }
    }
}
