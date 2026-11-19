using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;
using System.Diagnostics;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class AudioRecorderButton
    {
        private const string RecordingError = "Não foi possível gravar o áudio.";
        private static readonly TimeSpan RecordingLimit = TimeSpan.FromMinutes(5);

        [Inject] private IJSRuntime JS { get; set; } = null!;
        [Inject] private ISnackbar Snackbar { get; set; } = null!;

        [Parameter] public EventCallback<(UploadAttachment Audio, bool Send)> OnRecorded { get; set; }
        [Parameter] public EventCallback<bool> OnRecordingChanged { get; set; }
        [Parameter] public bool Disabled { get; set; }
        [Parameter] public int CurrentFileCount { get; set; }

        private sealed record RecorderSupport(bool Secure, bool Available);
        private sealed record RecordingResult(IJSStreamReference Stream);

        private PeriodicTimer? _timer;
        private TimeSpan _elapsed;
        private double _level;
        private string? _unavailableReason;
        private bool _available;
        private bool _starting;
        private bool _recording;
        private bool _finishing;
        private bool _disposed;

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender) return;

            const string unsupported = "Seu navegador não suporta gravação de áudio";
            try
            {
                var support = await JS.InvokeAsync<RecorderSupport>("audioRecorder.support");
                _available = support.Secure && support.Available;
                _unavailableReason = !support.Secure
                    ? "Use o endereço https:// para gravar áudio"
                    : support.Available ? null : unsupported;
            }
            catch (Exception ex) when (IsInteropError(ex))
            {
                _unavailableReason = unsupported;
            }

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }

        private bool HasRoomForAudio()
        {
            if (CurrentFileCount < AttachmentRules.MaxFiles) return true;

            Snackbar.Add($"Limite de {AttachmentRules.MaxFiles} arquivos por mensagem.", Severity.Warning);
            return false;
        }

        private async Task StartRecordingAsync()
        {
            if (_disposed || Disabled || !_available || _starting || _recording || _finishing || !HasRoomForAudio()) return;

            _starting = true;
            await OnRecordingChanged.InvokeAsync(true);
            try
            {
                string? error = await JS.InvokeAsync<string?>("audioRecorder.start", RecordingLimit.TotalMilliseconds);
                if (_disposed) return;

                if (error is not null)
                {
                    Snackbar.Add(error switch
                    {
                        "denied" => "Permissão do microfone negada",
                        "notfound" => "Nenhum microfone encontrado",
                        _ => RecordingError
                    }, Severity.Warning);
                    return;
                }

                _elapsed = TimeSpan.Zero;
                _level = 0;
                _recording = true;
                _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
                _ = UpdateRecordingAsync(_timer, Stopwatch.GetTimestamp());
            }
            catch (Exception ex) when (IsInteropError(ex))
            {
                await CancelMicrophoneAsync();
                if (!_disposed)
                    Snackbar.Add(RecordingError, Severity.Error);
            }
            finally
            {
                _starting = false;
                if (!_disposed && !_recording)
                    await OnRecordingChanged.InvokeAsync(false);
            }
        }

        private async Task UpdateRecordingAsync(PeriodicTimer timer, long startedAt)
        {
            while (await timer.WaitForNextTickAsync())
            {
                await InvokeAsync(async () =>
                {
                    if (_timer != timer || _disposed) return;

                    _elapsed = Stopwatch.GetElapsedTime(startedAt);
                    if (_elapsed >= RecordingLimit)
                    {
                        _elapsed = RecordingLimit;
                        await FinishRecordingAsync(send: false);
                        return;
                    }

                    try
                    {
                        double level = await JS.InvokeAsync<double>("audioRecorder.getLevel");
                        if (_timer == timer)
                            _level = level;
                    }
                    catch (Exception ex) when (IsInteropError(ex))
                    {
                        if (_timer == timer)
                        {
                            Snackbar.Add(RecordingError, Severity.Error);
                            await CancelRecordingAsync();
                        }
                    }

                    if (!_disposed)
                        await InvokeAsync(StateHasChanged);
                });
            }
        }

        private void BeginFinishing()
        {
            _finishing = true;
            _recording = false;
            _timer?.Dispose();
            _timer = null;
        }

        private async Task CancelRecordingAsync()
        {
            if (!_recording || _disposed) return;
            BeginFinishing();
            await CancelMicrophoneAsync();
            _finishing = false;
            if (!_disposed)
                await OnRecordingChanged.InvokeAsync(false);
        }

        private async Task FinishRecordingAsync(bool send)
        {
            if (!_recording || _disposed) return;
            BeginFinishing();
            await InvokeAsync(StateHasChanged);

            UploadAttachment? audio = null;
            try
            {
                audio = await ReadRecordingAsync();
            }
            catch (Exception ex) when (IsInteropError(ex) || ex is IOException or InvalidOperationException)
            {
                await CancelMicrophoneAsync();
                if (!_disposed)
                    Snackbar.Add("Não foi possível finalizar a gravação.", Severity.Error);
            }
            finally
            {
                _finishing = false;
                if (!_disposed)
                    await OnRecordingChanged.InvokeAsync(false);
            }

            if (!_disposed && audio is not null && HasRoomForAudio())
            {
                if (!send)
                    Snackbar.Add("Limite de 5 minutos atingido. O áudio foi adicionado aos anexos.", Severity.Info);

                await OnRecorded.InvokeAsync((audio, send));
            }

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }

        private async Task<UploadAttachment?> ReadRecordingAsync()
        {
            var result = await JS.InvokeAsync<RecordingResult?>("audioRecorder.stop");
            await using var blob = result?.Stream;
            if (_disposed) return null;

            if (blob is null)
            {
                Snackbar.Add("Gravação vazia", Severity.Warning);
                return null;
            }

            if (blob.Length > AttachmentRules.MaxFileSizeBytes)
            {
                Snackbar.Add($"A gravação excede o limite de {AttachmentRules.MaxFileSizeMb} MB.", Severity.Warning);
                return null;
            }

            string contentType = (await JS.InvokeAsync<string>("audioRecorder.getMimeType")).Split(';', 2)[0].Trim().ToLowerInvariant();
            string? extension = contentType switch
            {
                "audio/webm" => ".webm",
                "audio/mp4" => ".m4a",
                "audio/ogg" => ".ogg",
                _ => null
            };

            if (extension is null)
            {
                Snackbar.Add("O formato da gravação não é compatível.", Severity.Warning);
                return null;
            }

            using var buffer = new MemoryStream((int)blob.Length);
            await using Stream stream = await blob.OpenReadStreamAsync(maxAllowedSize: AttachmentRules.MaxFileSizeBytes);
            await stream.CopyToAsync(buffer);

            return new UploadAttachment
            {
                Name = $"audio-{DateTime.UtcNow:yyyyMMdd-HHmmss}{extension}",
                ContentType = contentType,
                Bytes = buffer.ToArray()
            };
        }

        private static bool IsInteropError(Exception ex) => ex is JSException or JSDisconnectedException or TaskCanceledException;

        private async ValueTask CancelMicrophoneAsync()
        {
            try
            {
                await JS.InvokeVoidAsync("audioRecorder.cancel");
            }
            catch (Exception ex) when (IsInteropError(ex)) { }
        }

        public async ValueTask DisposeAsync()
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            if (_starting || _recording || _finishing)
                await CancelMicrophoneAsync();
        }
    }
}
