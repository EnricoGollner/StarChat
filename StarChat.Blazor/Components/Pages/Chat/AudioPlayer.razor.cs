using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using StarChat.Blazor.Data.Entity;
using System.Globalization;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class AudioPlayer
    {
        private const int WaveformBars = 64;

        [Inject] private IJSRuntime JS { get; set; } = null!;
        [Parameter, EditorRequired] public ChatMessageAttachment Attachment { get; set; } = null!;
        [Parameter] public EventCallback<ChatMessageAttachment> OnError { get; set; }

        private ElementReference _audio;
        private ElementReference _player;
        private DotNetObjectReference<AudioPlayer>? _reference;
        private byte[] _peaks = [];
        private string _initialUrl = string.Empty;
        private string _loadedUrl = string.Empty;
        private double _position;
        private double _browserDuration;
        private double _rate = 1;
        private bool _playing;
        private bool _ready;
        private bool _renewing;
        private bool _playbackFailed;
        private bool _disposed;

        private double DurationSeconds => Attachment.DurationMs is > 0 ? Attachment.DurationMs.Value / 1000d : _browserDuration;
        private int PlayedBars => DurationSeconds > 0 ? (int)(Math.Clamp(_position / DurationSeconds, 0, 1) * WaveformBars) : 0;

        protected override void OnInitialized()
        {
            _initialUrl = _loadedUrl = Attachment.PresignedURL.URL;
            _peaks = DecodeWaveform(Attachment.Waveform);
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender) return;

            _reference = DotNetObjectReference.Create(this);
            try
            {
                bool hasError = await JS.InvokeAsync<bool>("audioPlayer.init", _audio, _reference, _player);
                if (_disposed) return;

                _ready = true;
                if (hasError)
                    await OnPlaybackError();
            }
            catch (Exception ex) when (IsInteropError(ex))
            {
                _playbackFailed = true;
            }

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }

        private async Task SeekAsync(ChangeEventArgs args)
        {
            if (!_ready || _disposed || _renewing ||
                !double.TryParse(args.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)) return;

            double position = Math.Clamp(seconds, 0, DurationSeconds);
            if (await UpdatePlayerAsync("audioPlayer.seek", position))
                _position = position;
        }

        private async Task ChangeRateAsync()
        {
            if (!_ready || _disposed) return;

            double nextRate = _rate switch { 1 => 1.5, 1.5 => 2, _ => 1 };
            if (await UpdatePlayerAsync("audioPlayer.setRate", nextRate))
                _rate = nextRate;
        }

        private async Task<bool> UpdatePlayerAsync(string method, double value)
        {
            try
            {
                await JS.InvokeVoidAsync(method, _audio, value);
                return true;
            }
            catch (Exception ex) when (IsInteropError(ex))
            {
                return false;
            }
        }

        [JSInvokable]
        public Task OnTimeUpdate(double seconds) => RenderPlayerAsync(() => _position = seconds);

        [JSInvokable]
        public Task OnDurationChanged(double seconds) => RenderPlayerAsync(() => _browserDuration = seconds);

        [JSInvokable]
        public Task OnPlaying() => RenderPlayerAsync(() =>
        {
            _playing = true;
            _playbackFailed = false;
        });

        [JSInvokable]
        public Task OnPaused() => RenderPlayerAsync(() => _playing = false);

        [JSInvokable]
        public Task OnEnded() => RenderPlayerAsync(() =>
        {
            _playing = false;
            _position = DurationSeconds;
        });

        [JSInvokable]
        public Task OnPlaybackError() => InvokeAsync(async () =>
        {
            if (_disposed || _renewing) return;

            _playing = false;
            _renewing = true;
            StateHasChanged();

            try
            {
                double position = _position;
                await OnError.InvokeAsync(Attachment);
                if (_disposed) return;

                string url = Attachment.PresignedURL.URL;
                _playbackFailed = url == _loadedUrl;
                if (!_playbackFailed)
                {
                    _loadedUrl = url;
                    await JS.InvokeVoidAsync("audioPlayer.reload", _audio, url, position);
                }
            }
            catch (Exception ex) when (IsInteropError(ex))
            {
                _playbackFailed = true;
            }
            finally
            {
                _renewing = false;
                if (!_disposed)
                    StateHasChanged();
            }
        });

        private Task RenderPlayerAsync(Action update) => InvokeAsync(() =>
        {
            if (_disposed) return;
            update();
            StateHasChanged();
        });

        private static byte[] DecodeWaveform(string? waveform)
        {
            var peaks = new byte[WaveformBars];
            if (waveform is null || !Convert.TryFromBase64String(waveform, peaks, out int count) || count != WaveformBars)
                Array.Fill(peaks, (byte)115);
            return peaks;
        }

        private static string FormatTime(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        private static bool IsInteropError(Exception ex) => ex is JSException or JSDisconnectedException or TaskCanceledException;

        public async ValueTask DisposeAsync()
        {
            _disposed = true;
            if (_reference is null) return;

            try
            {
                await JS.InvokeVoidAsync("audioPlayer.dispose", _audio);
            }
            catch (Exception ex) when (IsInteropError(ex)) { }
            finally
            {
                _reference.Dispose();
            }
        }
    }
}
