using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Services;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>Barra do canal de voz da sala em que esta aba está. A mídia fica no chatVoice.js; aqui só o estado e a sinalização.</summary>
public partial class VoicePanel : IAsyncDisposable
{
    [Inject]
    public ChatService ChatService { get; set; } = null!;
    [Inject]
    public IJSRuntime JSRuntime { get; set; } = null!;
    [Inject]
    public ISnackbar Snackbar { get; set; } = null!;

    private long? _roomId;
    private string? _roomName;
    private IReadOnlyList<VoiceParticipant> _participants = [];
    private bool _busy;
    private bool _muted;
    /// <summary>Entrou sem microfone (HTTP): ouve os outros, mas não envia áudio.</summary>
    private bool _listenOnly;
    /// <summary>Esta aba pediu para sair: não precisa avisar que saiu.</summary>
    private bool _leaving;
    private DotNetObjectReference<VoicePanel>? _reference;

    /// <summary>Sala cujo canal esta aba ocupa (ou está entrando).</summary>
    public long? RoomId => _roomId;

    protected override void OnInitialized()
    {
        ChatService.OnVoiceChanged += OnVoiceChanged;
        ChatService.OnVoiceSignal += OnVoiceSignal;
    }

    /// <summary>Entra no canal da sala, saindo antes do canal em que estiver. O microfone é pedido antes de aparecer para os outros.</summary>
    public async Task JoinAsync(long roomId, string roomName)
    {
        if (_busy || _roomId == roomId)
            return;
        if (ChatService.IsInvisible)
        {
            Snackbar.Add(ChatService.InvisibleVoiceMessage, Severity.Info);
            return;
        }

        _busy = true;
        try
        {
            if (_roomId != null)
                await LeaveAsync();

            var mode = await PrepareMicrophoneAsync();
            if (mode == null)
                return;

            _roomId = roomId;
            _roomName = roomName;
            _listenOnly = mode == "listen";
            _muted = _listenOnly;
            _leaving = false;
            var result = await ChatService.JoinVoiceAsync(roomId);
            if (!result.Success)
            {
                Reset();
                await CloseMediaAsync();
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Warning);
                return;
            }

            if (_listenOnly)
            {
                // Avisa os outros de que esta aba não fala.
                ChatService.SetVoiceMuted(true);
                Snackbar.Add("Você entrou só para ouvir: o navegador libera o microfone apenas em HTTPS.", Severity.Info);
            }

            _participants = ChatService.GetVoiceParticipants(roomId);
            // A própria sessão serve à regra de quem refaz a oferta quando uma conexão cai.
            Guid? self = _participants.FirstOrDefault(ChatService.IsMe)?.SessionId;
            await InvokeJsAsync("starChatVoice.connect", self, result.Data!.Select(p => p.SessionId).ToArray());
        }
        finally
        {
            _busy = false;
            StateHasChanged();
        }
    }

    public async Task LeaveAsync()
    {
        if (_roomId == null)
            return;

        _leaving = true;
        ChatService.LeaveVoice();
        Reset();
        await CloseMediaAsync();
    }

    private async Task ToggleMuteAsync()
    {
        if (_listenOnly)
            return;

        _muted = !_muted;
        await InvokeJsAsync("starChatVoice.setMuted", _muted);
        ChatService.SetVoiceMuted(_muted);
    }

    // Os eventos chegam na thread de quem publicou: o estado só muda dentro de InvokeAsync.
    private void OnVoiceChanged(long roomId) => InvokeAsync(async () =>
    {
        if (roomId != _roomId)
            return;

        var participants = ChatService.GetVoiceParticipants(roomId);
        if (!participants.Any(ChatService.IsMe))
        {
            // Ainda entrando: a própria entrada chega logo depois.
            if (_busy && !_leaving)
                return;

            // Tirado do canal: deixou a sala, a sala foi excluída, entrou por outra aba, atendeu uma chamada ou ficou Invisível.
            if (!_leaving)
                Snackbar.Add(ChatService.IsInvisible ? "Você saiu do canal de voz por ficar Invisível." : "Você saiu do canal de voz.", Severity.Info);
            Reset();
            await CloseMediaAsync();
        }
        else
        {
            _participants = participants;
            await InvokeJsAsync("starChatVoice.sync", participants.Where(p => !ChatService.IsMe(p)).Select(p => p.SessionId).ToArray());
        }

        StateHasChanged();
    });

    private void OnVoiceSignal(Guid from, string payload) => InvokeAsync(async () =>
    {
        if (_roomId != null)
            await InvokeJsAsync("starChatVoice.signal", from, payload);
    });

    [JSInvokable]
    public void OnLocalSignal(Guid peerId, string payload)
    {
        if (_roomId != null)
            ChatService.SendVoiceSignal(peerId, payload);
    }

    [JSInvokable]
    public Task OnPeerFailed(Guid peerId) => InvokeAsync(() =>
    {
        string? name = _participants.FirstOrDefault(p => p.SessionId == peerId)?.DisplayName;
        Snackbar.Add(name != null ? $"A conexão de voz com {name} falhou depois de várias tentativas." : "Uma conexão de voz falhou depois de várias tentativas.", Severity.Error);
    });

    /// <summary>Devolve "ok" (com microfone), "listen" (só ouvir) ou null se não deu para entrar.</summary>
    private async Task<string?> PrepareMicrophoneAsync()
    {
        _reference ??= DotNetObjectReference.Create(this);
        string result;
        try
        {
            // A resposta depende de a pessoa decidir o pedido de permissão do navegador.
            result = await JSRuntime.InvokeAsync<string>("starChatVoice.prepare", TimeSpan.FromMinutes(1), _reference);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            result = "nomic";
        }

        if (result is "ok" or "listen")
            return result;

        Snackbar.Add(result switch
        {
            "unsupported" => "Este navegador não suporta o canal de voz. Atualize o navegador.",
            "denied" => "Permita o uso do microfone para entrar no canal de voz.",
            _ => "Não foi possível acessar o microfone.",
        }, Severity.Error);
        return null;
    }

    private void Reset()
    {
        _roomId = null;
        _roomName = null;
        _participants = [];
        _muted = false;
        _listenOnly = false;
    }

    private Task CloseMediaAsync() => InvokeJsAsync("starChatVoice.close");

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
        ChatService.OnVoiceChanged -= OnVoiceChanged;
        ChatService.OnVoiceSignal -= OnVoiceSignal;
        if (_roomId != null)
            ChatService.LeaveVoice();
        Reset();
        await CloseMediaAsync();
        _reference?.Dispose();
    }
}
