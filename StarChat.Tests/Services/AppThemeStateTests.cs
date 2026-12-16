using Microsoft.JSInterop;
using StarChat.Blazor.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Tests.Services;

public class AppThemeStateTests
{
    /// <summary>Navegador falso: guarda o localStorage em memória e registra as chamadas.</summary>
    private sealed class FakeThemeJs : IJSRuntime
    {
        public string? Accent;
        public string? Mode;
        public bool SystemIsLight;
        public bool? AppliedLight;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            object? result = null;
            switch (identifier)
            {
                case "starChatTheme.get": result = Accent; break;
                case "starChatTheme.getMode": result = Mode; break;
                case "starChatTheme.systemIsLight": result = SystemIsLight; break;
                case "starChatTheme.set": Accent = (string?)args![0]; break;
                case "starChatTheme.setMode": Mode = (string?)args![0] == "dark" ? null : (string?)args![0]; break;
                case "starChatTheme.applyTheme": AppliedLight = (bool)args![0]!; break;
            }
            return ValueTask.FromResult((TValue)result!);
        }
    }

    private sealed class FakeStore : IAppearanceStore
    {
        public AppAppearanceDTO? Saved;
        public List<AppAppearanceDTO> Writes = [];
        public bool Fail;

        public Task<AppAppearanceDTO?> GetAppearanceAsync() => Task.FromResult(Saved);

        public Task<Result> SaveAppearanceAsync(AppAppearanceDTO appearance)
        {
            Writes.Add(appearance);
            return Task.FromResult(Fail ? Result.Fail("Não foi possível salvar a aparência na sua conta.") : Result.Ok());
        }
    }

    private readonly FakeThemeJs _js = new();
    private readonly FakeStore _store = new();
    private readonly AppThemeState _state;

    public AppThemeStateTests() => _state = new AppThemeState(_js, _store);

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

    [Theory]
    [InlineData("light.d.", true)]
    [InlineData("system.l.aabbcc", true)]
    [InlineData("system.d.aabbcc", false)]
    [InlineData("dark.l.", false)]
    [InlineData("light.d.zzzzzz", false)]
    [InlineData("light", false)]
    [InlineData(null, false)]
    public void CookieIsLight_ResolvesSystemAndRejectsInvalid(string? cookie, bool expected) =>
        Assert.Equal(expected, AppThemeState.CookieIsLight(cookie));

    [Fact]
    public void InitializeFromCookie_SetsModeAndAccentBeforeRender()
    {
        _state.InitializeFromCookie("system.l.AABBCC");

        Assert.Equal(AppThemeMode.System, _state.Mode);
        Assert.Equal("#aabbcc", _state.Accent);
        Assert.True(_state.IsLight);
    }

    [Fact]
    public void InitializeFromCookie_IgnoresInvalidValue()
    {
        _state.InitializeFromCookie("light.x.");

        Assert.Equal(AppThemeMode.Dark, _state.Mode);
        Assert.Null(_state.Accent);
    }

    [Fact]
    public async Task LoadFromAccountAsync_UsesAccountOverBrowserCopy()
    {
        _js.Mode = "dark";
        await _state.LoadAsync();
        _store.Saved = new AppAppearanceDTO { Theme = AppThemeMode.Light, Accent = "#AABBCC" };

        await _state.LoadFromAccountAsync();

        Assert.Equal(AppThemeMode.Light, _state.Mode);
        Assert.Equal("#aabbcc", _state.Accent);
        Assert.True(_js.AppliedLight);
        Assert.Equal("light", _js.Mode);
        Assert.Equal("#aabbcc", _js.Accent);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task LoadAsync_AfterAccount_DoesNotOverrideWithBrowserCopy()
    {
        _store.Saved = new AppAppearanceDTO { Theme = AppThemeMode.Light };
        await _state.LoadFromAccountAsync();
        _js.Mode = null;

        await _state.LoadAsync();

        Assert.Equal(AppThemeMode.Light, _state.Mode);
        Assert.True(_js.AppliedLight);
    }

    [Fact]
    public async Task LoadFromAccountAsync_EmptyAccount_SavesBrowserChoice()
    {
        _js.Mode = "system";
        _js.Accent = "#112233";
        await _state.LoadAsync();
        _store.Saved = new AppAppearanceDTO();

        await _state.LoadFromAccountAsync();

        AppAppearanceDTO write = Assert.Single(_store.Writes);
        Assert.Equal(AppThemeMode.System, write.Theme);
        Assert.Equal("#112233", write.Accent);
    }

    [Fact]
    public async Task LoadFromAccountAsync_EmptyAccountAndDefaults_SavesNothing()
    {
        _store.Saved = new AppAppearanceDTO();

        await _state.LoadFromAccountAsync();

        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task LoadFromAccountAsync_NoAnswer_KeepsBrowserCopy()
    {
        _js.Mode = "light";
        await _state.LoadAsync();

        await _state.LoadFromAccountAsync();

        Assert.Equal(AppThemeMode.Light, _state.Mode);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task SetModeAsync_SavesToAccountAndBrowser()
    {
        await _state.SetAccentAsync("#AA0000");

        Result result = await _state.SetModeAsync(AppThemeMode.Light);

        Assert.True(result.Success);
        Assert.Equal("light", _js.Mode);
        AppAppearanceDTO last = _store.Writes[^1];
        Assert.Equal(AppThemeMode.Light, last.Theme);
        Assert.Equal("#aa0000", last.Accent);
    }

    [Fact]
    public async Task SetAccentAsync_SameValue_DoesNotSave()
    {
        Result result = await _state.SetAccentAsync(null);

        Assert.True(result.Success);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task SetModeAsync_AccountFails_KeepsChoiceInBrowserAndReportsFailure()
    {
        _store.Fail = true;

        Result result = await _state.SetModeAsync(AppThemeMode.Light);

        Assert.False(result.Success);
        Assert.Equal(AppThemeMode.Light, _state.Mode);
        Assert.Equal("light", _js.Mode);
    }
}
