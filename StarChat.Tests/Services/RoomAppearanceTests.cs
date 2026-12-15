using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Tests.Services;

public class RoomAppearanceTests
{
    [Theory]
    [InlineData("star", "star")]
    [InlineData("hack", null)]
    [InlineData(null, null)]
    public void NormalizeIcon_AceitaSomenteChavesDaLista(string? input, string? expected) =>
        Assert.Equal(expected, RoomAppearance.NormalizeIcon(input));

    [Theory]
    [InlineData("#AABBCC", "#aabbcc")]
    [InlineData("red", null)]
    [InlineData("#12345", null)]
    [InlineData("#12345g", null)]
    [InlineData(null, null)]
    public void NormalizeColor_AceitaSomenteHexadecimal(string? input, string? expected) =>
        Assert.Equal(expected, RoomAppearance.NormalizeColor(input));
}
