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
using StarChat.Core;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class StickerServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly StickerService _service;

        public StickerServiceTests()
        {
            _connection.Open();
            var options = new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options;
            _context = new AppDBContext(options);
            _context.Database.EnsureCreated();

            _context.Users.AddRange(
                new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "ana" },
                new ApplicationUser { Id = "u2", UserName = "bruno", DisplayName = "bruno" });
            _context.SaveChanges();

            _storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => "chat/sticker/" + Guid.NewGuid() + "_" + call.ArgAt<string>(1));

            _service = new StickerService(_context, _storage, NullLogger<StickerService>.Instance);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private static IFormFile File(string name, string type, byte[] content) =>
            new FormFile(new MemoryStream(content), 0, content.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = type };

        private static byte[] CreatePng(int width, int height)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        private sealed class FailingSaveChangesInterceptor : SaveChangesInterceptor
        {
            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
                throw new InvalidOperationException("banco fora");
        }

        [Fact]
        public async Task ImportAsync_valida_salva_no_storage_e_persiste_para_o_usuario()
        {
            byte[] png = CreatePng(64, 64);

            var result = await _service.ImportAsync("u1", File("gato.png", "image/png", png), "Gato Feliz", default);

            Assert.True(result.Success);
            Assert.Equal("Gato Feliz", result.Data!.Name);
            Assert.Equal("image/png", result.Data.ContentType);
            Assert.Equal(png.Length, result.Data.Size);
            Assert.False(result.Data.Favorite);
            Assert.StartsWith("https://x/chat/sticker/", result.Data.PresignedURL.URL);
            Assert.Single(_context.UserStickers.Where(s => s.UserId == "u1"));
        }

        [Fact]
        public async Task ImportAsync_rejeita_arquivo_invalido_sem_tocar_no_storage()
        {
            var result = await _service.ImportAsync("u1", File("falso.png", "image/png", [1, 2, 3, 4]), "Falso", default);

            Assert.False(result.Success);
            await _storage.DidNotReceive().UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
            Assert.Empty(_context.UserStickers);
        }

        [Fact]
        public async Task ImportAsync_quando_banco_falha_remove_arquivo_do_storage()
        {
            var failingOptions = new DbContextOptionsBuilder<AppDBContext>()
                .UseSqlite(_connection)
                .AddInterceptors(new FailingSaveChangesInterceptor())
                .Options;
            using var failingContext = new AppDBContext(failingOptions);
            var service = new StickerService(failingContext, _storage, NullLogger<StickerService>.Instance);

            var result = await service.ImportAsync("u1", File("gato.png", "image/png", CreatePng(32, 32)), "Gato", default);

            Assert.False(result.Success);
            await _storage.Received(1).DeleteFileAsync(Arg.Is<string>(k => k.StartsWith("chat/sticker/")), CancellationToken.None);
        }

        [Fact]
        public async Task ImportAsync_rejeita_quando_limite_da_colecao_e_atingido()
        {
            for (int i = 0; i < AttachmentRules.MaxUserStickers; i++)
            {
                _context.UserStickers.Add(new UserSticker
                {
                    UserId = "u1",
                    Name = $"s{i}",
                    ContentType = "image/png",
                    Size = 10,
                    StorageKey = $"chat/s{i}.png",
                    CreatedAt = DateTime.UtcNow
                });
            }
            await _context.SaveChangesAsync();

            var result = await _service.ImportAsync("u1", File("extra.png", "image/png", CreatePng(32, 32)), "Extra", default);

            Assert.False(result.Success);
            await _storage.DidNotReceive().UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task ListAsync_retorna_apenas_figurinhas_do_usuario_mais_recentes_primeiro()
        {
            DateTime now = DateTime.UtcNow;
            _context.UserStickers.AddRange(
                new UserSticker { UserId = "u1", Name = "antiga", ContentType = "image/png", Size = 10, StorageKey = "chat/1.png", CreatedAt = now.AddMinutes(-5) },
                new UserSticker { UserId = "u1", Name = "recente", ContentType = "image/png", Size = 10, StorageKey = "chat/2.png", CreatedAt = now },
                new UserSticker { UserId = "u2", Name = "outro", ContentType = "image/png", Size = 10, StorageKey = "chat/3.png", CreatedAt = now.AddMinutes(1) });
            await _context.SaveChangesAsync();

            var list = await _service.ListAsync("u1", default);

            Assert.Equal(["recente", "antiga"], list.Select(s => s.Name));
        }

        [Fact]
        public async Task SetFavoriteAsync_atualiza_apenas_figurinha_do_proprio_usuario()
        {
            var sticker = new UserSticker { UserId = "u1", Name = "estrela", ContentType = "image/png", Size = 10, StorageKey = "chat/1.png" };
            _context.UserStickers.Add(sticker);
            await _context.SaveChangesAsync();

            var denied = await _service.SetFavoriteAsync("u2", sticker.Id, true, default);
            Assert.False(denied.Success);
            Assert.Equal(StickerService.NotFoundMessage, denied.Errors[0]);

            var ok = await _service.SetFavoriteAsync("u1", sticker.Id, true, default);
            Assert.True(ok.Success);
            Assert.True(ok.Data!.Favorite);
        }

        [Fact]
        public async Task DeleteAsync_remove_do_banco_e_do_storage_apenas_para_o_dono()
        {
            var sticker = new UserSticker { UserId = "u1", Name = "estrela", ContentType = "image/png", Size = 10, StorageKey = "chat/estrela.png" };
            _context.UserStickers.Add(sticker);
            await _context.SaveChangesAsync();

            var denied = await _service.DeleteAsync("u2", sticker.Id, default);
            Assert.False(denied.Success);
            await _storage.DidNotReceive().DeleteFileAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());

            var ok = await _service.DeleteAsync("u1", sticker.Id, default);
            Assert.True(ok.Success);
            Assert.Empty(_context.UserStickers);
            await _storage.Received(1).DeleteFileAsync("chat/estrela.png", CancellationToken.None);
        }
    }
}
