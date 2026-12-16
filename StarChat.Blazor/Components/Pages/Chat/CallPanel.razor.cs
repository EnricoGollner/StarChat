using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Services;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>Barra da chamada de voz 1:1: tocando, chamando e em andamento.</summary>
public partial class CallPanel : IAsyncDisposable
{
    /// <summary>Quanto tempo a chamada toca antes de desistir.</summary>
    private static readonly TimeSpan RingTimeout = TimeSpan.FromSeconds(30);

    [Inject]
    public ChatService ChatService { get; set; } = null!;
    [Inject]
    public IJSRuntime JSRuntime { get; set; } = null!;
    [Inject]
    public ISnackbar Snackbar { get; set; } = null!;

    private CallInfo? _call;
    private bool _busy;
    private bool _muted;
    /// <summary>"camera", "screen" ou null; quem controla a mídia é o chatCall.js.</summary>
    private string? _localVideo;
    private string? _remoteVideo;
    private DateTime _answeredAt;
    private CancellationTokenSource? _ticker;
    private DotNetObjectReference<CallPanel>? _reference;

    /// <summary>Esta aba fez a ligação.</summary>
    private bool Outgoing;

    protected override void OnInitialized()
    {
        ChatService.OnCallChanged += OnCallChanged;
        ChatService.OnCallSignal += OnCallSignal;
    }

    /// <summary>Mostra a chamada que já tocava quando a aba foi aberta ou recarregada. Chamado depois de entrar no chat.</summary>
    public void ShowRingingCall()
    {
        if (ChatService.RingingCall is { } ringing)
            OnCallChanged(ringing);
    }

    /// <summary>Liga para a outra pessoa da conversa direta. O microfone é pedido antes de tocar no outro lado.</summary>
    public async Task StartAsync(long conversationId)
    {
        if (_busy || _call != null)
        {
            Snackbar.Add("Você já está em uma chamada.", Severity.Warning);
            return;
        }

        _busy = true;
        try
        {
            if (!await PrepareMicrophoneAsync())
                return;

            var result = await ChatService.StartCallAsync(conversationId);
            if (!result.Success)
            {
                await CloseMediaAsync();
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Warning);
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task AcceptAsync()
    {
        if (_busy || _call is not { State: CallState.Ringing } call)
            return;

        _busy = true;
        try
        {
            // Sem microfone a chamada continua tocando: dá para liberar a permissão e atender, ou recusar.
            if (!await PrepareMicrophoneAsync())
                return;

            if (!ChatService.AcceptCall(call.Id))
                await CloseMediaAsync();
        }
        finally
        {
            _busy = false;
        }
    }

    private void HangUp()
    {
        if (_call is { } call)
            ChatService.EndCall(call.Id);
    }

    private async Task ToggleMuteAsync()
    {
        _muted = !_muted;
        await InvokeJsAsync("starChatCall.setMuted", _muted);
    }

    // Os eventos chegam na thread de quem publicou: o estado só muda dentro de InvokeAsync.
    private void OnCallChanged(CallInfo call) => InvokeAsync(async () =>
    {
        if (call.State == CallState.Ringing)
        {
            _call = call;
            Outgoing = ChatService.IsMyCall(call);
            StartTicker();
        }
        else if (_call?.Id != call.Id)
            return;
        else if (call.State == CallState.Active)
        {
            if (!ChatService.IsMyCall(call))
            {
                // Atendida em outra aba.
                Reset();
            }
            else
            {
                _call = call;
                _answeredAt = DateTime.UtcNow;
                _muted = false;
                if (Outgoing)
                    await InvokeJsAsync("starChatCall.offer");
            }
        }
        else
        {
            bool mine = Outgoing || ChatService.IsMyCall(call);
            if (!ChatService.IsEndedByMe(call))
                Notify(call);
            Reset();
            if (mine)
                await CloseMediaAsync();
        }

        StateHasChanged();
    });

    private void OnCallSignal(Guid callId, string payload) => InvokeAsync(async () =>
    {
        if (_call?.Id == callId)
            await InvokeJsAsync("starChatCall.signal", payload);
    });

    [JSInvokable]
    public void OnLocalSignal(string payload)
    {
        if (_call is { State: CallState.Active } call)
            ChatService.SendCallSignal(call.Id, payload);
    }

    [JSInvokable]
    public Task OnVideoState(string? local, string? remote, string? error) => InvokeAsync(() =>
    {
        if (_call is not { State: CallState.Active })
            return;

        _localVideo = local;
        _remoteVideo = remote;
        if (error != null)
            Snackbar.Add(error switch
            {
                "unsupported" => "Este navegador não compartilha a tela.",
                "denied" => "Permita o uso da câmera para ligar o vídeo.",
                _ => "Não foi possível iniciar o vídeo.",
            }, Severity.Error);
        StateHasChanged();
    });

    [JSInvokable]
    public void OnCallFailed()
    {
        if (_call is not { State: CallState.Active } call)
            return;

        Snackbar.Add("A conexão da chamada falhou.", Severity.Error);
        ChatService.EndCall(call.Id, CallEndReason.Failed);
    }

    private void Notify(CallInfo call)
    {
        string? message = call.Reason switch
        {
            CallEndReason.Declined => $"{call.CalleeName} recusou a chamada.",
            CallEndReason.Unanswered => Outgoing ? $"{call.CalleeName} não atendeu." : $"Chamada perdida de {call.CallerName}.",
            CallEndReason.Canceled => $"Chamada perdida de {call.CallerName}.",
            CallEndReason.None => null,
            _ => "Chamada encerrada.",
        };

        if (message != null)
            Snackbar.Add(message, Severity.Info);
    }

    /// <summary>Enquanto toca: toca o aviso (de quem recebe) e desiste no prazo (de quem liga). Depois, atualiza a duração.</summary>
    private void StartTicker()
    {
        _ticker?.Cancel();
        _ticker = new CancellationTokenSource();
        _ = RunTickerAsync(_ticker.Token);
    }

    private async Task RunTickerAsync(CancellationToken cancellationToken)
    {
        DateTime started = DateTime.UtcNow;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            int tick = 0;
            do
            {
                await InvokeAsync(async () =>
                {
                    if (cancellationToken.IsCancellationRequested || _call is not { } call)
                        return;

                    if (call.State == CallState.Ringing)
                    {
                        if (!Outgoing && tick % 2 == 0)
                            await InvokeJsAsync("starChatSounds.playReceived", "sino");
                        else if (Outgoing && DateTime.UtcNow - started >= RingTimeout)
                            ChatService.EndCall(call.Id, CallEndReason.Unanswered);
                    }
                    else
                        StateHasChanged();
                });
                tick++;
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Chamada encerrada.
        }
    }

    private async Task<bool> PrepareMicrophoneAsync()
    {
        _reference ??= DotNetObjectReference.Create(this);
        string result;
        try
        {
            // A resposta depende de a pessoa decidir o pedido de permissão do navegador.
            result = await JSRuntime.InvokeAsync<string>("starChatCall.prepare", TimeSpan.FromMinutes(1), _reference);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            result = "nomic";
        }

        if (result == "ok")
            return true;

        Snackbar.Add(result switch
        {
            "insecure" => "Chamadas precisam de HTTPS e de um navegador atualizado.",
            "denied" => "Permita o uso do microfone para fazer chamadas.",
            _ => "Não foi possível acessar o microfone.",
        }, Severity.Error);
        return false;
    }

    private void Reset()
    {
        _ticker?.Cancel();
        _ticker = null;
        _call = null;
        _muted = false;
        _localVideo = _remoteVideo = null;
    }

    private Task CloseMediaAsync() => InvokeJsAsync("starChatCall.close");

    private async Task InvokeJsAsync(string identifier, params object?[] args)
    {
        try
        {
            await JSRuntime.InvokeVoidAsync(identifier, args);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // O navegador pode já ter encerrado o circuito.
        }
    }

    public async ValueTask DisposeAsync()
    {
        ChatService.OnCallChanged -= OnCallChanged;
        ChatService.OnCallSignal -= OnCallSignal;
        if (_call is { } call && ChatService.IsMyCall(call))
            ChatService.EndCall(call.Id);
        Reset();
        await CloseMediaAsync();
        _reference?.Dispose();
    }
}
