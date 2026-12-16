using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using StarChat.Core.Sounds;
using StarChat.Data;
using StarChat.Tests.Utils;

namespace StarChat.Tests.Services
{
    /// <summary>Usa SQLite em memória (suporta transações e ExecuteDelete, ao contrário do provider InMemory).</summary>
    public sealed class ChatServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly ChatService _service;

        public ChatServiceTests()
        {
            _connection.Open();
            _connection.AddStarChatFunctions();
            var options = new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options;
            _context = new AppDBContext(options);
            _context.Database.EnsureCreated();

            _context.Users.Add(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "ana" });
            _context.SaveChanges();

            _storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "chat/" + call.ArgAt<string>(1));

            _service = new ChatService(_context, _storage, NullLogger<ChatService>.Instance);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private void Seed(int count)
        {
            for (int i = 1; i <= count; i++)
                _context.ChatMessages.Add(new ChatMessage { UserId = "u1", Content = $"m{i}", SentAt = DateTime.UtcNow.AddMinutes(i) });
            _context.SaveChanges();
            _context.ChangeTracker.Clear();
        }

        private static IFormFile File(string name, string type, byte[] content) =>
            new FormFile(new MemoryStream(content), 0, content.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = type };

        [Fact]
        public async Task Sala_restrita_isola_busca_citacoes_e_anexos_ao_remover_participante()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia Lima" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;

            Assert.True(await conversations.CanAccess(room, "u2", default));
            Assert.False(await conversations.CanAccess(room, "u3", default));
            var privateMessage = await _service.SaveMessage("u1", "Plano", [File("privado.txt", "text/plain", [65])],
                default, conversationId: room);
            Assert.True(privateMessage.Success);
            var original = privateMessage.Data!;
            Assert.Empty((await _service.SearchMessages(new() { Text = "Plano" }, default)).Messages);
            Assert.Single((await _service.SearchMessages(new() { Text = "Plano" }, default, room)).Messages);
            Assert.Null(await _service.GetMessageById(original.Id, default));
            Assert.False((await _service.SaveMessage("u1", "Citação", [], default, replyToMessageId: original.Id)).Success);
            string key = Assert.Single(original.Attachments).StorageKey;
            Assert.False((await _service.GetPressignedURL(key, default)).Success);
            Assert.True((await _service.GetPressignedURL(key, default, room)).Success);

            Assert.False(await conversations.ModifyMember(room, "u2", new("u3", true), default));
            Assert.True(await conversations.ModifyMember(room, "u1", new("u2", false), default));
            Assert.False(await conversations.MarkRead(room, "u2", original.Id, default));
            Assert.False(await conversations.CanAccess(room, "u2", default));
            await _service.DeleteAllMessages(default);
            Assert.NotNull(await _service.GetMessageById(original.Id, default, room));
        }

        [Fact]
        public async Task Conversa_direta_reutiliza_o_par_e_mantem_cursor_e_mencoes_por_pessoa()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia Lima" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long id = (await conversations.StartDirect("u1", "u2", default))!.Value;
            Assert.Equal(id, await conversations.StartDirect("u2", "u1", default));

            var first = (await _service.SaveMessage("u1", "Oi @[Bia Lima] e @Caio", [], default, conversationId: id)).Data!;
            var second = (await _service.SaveMessage("u1", "Anexo em breve", [], default, conversationId: id)).Data!;
            Assert.Equal("u2", Assert.Single(first.MentionedUserIds));
            var unread = Assert.Single(await conversations.List("u2", false, default), c => c.Id == id);
            Assert.Equal(2, unread.UnreadCount);
            Assert.Equal(1, unread.MentionCount);
            Assert.Equal(first.Id, unread.FirstUnreadMessageId);
            Assert.Equal(first.Id, unread.FirstMentionMessageId);
            Assert.Equal("u1", unread.DirectUserId);
            Assert.Equal("u2", Assert.Single(await conversations.List("u1", false, default), c => c.Id == id).DirectUserId);
            Assert.Null(Assert.Single(await conversations.List("u2", false, default), c => c.Id == ConversationDTO.GeneralId).DirectUserId);
            Assert.DoesNotContain(await conversations.List("u3", true, default), c => c.Id == id);

            Assert.True(await conversations.MarkRead(id, "u2", second.Id, default));
            Assert.True(await conversations.MarkRead(id, "u2", first.Id, default));
            Assert.False(await conversations.MarkRead(ConversationDTO.GeneralId, "u2", second.Id, default));
            var read = Assert.Single(await conversations.List("u2", false, default), c => c.Id == id);
            Assert.Equal(0, read.UnreadCount);
            Assert.Equal(second.Id, read.LastReadMessageId);
        }

        [Fact]
        public async Task Fixadas_e_galeria_respeitam_conversa_e_tipo_de_conteudo()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", DisplayName = "Bia Lima" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", false, null), default))!.Value;
            var sent = await _service.SaveMessage("u1", "Veja https://example.com/guia.", [File("guia.txt", "text/plain", [65])],
                default, conversationId: room);
            Assert.True(sent.Success);
            long messageId = sent.Data!.Id;
            Assert.Equal(0, await _service.SetPin(room, messageId, "u2", false, true, default));
            Assert.Equal(1, await _service.SetPin(room, messageId, "u1", false, true, default));
            Assert.NotNull(Assert.Single(await _service.GetPins(room, null, default)).PinnedAt);
            Assert.Empty(await _service.GetPins(ConversationDTO.GeneralId, null, default));
            var links = await _service.GetGallery(room, ConversationGalleryKind.Links, null, default);
            Assert.Equal("https://example.com/guia", Assert.Single(Assert.Single(links.Entries).Links));
            var files = await _service.GetGallery(room, ConversationGalleryKind.Files, null, default);
            Assert.Equal("guia.txt", Assert.Single(Assert.Single(files.Entries).Attachments).Name);
            Assert.Empty((await _service.GetGallery(room, ConversationGalleryKind.Media, null, default)).Entries);
            Assert.Empty((await _service.GetGallery(ConversationDTO.GeneralId, ConversationGalleryKind.Files, null, default)).Entries);
        }

        [Fact]
        public async Task SearchMessages_combina_filtros_e_pagina_sem_repetir_resultados()
        {
            DateTime sentAt = DateTime.UtcNow;
            for (int i = 0; i < 27; i++)
            {
                _context.ChatMessages.Add(new ChatMessage
                {
                    UserId = "u1", Content = i % 2 == 0 ? "Relatório" : "Revisar",
                    SentAt = sentAt,
                    Attachments = [new() { FileName = "Relatório.PDF", ContentType = "application/pdf", StorageKey = $"chat/{i}" }]
                });
            }
            _context.ChatMessages.AddRange(
                new ChatMessage { UserId = "u1", Content = "Relatório sem PDF", SentAt = sentAt },
                new ChatMessage
                {
                    UserId = "u1", Content = "Relatório anterior", SentAt = sentAt.AddDays(-2),
                    Attachments = [new() { FileName = "Relatório.PDF", ContentType = "application/pdf", StorageKey = "chat/older" }]
                });
            await _context.SaveChangesAsync();

            var filter = new ChatSearchQueryDTO
            {
                Text = ".pdf", Author = "ANA", From = sentAt.AddDays(-1), Until = sentAt.AddDays(1),
                Attachment = ChatAttachmentFilter.Pdf
            };
            var first = await _service.SearchMessages(filter, default);
            Assert.Equal(25, first.Messages.Count);
            Assert.NotNull(first.NextBefore);
            filter.Before = first.NextBefore;
            var second = await _service.SearchMessages(filter, default);
            Assert.Equal(2, second.Messages.Count);
            Assert.Null(second.NextBefore);
            Assert.All(second.Messages, message => Assert.True(message.Id < first.NextBefore));

            filter = new ChatSearchQueryDTO { Text = "sem pdf" };
            Assert.Equal("Relatório sem PDF", Assert.Single((await _service.SearchMessages(filter, default)).Messages).Text);
        }

        [Fact]
        public async Task SearchMessages_ignora_acentos_e_maiusculas_no_texto_no_arquivo_e_no_autor()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", UserName = "jose", DisplayName = "José" });
            _context.ChatMessages.AddRange(
                new ChatMessage { UserId = "u1", Content = "Eu NÃO vou", SentAt = DateTime.UtcNow },
                new ChatMessage { UserId = "u2", Content = "Plano de AÇÃO", SentAt = DateTime.UtcNow },
                new ChatMessage
                {
                    UserId = "u1", Content = "segue", SentAt = DateTime.UtcNow,
                    Attachments = [new() { FileName = "Orçamento.pdf", ContentType = "application/pdf", StorageKey = "chat/orc" }]
                },
                new ChatMessage { UserId = "u1", Content = "100% certo", SentAt = DateTime.UtcNow });
            await _context.SaveChangesAsync();

            async Task<List<string?>> Search(string? text, string? author = null)
                => (await _service.SearchMessages(new() { Text = text, Author = author }, default)).Messages.Select(m => m.Text).ToList();

            Assert.Equal(["Eu NÃO vou"], await Search("nao"));
            Assert.Equal(["Eu NÃO vou"], await Search("Não"));
            Assert.Equal(["Plano de AÇÃO"], await Search("acao"));
            Assert.Equal(["segue"], await Search("ORCAMENTO"));
            Assert.Equal(["Plano de AÇÃO"], await Search(null, "jose"));
            // Curingas do usuário são texto literal.
            Assert.Equal(["100% certo"], await Search("0% c"));
            Assert.Empty(await Search("n_o"));
        }

        [Fact]
        public async Task EditMessage_atualiza_historico_e_citacao_apenas_para_o_autor()
        {
            Seed(1);
            long id = await _context.ChatMessages.Select(message => message.Id).SingleAsync();
            var reply = await _service.SaveMessage("u1", "Resposta", [], default, replyToMessageId: id);
            Assert.True(reply.Success);

            Assert.Null(await _service.EditMessage(id, "outro", "Texto alterado", default));
            var changed = Assert.IsType<ChatMessageUpdateDTO>(await _service.EditMessage(id, "u1", "Texto alterado", default));
            Assert.NotNull(changed.EditedAt);
            Assert.Equal(1, changed.Revision);
            Assert.Equal(changed.Revision, (await _service.EditMessage(id, "u1", "Texto alterado", default))?.Revision);

            var history = (await _service.GetMessages(null, 10, default)).ToList();
            Assert.Equal("Texto alterado", history[0].Text);
            Assert.Equal("Texto alterado", history[1].ReplyTo?.Text);
            Assert.Equal(changed.Revision, history[1].ReplyTo?.Revision);
        }

        [Fact]
        public async Task SetReaction_e_idempotente_e_remove_apenas_a_reacao_solicitada()
        {
            Seed(1);
            long id = await _context.ChatMessages.Select(message => message.Id).SingleAsync();
            string like = "👍";
            string heart = "❤️";

            await _service.SetReaction(id, "u1", new(like, true), default);
            var repeated = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new(like, true), default));
            Assert.Single(repeated.Reactions);
            var replaced = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new(heart, true), default));
            Assert.Equal(heart, Assert.Single(replaced.Reactions).Emoji);
            var removed = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new(like, false), default));
            Assert.Equal(heart, Assert.Single(removed.Reactions).Emoji);
            Assert.True(removed.Revision > repeated.Revision);

            var restored = Assert.Single(await _service.GetMessagesAfter(id - 1, 100, default));
            Assert.Equal(heart, Assert.Single(restored.Reactions).Emoji);
            Assert.Equal(removed.Revision, restored.Revision);
            Assert.Null(await _service.SetReaction(id + 1, "u1", new(like, true), default));
        }

        [Fact]
        public async Task SetReaction_substitui_sem_afetar_outros_usuarios_e_permite_remover_e_reagir_novamente()
        {
            Seed(1);
            _context.Users.Add(new ApplicationUser { Id = "u2", UserName = "bia", DisplayName = "bia" });
            await _context.SaveChangesAsync();
            long id = await _context.ChatMessages.Select(message => message.Id).SingleAsync();
            await _service.SetReaction(id, "u2", new("👍", true), default);
            foreach (string emoji in new[] { "👍", "👩🏽‍🚀", "🏳️‍🌈", "👍" })
            {
                var update = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new(emoji, true), default));
                Assert.Equal(emoji, Assert.Single(update.Reactions, r => r.UserId == "u1").Emoji);
                Assert.Equal("👍", Assert.Single(update.Reactions, r => r.UserId == "u2").Emoji);
            }
            var removed = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new("👍", false), default));
            Assert.Equal("u2", Assert.Single(removed.Reactions).UserId);
            var added = Assert.IsType<ChatMessageUpdateDTO>(await _service.SetReaction(id, "u1", new("👍", true), default));
            Assert.Equal(2, added.Reactions.Count);
        }

        [Fact]
        public async Task Banco_impede_duas_reacoes_do_mesmo_usuario_na_mesma_mensagem()
        {
            Seed(1);
            long id = await _context.ChatMessages.Select(message => message.Id).SingleAsync();
            await _service.SetReaction(id, "u1", new("👍", true), default);
            _context.ChatReactions.Add(new ChatMessageReaction { MessageId = id, UserId = "u1", Emoji = "❤️" });
            await Assert.ThrowsAsync<DbUpdateException>(() => _context.SaveChangesAsync());
        }

        [Fact]
        public void Catalogo_de_reacoes_inclui_emojis_compostos_e_rejeita_texto_livre()
        {
            var catalog = StarChat.Core.Emojis.EmojiCatalog.BySymbol;
            Assert.True(catalog.Count > 3900);
            Assert.Contains("👩🏽‍🚀", catalog.Keys);
            Assert.Contains("🏳️‍🌈", catalog.Keys);
            Assert.DoesNotContain("texto", catalog.Keys);
            Assert.All(catalog.Keys, emoji => Assert.InRange(emoji.Length, 1, 16));
        }

        private static byte[] CreatePng(int width, int height)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        /// <summary>Simula indisponibilidade do banco no momento de gravar.</summary>
        private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
        {
            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
                throw new InvalidOperationException("banco fora");
        }

        [Fact]
        public async Task GetMessages_devolve_as_mais_recentes_em_ordem_cronologica()
        {
            Seed(10);

            var result = (await _service.GetMessages(null, 3, default)).ToList();

            Assert.Equal(["m8", "m9", "m10"], result.Select(m => m.Text));
            Assert.All(result, m => Assert.Equal("ana", m.DisplayName));
        }

        [Fact]
        public async Task GetMessages_com_beforeId_pagina_para_tras()
        {
            Seed(10);
            long lastId = _context.ChatMessages.AsNoTracking().Max(m => m.Id);

            var result = (await _service.GetMessages(lastId - 2, 3, default)).ToList();

            Assert.Equal(["m5", "m6", "m7"], result.Select(m => m.Text));
        }

        [Fact]
        public async Task GetMessages_sem_mais_mensagens_devolve_vazio()
        {
            Seed(2);
            long firstId = _context.ChatMessages.AsNoTracking().Min(m => m.Id);

            Assert.Empty(await _service.GetMessages(firstId, 10, default));
        }

        [Fact]
        public async Task GetMessagesAfter_devolve_as_posteriores_em_ordem_cronologica()
        {
            Seed(10);
            long firstId = _context.ChatMessages.AsNoTracking().Min(m => m.Id);

            var result = (await _service.GetMessagesAfter(firstId + 6, 10, default)).ToList();

            Assert.Equal(["m8", "m9", "m10"], result.Select(m => m.Text));
        }

        [Fact]
        public async Task GetMessagesAfter_respeita_o_limite_a_partir_da_mais_antiga()
        {
            Seed(10);
            long firstId = _context.ChatMessages.AsNoTracking().Min(m => m.Id);

            var result = (await _service.GetMessagesAfter(firstId, 2, default)).ToList();

            Assert.Equal(["m2", "m3"], result.Select(m => m.Text));
        }

        [Fact]
        public async Task SaveMessage_armazena_codigo_fonte_como_texto_simples()
        {
            var file = File("app.ts", "video/mp2t", "const value = 1;"u8.ToArray());
            var result = await _service.SaveMessage("u1", null, [file], default);

            Assert.True(result.Success);
            var attachment = Assert.Single(result.Data!.Attachments);
            Assert.Equal("app.ts", attachment.Name);
            Assert.Equal("text/plain", attachment.ContentType);
            await _storage.Received(1).UploadFileAsync(Arg.Any<Stream>(), "app.ts", "text/plain", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SaveMessage_somente_texto_persiste_e_retorna_dto()
        {
            const string text = "olá 👩🏽‍💻";
            var result = await _service.SaveMessage("u1", text, [], default);

            Assert.True(result.Success);
            Assert.Equal(text, result.Data!.Text);
            Assert.Equal("ana", result.Data.DisplayName);
            Assert.Equal(1, await _context.ChatMessages.CountAsync());
        }

        [Fact]
        public async Task SaveMessage_com_som_grava_a_chave_e_o_texto_do_catalogo()
        {
            var result = await _service.SaveMessage("u1", "texto ignorado", [], default, soundKey: "sino");

            Assert.True(result.Success);
            Assert.Equal("sino", result.Data!.SoundKey);
            Assert.Equal(SoundCatalog.FromId("sino")!.MessageText, result.Data.Text);
            var saved = await _service.GetMessageById(result.Data.Id, default);
            Assert.Equal("sino", saved!.SoundKey);
            Assert.Equal("sino", Assert.Single(await _service.GetMessages(null, 10, default)).SoundKey);
        }

        [Fact]
        public async Task SaveMessage_com_texto_igual_ao_de_um_som_nao_vira_som()
        {
            var result = await _service.SaveMessage("u1", SoundCatalog.FromId("sino")!.MessageText, [], default);

            Assert.True(result.Success);
            Assert.Null(result.Data!.SoundKey);
        }

        [Fact]
        public async Task SaveMessage_recusa_som_desconhecido()
        {
            var result = await _service.SaveMessage("u1", null, [], default, soundKey: "trombeta");

            Assert.False(result.Success);
            Assert.Equal(ChatService.UnknownSoundMessage, result.Errors[0]);
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
        }

        [Fact]
        public async Task SaveMessage_recusa_som_com_anexo()
        {
            var result = await _service.SaveMessage("u1", null, [File("a.txt", "text/plain", [65])], default, soundKey: "sino");

            Assert.False(result.Success);
            Assert.Equal(ChatService.SoundWithAttachmentsMessage, result.Errors[0]);
            await _storage.DidNotReceiveWithAnyArgs().UploadFileAsync(default!, default!, default!, default);
        }

        [Fact]
        public async Task SaveMessage_persiste_resposta_e_retorna_citacao_fora_da_pagina_do_original()
        {
            var original = await _service.SaveMessage("u1", null,
                [File("a.pdf", "application/pdf", [1])], default);
            long originalId = original.Data!.Id;
            var saved = await _service.SaveMessage("u1", "Recebi!", [], default, replyToMessageId: originalId);

            Assert.True(saved.Success);
            var reference = Assert.IsType<ChatMessageReferenceDTO>(saved.Data!.ReplyTo);
            Assert.Equal(originalId, reference.Id);
            Assert.Equal("ana", reference.DisplayName);
            Assert.Equal(1, reference.AttachmentCount);
            Assert.Equal("application/pdf", reference.FirstAttachmentContentType);

            _context.ChangeTracker.Clear();
            var newest = Assert.Single(await _service.GetMessages(null, 1, default));
            var afterOriginal = Assert.Single(await _service.GetMessagesAfter(originalId, 1, default));
            Assert.Equal(reference, newest.ReplyTo);
            Assert.Equal(reference, afterOriginal.ReplyTo);

            var message = await _service.GetMessageById(originalId, default);
            await _service.DeleteMessage(message!, default);
            var remaining = Assert.Single(await _service.GetMessages(null, 10, default));
            Assert.Equal("Recebi!", remaining.Text);
            Assert.Null(remaining.ReplyTo);
        }

        [Fact]
        public async Task SaveMessage_com_original_inexistente_falha_antes_do_upload()
        {
            var result = await _service.SaveMessage("u1", null,
                [File("a.pdf", "application/pdf", [1])], default, replyToMessageId: 999);

            Assert.False(result.Success);
            await _storage.DidNotReceive().UploadFileAsync(
                Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
            Assert.Empty(await _context.ChatMessages.ToListAsync());
        }

        [Fact]
        public async Task SaveMessage_persiste_figurinha_animada_e_preserva_bytes_no_storage()
        {
            // WebP de 32 × 32 com dois quadros.
            byte[] graphic = Convert.FromBase64String(
                "UklGRtgAAABXRUJQVlA4WAoAAAACAAAAHwAAHwAAQU5JTQYAAAAAAAAAAABBTk1GUgAAAAAAAAAAAB8AAB8AAGQAAAJWUDggOgAAABADAJ0B" +
                "KiAAIAA+bTSWR6QjIiEoCACADYllAHYAAICgoAD+8MQL/7oMs4abf//qDP/IM/8gz9PAAABBTk1GUgAAAAAAAAAAAB8AAB8AAGQAAAJWUDgg" +
                "OgAAAFADAJ0BKiAAIAA+bTKVR6QioiEoCACADYllAHYA/AAAgyggAP7hw3//5SrwWN0ef//Owey796iAAAA=");
            var file = File("animada.webp", "image/webp", graphic);
            Assert.Null(await FileValidator.ValidateStickerAsync(file, default));

            byte[]? stored = null;
            _storage.UploadFileAsync(Arg.Any<Stream>(), file.FileName, file.ContentType, Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    using var copy = new MemoryStream();
                    call.Arg<Stream>().CopyTo(copy);
                    stored = copy.ToArray();
                    return "chat/animada.webp";
                });

            var result = await _service.SaveMessage("u1", null, [file], default, isSticker: true);

            Assert.True(result.Success);
            Assert.True(result.Data!.IsSticker);
            Assert.Equal(graphic, stored);

            _context.ChangeTracker.Clear();
            var history = Assert.Single(await _service.GetMessages(null, 1, default));
            Assert.True(history.IsSticker);
            Assert.Null(history.Text);
            Assert.Equal("image/webp", Assert.Single(history.Attachments).ContentType);
        }

        [Fact]
        public async Task SaveMessage_com_anexo_envia_ao_storage_e_gera_url()
        {
            var result = await _service.SaveMessage("u1", null, [File("a.pdf", "application/pdf", [1, 2, 3])], default);

            Assert.True(result.Success);
            var attachment = Assert.Single(result.Data!.Attachments);
            Assert.Equal("a.pdf", attachment.Name);
            Assert.Equal("chat/a.pdf", attachment.StorageKey);
            Assert.Equal("https://x/chat/a.pdf", attachment.PresignedURL.URL);
            Assert.Equal(1, await _context.ChatAttachments.CountAsync());
        }

        [RequiresFfmpeg]
        public async Task SaveMessage_somente_audio_converte_e_persiste_metadados()
        {
            byte[] audio = await FfmpegAudioTestData.GenerateAsync("webm", "libopus");
            var result = await _service.SaveMessage("u1", null, [File("voz.webm", "audio/webm;codecs=opus", audio)], default);

            Assert.True(result.Success, string.Join("\n", result.Errors));
            var response = Assert.Single(result.Data!.Attachments);
            Assert.Equal("voz.m4a", response.Name);
            Assert.Equal("audio/mp4", response.ContentType);
            Assert.InRange(response.DurationMs!.Value, 1850, 2150);
            Assert.Equal(64, Convert.FromBase64String(response.Waveform!).Length);
            await _storage.Received(1).UploadFileAsync(Arg.Any<Stream>(), "voz.m4a", "audio/mp4", Arg.Any<CancellationToken>());

            var saved = Assert.Single(await _context.ChatAttachments.AsNoTracking().ToListAsync());
            Assert.Equal(response.Name, saved.FileName);
            Assert.Equal(response.ContentType, saved.ContentType);
            Assert.Equal(response.DurationMs, saved.DurationMs);
            Assert.Equal(response.Waveform, saved.Waveform);
            var history = Assert.Single(await _service.GetMessages(null, 1, default));
            var attachment = Assert.Single(history.Attachments);
            Assert.Equal(saved.DurationMs, attachment.DurationMs);
            Assert.Equal(saved.Waveform, attachment.Waveform);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SaveMessage_com_audio_invalido_falha_antes_de_qualquer_upload(bool withPdf)
        {
            var files = new List<IFormFile>();
            if (withPdf)
                files.Add(File("arquivo.pdf", "application/pdf", "%PDF-1.7"u8.ToArray()));
            files.Add(File("voz.webm", "audio/webm", [0x1A, 0x45, 0xDF, 0xA3, 0]));

            var result = await _service.SaveMessage("u1", null, files, default);

            Assert.False(result.Success);
            string error = Assert.Single(result.Errors);
            Assert.Contains("áudio", error);
            Assert.DoesNotContain("ffmpeg", error, StringComparison.OrdinalIgnoreCase);
            await _storage.DidNotReceive().UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
            Assert.Empty(await _context.ChatMessages.ToListAsync());
            Assert.Empty(await _context.ChatAttachments.ToListAsync());
        }

        [Fact]
        public async Task SaveMessage_com_falha_no_upload_nao_grava_e_apaga_arquivos_enviados()
        {
            _storage.UploadFileAsync(Arg.Any<Stream>(), "b.pdf", Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns<string>(_ => throw new InvalidOperationException("storage fora"));

            var result = await _service.SaveMessage("u1", "x",
                [File("a.pdf", "application/pdf", [1]), File("b.pdf", "application/pdf", [2]), File("c.pdf", "application/pdf", [3])], default);

            Assert.False(result.Success);
            Assert.Contains("Não foi possível salvar a mensagem.", result.Errors);
            Assert.DoesNotContain("storage fora", result.Errors);
            // Os uploads são paralelos: os que concluíram são removidos; o que falhou não chegou ao storage.
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
            await _storage.Received(1).DeleteFileAsync("chat/c.pdf", Arg.Any<CancellationToken>());
            await _storage.DidNotReceive().DeleteFileAsync("chat/b.pdf", Arg.Any<CancellationToken>());
            _context.ChangeTracker.Clear();
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            Assert.Equal(0, await _context.ChatAttachments.CountAsync());
        }

        [Fact]
        public async Task SaveMessage_com_falha_no_banco_apaga_arquivos_do_storage()
        {
            var options = new DbContextOptionsBuilder<AppDBContext>()
                .UseSqlite(_connection)
                .AddInterceptors(new FailingSaveChangesInterceptor())
                .Options;
            using var failingContext = new AppDBContext(options);
            var service = new ChatService(failingContext, _storage, NullLogger<ChatService>.Instance);

            var result = await service.SaveMessage("u1", "x",
                [File("a.pdf", "application/pdf", [1]), File("b.pdf", "application/pdf", [2])], default);

            Assert.False(result.Success);
            Assert.Contains("Não foi possível salvar a mensagem.", result.Errors);
            Assert.DoesNotContain("banco fora", result.Errors);
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
            await _storage.Received(1).DeleteFileAsync("chat/b.pdf", Arg.Any<CancellationToken>());
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            Assert.Equal(0, await _context.ChatAttachments.CountAsync());
        }

        [Fact]
        public async Task SaveMessage_size_do_anexo_e_o_tamanho_armazenado_apos_compressao()
        {
            byte[] png = CreatePng(2560, 1280);
            long storedLength = -1;
            _storage.UploadFileAsync(Arg.Any<Stream>(), "foto.png", Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    storedLength = call.Arg<Stream>().Length;
                    return "chat/foto.png";
                });

            var result = await _service.SaveMessage("u1", null, [File("foto.png", "image/png", png)], default);

            Assert.True(result.Success);
            var attachment = Assert.Single(result.Data!.Attachments);
            Assert.NotEqual((long)png.Length, storedLength); // a imagem foi recomprimida (reduzida para 1280 px)
            Assert.Equal(storedLength, attachment.Size);
            _context.ChangeTracker.Clear();
            Assert.Equal(storedLength, (await _context.ChatAttachments.SingleAsync()).Size);
        }

        [Fact]
        public async Task DeleteMessage_remove_mensagem_anexos_e_arquivos_do_storage()
        {
            var saved = await _service.SaveMessage("u1", "x", [File("a.pdf", "application/pdf", [1])], default);
            _context.ChangeTracker.Clear();

            // Simula a entidade vinda de consulta sem rastreamento, como no controller.
            var message = await _service.GetMessageById(saved.Data!.Id, default);
            await _service.DeleteMessage(message!, default);

            _context.ChangeTracker.Clear();
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            Assert.Equal(0, await _context.ChatAttachments.CountAsync());
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
            Assert.Equal(1, await _context.Users.CountAsync());
        }

        [Fact]
        public async Task DeleteMessage_com_falha_no_storage_nao_lanca_e_remove_os_demais_arquivos()
        {
            var saved = await _service.SaveMessage("u1", "x",
                [File("a.pdf", "application/pdf", [1]), File("b.pdf", "application/pdf", [2]), File("c.pdf", "application/pdf", [3])], default);
            _context.ChangeTracker.Clear();
            _storage.DeleteFileAsync("chat/b.pdf", Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("storage fora")));

            using var requestCancellation = new CancellationTokenSource();

            var message = await _service.GetMessageById(saved.Data!.Id, default);
            await _service.DeleteMessage(message!, requestCancellation.Token);

            _context.ChangeTracker.Clear();
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            Assert.Equal(0, await _context.ChatAttachments.CountAsync());
            // Limpeza pós-commit sem o token da requisição.
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", CancellationToken.None);
            await _storage.Received(1).DeleteFileAsync("chat/b.pdf", CancellationToken.None);
            await _storage.Received(1).DeleteFileAsync("chat/c.pdf", CancellationToken.None);
        }

        [Fact]
        public async Task DeleteMessage_inexistente_nao_lanca_nem_toca_no_storage()
        {
            await _service.DeleteMessage(new ChatMessage { Id = 999 }, default);

            await _storage.DidNotReceive().DeleteFileAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task DeleteAllMessages_limpa_tudo_e_remove_arquivos()
        {
            await _service.SaveMessage("u1", "1", [File("a.pdf", "application/pdf", [1])], default);
            await _service.SaveMessage("u1", "2", [], default);
            _context.ChangeTracker.Clear();

            await _service.DeleteAllMessages(default);

            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task DeleteAllMessages_com_falha_no_storage_nao_lanca_e_remove_os_demais_arquivos()
        {
            await _service.SaveMessage("u1", "1", [File("a.pdf", "application/pdf", [1])], default);
            await _service.SaveMessage("u1", "2", [File("b.pdf", "application/pdf", [2])], default);
            _context.ChangeTracker.Clear();
            _storage.DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("storage fora")));

            await _service.DeleteAllMessages(default);

            Assert.Equal(0, await _context.ChatMessages.CountAsync());
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
            await _storage.Received(1).DeleteFileAsync("chat/b.pdf", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task GetMessageById_nulo_devolve_nulo() =>
            Assert.Null(await _service.GetMessageById(null, default));

        [Fact]
        public async Task GetPressignedURL_devolve_falha_quando_o_storage_lanca()
        {
            await _service.SaveMessage("u1", null, [File("a.pdf", "application/pdf", [1])], default);
            _storage.GeneratePreSignedURL("chat/a.pdf").Returns(_ => throw new InvalidOperationException("boom"));

            var result = await _service.GetPressignedURL("chat/a.pdf", default);

            Assert.False(result.Success);
            Assert.Contains("Não foi possível gerar o link do anexo.", result.Errors);
            Assert.DoesNotContain("boom", result.Errors);
        }

        [Fact]
        public async Task GetPressignedURL_chave_inexistente_devolve_falha_sem_chamar_o_storage()
        {
            var result = await _service.GetPressignedURL("chat/outro.pdf", default);

            Assert.False(result.Success);
            Assert.Contains(ChatService.AttachmentNotFoundMessage, result.Errors);
            _storage.DidNotReceive().GeneratePreSignedURL(Arg.Any<string>());
        }

        [Fact]
        public async Task GetPressignedURL_chave_existente_devolve_url_assinada()
        {
            await _service.SaveMessage("u1", null, [File("a.pdf", "application/pdf", [1])], default);

            var result = await _service.GetPressignedURL("chat/a.pdf", default);

            Assert.True(result.Success);
            Assert.Equal("https://x/chat/a.pdf", result.Data!.URL);
        }

        [Fact]
        public async Task SaveStickerMessage_copia_para_chave_independente_e_salva_mensagem()
        {
            var sticker = new UserSticker
            {
                UserId = "u1",
                Name = "gato",
                ContentType = "image/webp",
                Size = 1234,
                StorageKey = "chat/sticker-original.webp"
            };
            _context.UserStickers.Add(sticker);
            await _context.SaveChangesAsync();

            _storage.CopyFileAsync("chat/sticker-original.webp", "gato.webp", "image/webp", Arg.Any<CancellationToken>())
                .Returns("chat/sticker-copia.webp");

            var result = await _service.SaveStickerMessage("u1", sticker.Id, null, default);

            Assert.True(result.Success);
            Assert.True(result.Data!.IsSticker);
            Assert.Null(result.Data.Text);
            var attachment = Assert.Single(result.Data.Attachments);
            Assert.Equal("chat/sticker-copia.webp", attachment.StorageKey);
            Assert.Equal("gato.webp", attachment.Name);
            Assert.Equal("image/webp", attachment.ContentType);
            Assert.Equal(1234, attachment.Size);
        }

        [Fact]
        public async Task SaveStickerMessage_rejeita_figurinha_de_outro_usuario()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", UserName = "bruno", DisplayName = "bruno" });
            var sticker = new UserSticker
            {
                UserId = "u2",
                Name = "gato",
                ContentType = "image/png",
                Size = 100,
                StorageKey = "chat/u2-sticker.png"
            };
            _context.UserStickers.Add(sticker);
            await _context.SaveChangesAsync();

            var result = await _service.SaveStickerMessage("u1", sticker.Id, null, default);

            Assert.False(result.Success);
            Assert.Equal(StickerService.NotFoundMessage, result.Errors[0]);
            await _storage.DidNotReceive().CopyFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SaveStickerMessage_quando_banco_falha_remove_copia_do_storage()
        {
            var sticker = new UserSticker
            {
                UserId = "u1",
                Name = "gato",
                ContentType = "image/png",
                Size = 100,
                StorageKey = "chat/sticker-original.png"
            };
            _context.UserStickers.Add(sticker);
            await _context.SaveChangesAsync();

            _storage.CopyFileAsync("chat/sticker-original.png", "gato.png", "image/png", Arg.Any<CancellationToken>())
                .Returns("chat/sticker-copia.png");

            var failingOptions = new DbContextOptionsBuilder<AppDBContext>()
                .UseSqlite(_connection)
                .AddInterceptors(new FailingSaveChangesInterceptor())
                .Options;
            using var failingContext = new AppDBContext(failingOptions);
            var service = new ChatService(failingContext, _storage, NullLogger<ChatService>.Instance);

            var result = await service.SaveStickerMessage("u1", sticker.Id, null, default);

            Assert.False(result.Success);
            await _storage.Received(1).DeleteFileAsync("chat/sticker-copia.png", CancellationToken.None);
        }

        [Fact]
        public async Task Membro_sai_da_sala_restrita_e_o_dono_nao_sai()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", DisplayName = "Bia" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;
            long open = (await conversations.CreateRoom("u1", new("Aberta", false, null), default))!.Value;

            Assert.False(await conversations.LeaveRoom(room, "u1", default));
            Assert.False(await conversations.LeaveRoom(open, "u2", default));
            Assert.False(await conversations.LeaveRoom(ConversationDTO.GeneralId, "u2", default));
            var member = (await conversations.List("u2", false, default)).Single(c => c.Id == room);
            Assert.True(member.CanLeave);
            Assert.False(member.CanManageRoom);

            Assert.True(await conversations.LeaveRoom(room, "u2", default));
            Assert.False(await conversations.CanAccess(room, "u2", default));
            Assert.True(await conversations.CanAccess(room, "u1", default));
            Assert.False(await conversations.LeaveRoom(room, "u2", default));
        }

        [Fact]
        public async Task Renomear_sala_exige_dono_ou_administrador_e_poupa_geral_e_diretas()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", DisplayName = "Bia" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", false, null), default))!.Value;
            long direct = (await conversations.StartDirect("u1", "u2", default))!.Value;

            Assert.False(await conversations.UpdateRoom(room, "u2", false, "Invadida", null, default));
            Assert.False(await conversations.UpdateRoom(room, "u1", false, "   ", null, default));
            Assert.False(await conversations.UpdateRoom(ConversationDTO.GeneralId, "u2", true, "Outra", null, default));
            Assert.False(await conversations.UpdateRoom(direct, "u1", true, "Outra", null, default));
            Assert.True(await conversations.UpdateRoom(room, "u1", false, "  Projeto  ", null, default));
            Assert.True(await conversations.UpdateRoom(room, "u2", true, "Projeto X", null, default));

            var names = (await conversations.List("u1", false, default)).ToDictionary(c => c.Id, c => c.Name);
            Assert.Equal("Projeto X", names[room]);
            Assert.Equal("Geral", names[ConversationDTO.GeneralId]);
        }

        [Fact]
        public async Task Descricao_da_sala_e_criada_editada_e_apagada_pelo_dono()
        {
            _context.Users.Add(new ApplicationUser { Id = "u2", DisplayName = "Bia" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", false, null, "  Avisos do time  "), default))!.Value;
            long blank = (await conversations.CreateRoom("u1", new("Outra", false, null, "   "), default))!.Value;
            Assert.Null(await conversations.CreateRoom("u1", new("Longa", false, null, new string('a', 301)), default));
            async Task<string?> DescriptionOf(long id) => (await conversations.List("u2", false, default)).Single(c => c.Id == id).Description;

            Assert.Equal("Avisos do time", await DescriptionOf(room));
            Assert.Null(await DescriptionOf(blank));

            Assert.False(await conversations.UpdateRoom(room, "u2", false, "Equipe", "Invadida", default));
            Assert.False(await conversations.UpdateRoom(room, "u1", false, "Equipe", new string('a', 301), default));
            Assert.True(await conversations.UpdateRoom(room, "u1", false, "Equipe", "Plantão\nsegunda a sexta", default));
            Assert.Equal("Plantão\nsegunda a sexta", await DescriptionOf(room));
            Assert.True(await conversations.UpdateRoom(room, "u1", false, "Equipe", "  ", default));
            Assert.Null(await DescriptionOf(room));
        }

        [Fact]
        public async Task Excluir_sala_apaga_mensagens_anexos_e_participantes()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;
            Assert.True((await _service.SaveMessage("u1", "Plano", [File("sala.txt", "text/plain", [65])], default, conversationId: room)).Success);
            Assert.True((await _service.SaveMessage("u1", "Na geral", [], default)).Success);

            Assert.False(await _service.DeleteConversation(room, "u2", false, default));
            Assert.False(await _service.DeleteConversation(room, "u3", true, default));
            Assert.False(await _service.DeleteConversation(ConversationDTO.GeneralId, "u1", true, default));
            Assert.True(await _service.DeleteConversation(room, "u1", false, default));

            _context.ChangeTracker.Clear();
            Assert.False(await _context.ChatConversations.AnyAsync(c => c.Id == room));
            Assert.False(await _context.ChatConversationMembers.AnyAsync(m => m.ConversationId == room));
            Assert.False(await _context.ChatMessages.AnyAsync(m => m.ConversationId == room));
            Assert.Single(await _context.ChatMessages.ToListAsync());
            await _storage.Received(1).DeleteFileAsync("chat/sala.txt", CancellationToken.None);
            Assert.DoesNotContain(await conversations.List("u2", false, default), c => c.Id == room);
        }

        [Fact]
        public async Task Transferir_posse_exige_participante_na_sala_restrita()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;

            Assert.False(await conversations.TransferRoom(room, "u2", false, "u2", default));
            Assert.False(await conversations.TransferRoom(room, "u1", false, "u3", default));
            Assert.False(await conversations.TransferRoom(room, "u1", false, "u1", default));
            Assert.True(await conversations.TransferRoom(room, "u1", false, "u2", default));

            var formerOwner = (await conversations.List("u1", false, default)).Single(c => c.Id == room);
            Assert.False(formerOwner.CanManageRoom);
            Assert.True(formerOwner.CanLeave);
            Assert.True((await conversations.List("u2", false, default)).Single(c => c.Id == room).CanManageMembers);
            Assert.True(await conversations.LeaveRoom(room, "u1", default));
            Assert.False(await conversations.LeaveRoom(room, "u2", default));
        }

        [Fact]
        public async Task Exclusao_da_conta_repassa_a_sala_para_quem_falou_por_ultimo()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" },
                new ApplicationUser { Id = "u4", DisplayName = "Davi", LockoutEnd = UserAdminService.BanEnd });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u2", "u3"]), default))!.Value;
            long empty = (await conversations.CreateRoom("u1", new("Sozinho", true, null), default))!.Value;
            Assert.True((await _service.SaveMessage("u2", "primeira", [], default, conversationId: room)).Success);
            Assert.True((await _service.SaveMessage("u3", "segunda", [], default, conversationId: room)).Success);
            await _context.ChatConversationMembers.AddAsync(new ChatConversationMember { ConversationId = room, UserId = "u4" });
            await _context.SaveChangesAsync();
            Assert.True((await _service.SaveMessage("u4", "terceira", [], default, conversationId: room)).Success);

            await conversations.HandOverRooms("u1", default);

            _context.ChangeTracker.Clear();
            Assert.Equal("u3", (await _context.ChatConversations.SingleAsync(c => c.Id == room)).OwnerId);
            Assert.Equal("u1", (await _context.ChatConversations.SingleAsync(c => c.Id == empty)).OwnerId);
        }

        [Fact]
        public async Task Bloqueio_impede_nova_conversa_direta_e_envio_nos_dois_sentidos()
        {
            _context.Users.AddRange(new ApplicationUser { Id = "u2", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", DisplayName = "Caio" });
            await _context.SaveChangesAsync();
            var conversations = new ConversationService(_context);
            long direct = (await conversations.StartDirect("u1", "u2", default))!.Value;
            long room = (await conversations.CreateRoom("u1", new("Equipe", true, ["u3"]), default))!.Value;

            Assert.False(await conversations.SetBlock(room, "u1", true, default));
            Assert.False(await conversations.SetBlock(direct, "u3", true, default));
            Assert.True(await conversations.SetBlock(direct, "u1", true, default));
            Assert.True(await conversations.SetBlock(direct, "u1", true, default));

            Assert.True(await conversations.IsBlocked(direct, "u1", default));
            Assert.True(await conversations.IsBlocked(direct, "u2", default));
            Assert.False(await conversations.IsBlocked(room, "u1", default));
            var mine = (await conversations.List("u1", false, default)).Single(c => c.Id == direct);
            var theirs = (await conversations.List("u2", false, default)).Single(c => c.Id == direct);
            Assert.True(mine.Blocked && mine.BlockedByMe);
            Assert.True(theirs.Blocked && !theirs.BlockedByMe);
            Assert.Equal(direct, await conversations.StartDirect("u2", "u1", default));

            _context.ChatConversations.Remove(await _context.ChatConversations.SingleAsync(c => c.Id == direct));
            await _context.SaveChangesAsync();
            Assert.Null(await conversations.StartDirect("u2", "u1", default));

            Assert.False(await conversations.SetBlock(direct, "u2", false, default));
            await _context.UserBlocks.ExecuteDeleteAsync();
            Assert.NotNull(await conversations.StartDirect("u2", "u1", default));
        }
    }
}
