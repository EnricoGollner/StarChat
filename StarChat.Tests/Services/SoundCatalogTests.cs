using StarChat.Blazor.Data.Entity;
using StarChat.Core.Sounds;

namespace StarChat.Tests.Services;

public class SoundCatalogTests
{
    [Fact]
    public void Ids_AreUniqueAndFitTheColumn()
    {
        Assert.Equal(SoundCatalog.All.Count, SoundCatalog.All.Select(s => s.Id).Distinct().Count());
        foreach (ChatSound sound in SoundCatalog.All)
        {
            Assert.Equal(sound, SoundCatalog.FromId(sound.Id));
            Assert.InRange(sound.Id.Length, 1, SoundCatalog.MaxIdLength);
        }
    }

    [Fact]
    public void Message_PlaysOnlyBySoundKey()
    {
        ChatSound bell = SoundCatalog.FromId("sino")!;

        Assert.Null(new ChatMessage { Text = bell.MessageText, DisplayName = "ana" }.Sound);
        Assert.Equal(bell, new ChatMessage { Text = bell.MessageText, SoundKey = "sino", DisplayName = "ana" }.Sound);
        Assert.Null(new ChatMessage { SoundKey = "trombeta", DisplayName = "ana" }.Sound);
    }
}
