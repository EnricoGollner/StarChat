using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SkiaSharp;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class AvatarServiceTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly AvatarService _service;

        public AvatarServiceTests()
        {
            _connection.Open();
            _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
            _context.Database.EnsureCreated();
            _context.Users.Add(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "ana" });
            _context.SaveChanges();

            _storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(_ => "chat/avatar/" + Guid.NewGuid());

            _service = new AvatarService(_context, _storage, NullLogger<AvatarService>.Instance);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private static IFormFile File(string name, string type, byte[] content) =>
            new FormFile(new MemoryStream(content), 0, content.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = type };

        private static byte[] CreateImage(int width, int height, SKEncodedImageFormat format)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(format, 90);
            return data.ToArray();
        }

        private string? StoredKey() => _context.Users.AsNoTracking().Single(u => u.Id == "u1").AvatarKey;

        [Fact]
        public async Task SetAsync_grava_jpeg_quadrado_e_referencia_no_usuario()
        {
            byte[]? uploaded = null;
            string? uploadedType = null;
            _storage.UploadFileAsync(Arg.Do<Stream>(s => uploaded = ((MemoryStream)s).ToArray()), Arg.Any<string>(),
                Arg.Do<string>(t => uploadedType = t), Arg.Any<CancellationToken>()).Returns("chat/avatar/novo");

            var result = await _service.SetAsync("u1", File("foto.png", "image/png", CreateImage(600, 300, SKEncodedImageFormat.Png)));

            Assert.True(result.Success);
            Assert.Equal("https://x/chat/avatar/novo", result.Data!.URL);
            Assert.Equal("chat/avatar/novo", StoredKey());
            Assert.Equal(AvatarService.ContentType, uploadedType);
            using SKCodec codec = SKCodec.Create(new MemoryStream(uploaded!));
            Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
            Assert.Equal(256, codec.Info.Width);
            Assert.Equal(256, codec.Info.Height);
        }

        [Fact]
        public async Task SetAsync_troca_a_foto_e_remove_a_anterior_do_storage()
        {
            await _service.SetAsync("u1", File("a.jpg", "image/jpeg", CreateImage(100, 100, SKEncodedImageFormat.Jpeg)));
            string first = StoredKey()!;

            await _service.SetAsync("u1", File("b.jpg", "image/jpeg", CreateImage(100, 100, SKEncodedImageFormat.Jpeg)));

            Assert.NotEqual(first, StoredKey());
            await _storage.Received(1).DeleteFileAsync(first, Arg.Any<CancellationToken>());
        }

        [Theory]
        [InlineData("foto.jfif", "image/jfif")]
        [InlineData("foto.jfif", "image/jpeg")]
        [InlineData("foto.jfif", "image/pjpeg")]
        public async Task SetAsync_aceita_jfif(string name, string type)
        {
            var result = await _service.SetAsync("u1", File(name, type, CreateImage(120, 80, SKEncodedImageFormat.Jpeg)));

            Assert.True(result.Success);
            Assert.NotNull(StoredKey());
        }

        [Theory]
        [InlineData("foto.gif", "image/gif")]
        [InlineData("foto.png", "image/jpeg")]
        public async Task SetAsync_recusa_formato_errado_e_mantem_a_foto_atual(string name, string type)
        {
            _context.Users.Single(u => u.Id == "u1").AvatarKey = "chat/avatar/atual";
            await _context.SaveChangesAsync();

            var result = await _service.SetAsync("u1", File(name, type, CreateImage(50, 50, SKEncodedImageFormat.Png)));

            Assert.False(result.Success);
            Assert.Equal("chat/avatar/atual", StoredKey());
            await _storage.DidNotReceiveWithAnyArgs().UploadFileAsync(default!, default!, default!, default);
        }

        [Fact]
        public async Task SetAsync_recusa_conteudo_corrompido()
        {
            var result = await _service.SetAsync("u1", File("foto.png", "image/png", [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]));

            Assert.False(result.Success);
            Assert.Null(StoredKey());
        }

        [Fact]
        public async Task SetAsync_falha_no_storage_nao_altera_o_usuario()
        {
            _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .ThrowsAsync(new IOException("storage fora"));

            var result = await _service.SetAsync("u1", File("a.png", "image/png", CreateImage(40, 40, SKEncodedImageFormat.Png)));

            Assert.False(result.Success);
            Assert.Null(StoredKey());
        }

        [Fact]
        public async Task RemoveAsync_limpa_a_referencia_e_apaga_o_arquivo()
        {
            _context.Users.Single(u => u.Id == "u1").AvatarKey = "chat/avatar/atual";
            await _context.SaveChangesAsync();

            var result = await _service.RemoveAsync("u1");

            Assert.True(result.Success);
            Assert.Null(StoredKey());
            await _storage.Received(1).DeleteFileAsync("chat/avatar/atual", Arg.Any<CancellationToken>());
            Assert.Null(await _service.GetURLAsync("u1"));
        }

        [Fact]
        public async Task RemoveAsync_usuario_inexistente_falha()
        {
            var result = await _service.RemoveAsync("nao-existe");

            Assert.False(result.Success);
            Assert.Equal(AvatarService.UserNotFoundMessage, result.Errors[0]);
        }
    }
}
