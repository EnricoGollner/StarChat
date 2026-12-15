using StarChat.Core.Sounds;

namespace StarChat.Tests.Services;

public class SoundCatalogTests
{
    [Fact]
    public void Ids_AreUniqueAndMessageTextsRoundTrip()
    {
        Assert.Equal(SoundCatalog.All.Count, SoundCatalog.All.Select(s => s.Id).Distinct().Count());
        foreach (ChatSound sound in SoundCatalog.All)
            Assert.Equal(sound, SoundCatalog.FromMessageText(sound.MessageText));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("oi")]
    [InlineData("🔔 Sino e mais texto")]
    public void FromMessageText_ReturnsNullForRegularText(string? text) => Assert.Null(SoundCatalog.FromMessageText(text));

    [Fact]
    public void FromMessageText_IgnoresSurroundingWhitespace() =>
        Assert.Equal("sino", SoundCatalog.FromMessageText("  " + SoundCatalog.FromId("sino")!.MessageText + "\n")?.Id);
}
