using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services;

public sealed class ProfileCardServiceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDBContext _context;
    private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
    private readonly ProfileCardService _service;

    public ProfileCardServiceTests()
    {
        _connection.Open();
        _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _context.Users.Add(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "ana" });
        _context.SaveChanges();

        _storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
        _storage.UploadFileAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => "chat/banner/" + Guid.NewGuid());

        _service = new ProfileCardService(_context, _storage, new AvatarService(_context, _storage, NullLogger<AvatarService>.Instance), NullLogger<ProfileCardService>.Instance);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static byte[] CreateImage(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.CornflowerBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private static IFormFile File(byte[] content) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "file", "capa.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };

    private string? StoredBannerKey() => _context.Users.AsNoTracking().Single(u => u.Id == "u1").BannerKey;

    [Fact]
    public void CropCover_gera_jpeg_3_para_1_sem_ampliar()
    {
        using MemoryStream wide = Compressor.CropCover(CreateImage(1800, 1800), 900, 300);
        using SKBitmap fromBig = SKBitmap.Decode(wide);
        Assert.Equal((900, 300), (fromBig.Width, fromBig.Height));

        using MemoryStream small = Compressor.CropCover(CreateImage(300, 300), 900, 300);
        using SKBitmap fromSmall = SKBitmap.Decode(small);
        Assert.Equal((300, 100), (fromSmall.Width, fromSmall.Height));
    }

    [Fact]
    public async Task SetBannerAsync_grava_a_capa_e_troca_apaga_a_anterior()
    {
        var first = await _service.SetBannerAsync("u1", File(CreateImage(1200, 600)));
        Assert.True(first.Success);
        string firstKey = StoredBannerKey()!;

        var second = await _service.SetBannerAsync("u1", File(CreateImage(1200, 600)));
        Assert.True(second.Success);

        Assert.NotEqual(firstKey, StoredBannerKey());
        await _storage.Received(1).DeleteFileAsync(firstKey, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetBannerAsync_recusa_arquivo_que_nao_e_imagem()
    {
        var result = await _service.SetBannerAsync("u1", File([1, 2, 3, 4]));

        Assert.False(result.Success);
        Assert.Null(StoredBannerKey());
    }

    [Fact]
    public async Task RemoveBannerAsync_limpa_a_chave_e_apaga_o_arquivo()
    {
        await _service.SetBannerAsync("u1", File(CreateImage(900, 300)));
        string key = StoredBannerKey()!;

        Assert.True((await _service.RemoveBannerAsync("u1")).Success);

        Assert.Null(StoredBannerKey());
        await _storage.Received(1).DeleteFileAsync(key, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("#a1B2c3", true)]
    [InlineData(null, true)]
    [InlineData("red", false)]
    [InlineData("#12345", false)]
    [InlineData("#GGGGGG", false)]
    public async Task SetAccentColorAsync_valida_o_formato(string? color, bool valid)
    {
        var result = await _service.SetAccentColorAsync("u1", color);

        Assert.Equal(valid, result.Success);
        if (valid)
            Assert.Equal(color?.ToUpperInvariant(), _context.Users.AsNoTracking().Single().AccentColor);
    }

    [Fact]
    public async Task GetAsync_devolve_capa_e_cor_ou_null_para_usuario_inexistente()
    {
        await _service.SetBannerAsync("u1", File(CreateImage(900, 300)));
        await _service.SetAccentColorAsync("u1", "#FF8800");

        var card = await _service.GetAsync("u1");
        Assert.NotNull(card!.Banner);
        Assert.Equal("#FF8800", card.AccentColor);
        Assert.Null(await _service.GetAsync("nao-existe"));
    }
}
