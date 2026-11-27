using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Emojis;
using StarChat.Blazor.Data.Entity;
using StarChat.Blazor.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;
using System.Globalization;
using System.Text.Json;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class ChatMediaPicker
    {
        [Inject] private IJSRuntime JS { get; set; } = null!;
        [Inject] private NavigationManager Navigation { get; set; } = null!;
        [Inject] private ISnackbar Snackbar { get; set; } = null!;
        [Inject] private ChatService ChatService { get; set; } = null!;

        [Parameter, EditorRequired] public string Owner { get; set; } = string.Empty;
        [Parameter, EditorRequired] public string ComposerId { get; set; } = string.Empty;
        [Parameter, EditorRequired] public int MaxMessageLength { get; set; }
        [Parameter] public bool Disabled { get; set; }
        [Parameter] public EventCallback<long> OnSendSticker { get; set; }
        [Parameter] public EventCallback<string> OnSendGif { get; set; }

        private const int EmojiPageSize = 120;
        private const int RecentLimit = 24;
        private static readonly TimeSpan StickerUrlRenewalMargin = TimeSpan.FromMinutes(1);
        private static readonly CompareInfo SearchComparison = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
        private const CompareOptions SearchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        private sealed record PreparedStickerEntry(int Index, string FileName, string Name, string ContentType, string? Error);

        private IJSObjectReference? _module;
        private ElementReference _fileInput;
        private ElementReference _trigger;
        private ElementReference _emojiTab;
        private ElementReference _stickerTab;
        private ElementReference _gifTab;
        private List<GifDTO> _gifs = [];
        private CancellationTokenSource? _gifSearch;
        private int? _gifNextOffset;
        private bool _showGifs;
        private bool _gifsLoading;
        private bool _gifsLoaded;
        private string? _gifError;
        private string _gifQuery = string.Empty;
        private List<UserStickerDTO> _stickers = [];
        private bool _stickersLoaded;
        private string? _stickerError;
        private List<string> _recent = [];
        private bool _recentLoaded;
        private bool _open;
        private bool _showStickers;
        private bool _favoritesOnly;
        private bool _busy;
        private bool _focusTab;
        private int _groupIndex;
        private int _emojiLimit = EmojiPageSize;
        private int _emojiPageKey;
        private string _query = string.Empty;
        private bool ActionsDisabled => Disabled || _busy;

        private static string Aria(bool value) => value ? "true" : "false";

        private async Task<IJSObjectReference> GetModuleAsync() =>
            _module ??= await JS.InvokeAsync<IJSObjectReference>("import",
                new Uri(new Uri(Navigation.BaseUri), "js/chatMediaPicker.js").AbsoluteUri);

        private async Task ToggleAsync()
        {
            if (_open)
            {
                await CloseAsync();
                return;
            }

            _open = true;
            _focusTab = true;
            if (_showGifs)
            {
                await ShowGifsAsync();
            }
            else if (_showStickers)
            {
                await ShowStickersAsync();
            }
            else if (!_recentLoaded)
            {
                try
                {
                    var module = await GetModuleAsync();
                    string[] recent = await module.InvokeAsync<string[]>("loadRecentEmojis", Owner);
                    _recent = _recent.Concat(recent).Where(EmojiCatalog.BySymbol.ContainsKey).Distinct().Take(RecentLimit).ToList();
                    _recentLoaded = true;
                }
                catch (JSException)
                {
                    // O catálogo continua disponível quando o armazenamento local falha.
                }
            }
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (_open && _focusTab)
            {
                _focusTab = false;
                await (_showGifs ? _gifTab : _showStickers ? _stickerTab : _emojiTab).FocusAsync(preventScroll: true);
            }
        }

        private async Task CloseAsync()
        {
            _open = false;
            await _trigger.FocusAsync(preventScroll: true);
        }

        private Task HandleKeyDown(KeyboardEventArgs args) =>
            args.Key == "Escape" && _open ? CloseAsync() : Task.CompletedTask;

        private void ShowEmojis()
        {
            _showStickers = false;
            _showGifs = false;
        }

        private async Task ShowStickersAsync()
        {
            _showStickers = true;
            _showGifs = false;
            if (!_stickersLoaded || _stickerError != null || HasExpiringStickerUrls())
                await LoadStickersAsync();
        }

        private bool HasExpiringStickerUrls()
        {
            DateTime threshold = DateTime.UtcNow.Add(StickerUrlRenewalMargin);
            return _stickers.Any(sticker => sticker.PresignedURL.ExpirationDate < threshold);
        }

        private async Task LoadStickersAsync()
        {
            if (_busy) return;

            _busy = true;
            _stickerError = null;
            try
            {
                var result = await ChatService.GetStickersAsync();
                if (!result.Success)
                {
                    _stickerError = result.Errors[0];
                    return;
                }

                _stickers = result.Data!;
                _stickersLoaded = true;
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException)
            {
                _stickerError = "Não foi possível carregar a coleção de figurinhas.";
            }
            finally
            {
                _busy = false;
            }
        }

        private async Task ShowGifsAsync()
        {
            _showGifs = true;
            _showStickers = false;
            if (!_gifsLoaded) await LoadGifsAsync(reset: true);
        }

        private async Task OnGifQueryChanged()
        {
            // Espera o usuário parar de digitar antes de consultar o catálogo.
            _gifSearch?.Cancel();
            _gifSearch = new CancellationTokenSource();
            CancellationToken token = _gifSearch.Token;

            try
            {
                await Task.Delay(400, token);
            }
            catch (TaskCanceledException)
            {
                return;
            }

            await LoadGifsAsync(reset: true);
        }

        private async Task LoadGifsAsync(bool reset)
        {
            if (_gifsLoading) return;

            _gifsLoading = true;
            _gifError = null;
            string query = _gifQuery;
            try
            {
                var result = await ChatService.SearchGifsAsync(query, reset ? 0 : _gifNextOffset ?? 0);

                // A busca mudou enquanto esta resposta vinha: ela já não vale.
                if (query != _gifQuery) return;

                if (!result.Success)
                {
                    _gifError = result.Errors[0];
                    if (reset) _gifs = [];
                    return;
                }

                _gifs = reset ? [.. result.Data!.Items] : [.. _gifs, .. result.Data!.Items.Where(item => _gifs.All(existing => existing.Id != item.Id))];
                _gifNextOffset = result.Data.NextOffset;
                _gifsLoaded = true;
            }
            catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException)
            {
                _gifError = "Não foi possível carregar os GIFs.";
            }
            finally
            {
                _gifsLoading = false;
            }

            // Se o texto mudou durante a consulta, refaz a busca com o valor atual.
            if (query != _gifQuery) await LoadGifsAsync(reset: true);
        }

        private async Task SendGifAsync(GifDTO gif)
        {
            if (Disabled || _gifsLoading) return;

            await OnSendGif.InvokeAsync(gif.Id);
            await CloseAsync();
        }
        private IEnumerable<EmojiEntry> FindEmojis()
        {
            string query = _query.Trim();
            if (query.Length == 0)
            {
                return _groupIndex < 0
                    ? _recent.Select(symbol => EmojiCatalog.BySymbol[symbol])
                    : EmojiCatalog.Groups[_groupIndex].Emojis;
            }

            string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return EmojiCatalog.Groups.SelectMany(group => group.Emojis)
                .Where(emoji => emoji.Symbol.Contains(query, StringComparison.Ordinal) ||
                    words.All(word => SearchComparison.IndexOf(emoji.Name, word, SearchOptions) >= 0 ||
                        SearchComparison.IndexOf(emoji.Keywords, word, SearchOptions) >= 0));
        }

        private void ResetEmojiPage()
        {
            _emojiLimit = EmojiPageSize;
            _emojiPageKey++;
        }

        private void ShowMoreEmojis() => _emojiLimit += EmojiPageSize;

        private async Task InsertEmojiAsync(string symbol)
        {
            if (Disabled) return;

            try
            {
                var module = await GetModuleAsync();
                if (!await module.InvokeAsync<bool>("insertEmoji", ComposerId, symbol, MaxMessageLength))
                {
                    Snackbar.Add($"O limite da mensagem é de {MaxMessageLength} caracteres.", Severity.Warning);
                    return;
                }

                _recent.Remove(symbol);
                _recent.Insert(0, symbol);
                if (_recent.Count > RecentLimit)
                    _recent.RemoveAt(RecentLimit);
                await module.InvokeVoidAsync("saveRecentEmojis", Owner, _recent);
            }
            catch (JSException)
            {
                Snackbar.Add("Não foi possível inserir o emoji.", Severity.Error);
            }
        }

        private async Task ImportAsync()
        {
            if (ActionsDisabled) return;

            _busy = true;
            IJSObjectReference? batch = null;
            try
            {
                var module = await GetModuleAsync();
                batch = await module.InvokeAsync<IJSObjectReference>("prepareStickerBatch", _fileInput, new
                {
                    maxSourceSize = AttachmentRules.MaxFileSizeBytes,
                    maxSize = AttachmentRules.MaxStickerSizeBytes,
                    maxDimension = AttachmentRules.MaxStickerDimension
                });

                PreparedStickerEntry[] entries = await batch.InvokeAsync<PreparedStickerEntry[]>("entries");
                var errors = new List<string>();
                int imported = 0;

                foreach (PreparedStickerEntry entry in entries)
                {
                    if (!string.IsNullOrEmpty(entry.Error))
                    {
                        if (errors.Count < 3) errors.Add($"{entry.FileName}: {entry.Error}");
                        continue;
                    }

                    await using var reference = await batch.InvokeAsync<IJSStreamReference>("open", entry.Index);
                    await using var stream = await reference.OpenReadStreamAsync(AttachmentRules.MaxStickerSizeBytes);
                    using var buffer = new MemoryStream();
                    await stream.CopyToAsync(buffer);

                    var result = await ChatService.ImportStickerAsync(entry.Name, entry.ContentType, buffer.ToArray());
                    if (!result.Success)
                    {
                        if (errors.Count < 3) errors.Add($"{entry.FileName}: {result.Errors[0]}");
                        continue;
                    }

                    _stickers.Insert(0, result.Data!);
                    _stickersLoaded = true;
                    _stickerError = null;
                    imported++;
                }

                if (imported > 0)
                    _favoritesOnly = false;

                int failed = entries.Length - imported;
                if (failed > 0)
                    Snackbar.Add($"Falha ao importar {failed} arquivo(s). {string.Join(" ", errors)}", Severity.Warning);
            }
            catch (Exception exception) when (exception is JSException or IOException or JsonException or HttpRequestException)
            {
                Snackbar.Add("Não foi possível importar as figurinhas.", Severity.Error);
            }
            finally
            {
                if (batch != null)
                {
                    try
                    {
                        await batch.InvokeVoidAsync("release");
                        await batch.DisposeAsync();
                    }
                    catch (JSDisconnectedException)
                    {
                        // A página já foi fechada.
                    }
                }
                _busy = false;
            }
        }

        private async Task UpdateStickerAsync(UserStickerDTO sticker, bool remove)
        {
            if (ActionsDisabled) return;

            _busy = true;
            try
            {
                if (remove)
                {
                    var result = await ChatService.DeleteStickerAsync(sticker.Id);
                    if (!result.Success)
                    {
                        Snackbar.Add(result.Errors[0], Severity.Error);
                        return;
                    }
                    _stickers.RemoveAll(s => s.Id == sticker.Id);
                }
                else
                {
                    var result = await ChatService.SetStickerFavoriteAsync(sticker.Id, !sticker.Favorite);
                    if (!result.Success)
                    {
                        Snackbar.Add(result.Errors[0], Severity.Error);
                        return;
                    }
                    int index = _stickers.FindIndex(s => s.Id == sticker.Id);
                    if (index >= 0)
                        _stickers[index] = result.Data!;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException)
            {
                Snackbar.Add("Não foi possível atualizar a coleção.", Severity.Error);
            }
            finally
            {
                _busy = false;
            }
        }

        private async Task SendStickerAsync(UserStickerDTO sticker)
        {
            if (ActionsDisabled) return;

            _busy = true;
            try
            {
                await OnSendSticker.InvokeAsync(sticker.Id);
            }
            finally
            {
                _busy = false;
            }
        }

        public async ValueTask DisposeAsync()
        {
            _gifSearch?.Cancel();
            _gifSearch?.Dispose();
            try
            {
                if (_module != null)
                    await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // A página já foi fechada.
            }
        }
    }
}
