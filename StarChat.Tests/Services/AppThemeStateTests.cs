using StarChat.Blazor.Services;

namespace StarChat.Tests.Services;

public class AppThemeStateTests
{
    [Theory]
    [InlineData("light", AppThemeMode.Light)]
    [InlineData("system", AppThemeMode.System)]
    [InlineData("dark", AppThemeMode.Dark)]
    [InlineData(null, AppThemeMode.Dark)]
    [InlineData("roxo", AppThemeMode.Dark)]
    public void ParseMode_FallsBackToDark(string? stored, AppThemeMode expected) =>
        Assert.Equal(expected, AppThemeState.ParseMode(stored));

    [Theory]
    [InlineData(AppThemeMode.Dark)]
    [InlineData(AppThemeMode.Light)]
    [InlineData(AppThemeMode.System)]
    public void ModeName_RoundTrips(AppThemeMode mode) =>
        Assert.Equal(mode, AppThemeState.ParseMode(AppThemeState.ModeName(mode)));

    [Theory]
    [InlineData("#AABBCC", "#aabbcc")]
    [InlineData("#abc", null)]
    [InlineData("red", null)]
    [InlineData(null, null)]
    public void ValidColor_AcceptsOnlyRrggbb(string? color, string? expected) =>
        Assert.Equal(expected, AppThemeState.ValidColor(color));
}
