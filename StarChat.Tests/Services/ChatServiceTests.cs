using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Entities;
using StarChat.Data;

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
        public async Task MessageExists_diferencia_existente_de_inexistente()
        {
            Seed(1);
            long id = _context.ChatMessages.AsNoTracking().Single().Id;

            Assert.True(await _service.MessageExists(id, default));
            Assert.False(await _service.MessageExists(id + 99, default));
        }

        [Fact]
        public async Task SaveMessage_somente_texto_persiste_e_retorna_dto()
        {
            var result = await _service.SaveMessage("u1", "olá", [], default);

            Assert.True(result.Success);
            Assert.Equal("olá", result.Data!.Text);
            Assert.Equal("ana", result.Data.DisplayName);
            Assert.Equal(1, await _context.ChatMessages.CountAsync());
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

        [Fact]
        public async Task SaveMessage_com_falha_no_upload_faz_rollback_e_apaga_arquivos_enviados()
        {
            _storage.UploadFileAsync(Arg.Any<Stream>(), "b.pdf", Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns<string>(_ => throw new InvalidOperationException("storage fora"));

            var result = await _service.SaveMessage("u1", "x",
                [File("a.pdf", "application/pdf", [1]), File("b.pdf", "application/pdf", [2])], default);

            Assert.False(result.Success);
            Assert.Contains("Não foi possível salvar a mensagem.", result.Errors);
            Assert.DoesNotContain("storage fora", result.Errors);
            await _storage.Received(1).DeleteFileAsync("chat/a.pdf", Arg.Any<CancellationToken>());
            _context.ChangeTracker.Clear();
            Assert.Equal(0, await _context.ChatMessages.CountAsync());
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
    }
}
