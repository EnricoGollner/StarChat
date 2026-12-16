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
using StarChat.Core.Data.DTOs.Authentication;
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

    [Fact]
    public async Task GetAppearanceAsync_comeca_vazia_e_null_para_usuario_inexistente()
    {
        var appearance = await _service.GetAppearanceAsync("u1");

        Assert.Null(appearance!.Theme);
        Assert.Null(appearance.Accent);
        Assert.Null(await _service.GetAppearanceAsync("nao-existe"));
    }

    [Fact]
    public async Task SetAppearanceAsync_grava_tema_e_cor_sem_mexer_na_cor_do_cartao()
    {
        await _service.SetAccentColorAsync("u1", "#FF8800");

        var result = await _service.SetAppearanceAsync("u1", new AppAppearanceDTO { Theme = AppThemeMode.Light, Accent = "#a1b2c3" });

        Assert.True(result.Success);
        var appearance = await _service.GetAppearanceAsync("u1");
        Assert.Equal(AppThemeMode.Light, appearance!.Theme);
        Assert.Equal("#A1B2C3", appearance.Accent);
        Assert.Equal("#FF8800", (await _service.GetAsync("u1"))!.AccentColor);
    }

    [Fact]
    public async Task SetAppearanceAsync_cor_null_volta_a_padrao()
    {
        await _service.SetAppearanceAsync("u1", new AppAppearanceDTO { Theme = AppThemeMode.System, Accent = "#A1B2C3" });

        await _service.SetAppearanceAsync("u1", new AppAppearanceDTO { Theme = AppThemeMode.System });

        Assert.Null((await _service.GetAppearanceAsync("u1"))!.Accent);
    }

    [Theory]
    [InlineData((AppThemeMode)7, null)]
    [InlineData(AppThemeMode.Dark, "red")]
    public async Task SetAppearanceAsync_recusa_tema_ou_cor_invalidos(AppThemeMode theme, string? accent)
    {
        var result = await _service.SetAppearanceAsync("u1", new AppAppearanceDTO { Theme = theme, Accent = accent });

        Assert.False(result.Success);
        Assert.Null(_context.Users.AsNoTracking().Single().AppTheme);
    }

    [Fact]
    public async Task SetAppearanceAsync_usuario_inexistente_falha()
    {
        var result = await _service.SetAppearanceAsync("nao-existe", new AppAppearanceDTO { Theme = AppThemeMode.Light });

        Assert.False(result.Success);
    }
}
