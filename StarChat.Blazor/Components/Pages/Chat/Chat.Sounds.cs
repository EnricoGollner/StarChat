using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Sounds;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>
/// Sons da lista fixa (<see cref="SoundCatalog"/>): são enviados pelo seletor com o campo SoundKey (o texto "🔔 Sino" é só o que se lê)
/// e tocam assim que a mensagem chega, em quem está vendo o chat. Texto digitado igual ao do som e mensagens do histórico nunca tocam.
/// </summary>
public partial class Chat
{
    private bool _soundsMuted;

    private async Task LoadSoundPreferenceAsync()
    {
        try
        {
            _soundsMuted = await JSRuntime.InvokeAsync<bool>("starChatSounds.isMuted");
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Sem acesso ao navegador, os sons ficam como estão (ativos).
        }
    }

    private async Task ToggleSoundsMutedAsync()
    {
        try
        {
            _soundsMuted = !_soundsMuted;
            await JSRuntime.InvokeVoidAsync("starChatSounds.setMuted", _soundsMuted);
            Snackbar.Add(_soundsMuted ? "Sons recebidos silenciados." : "Sons recebidos ativados.", Severity.Normal);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            _soundsMuted = !_soundsMuted;
            Snackbar.Add("Não foi possível alterar os sons.", Severity.Error);
        }
    }

    private async Task SendSoundAsync(ChatSound sound)
    {
        if (!CanEditAttachments)
        {
            Snackbar.Add("Aguarde para enviar o som.", Severity.Warning);
            return;
        }

        _loading = true;
        try
        {
            using var content = new MultipartFormDataContent { { new StringContent(sound.Id), "soundKey" } };
            var result = await ChatService.SendMessage(content, _activeConversationId);
            if (!result.Success)
                Snackbar.Add(result.Errors[0], Severity.Error);
        }
        catch (Exception)
        {
            Snackbar.Add("Não foi possível enviar o som.", Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Toca o som de uma mensagem recém-chegada (inclusive a própria, para quem enviou ouvir). "Não perturbe" silencia.</summary>
    private async Task PlayMessageSoundAsync(ChatMessage message)
    {
        if (!_historyReady || CurrentStatus == UserStatus.DoNotDisturb || !CanSeeConversation(message.ConversationId)
            || (message.UserId != currentUser.Id && IsConversationMuted(message.ConversationId)))
            return;

        if (message.Sound is not { } sound)
            return;

        try
        {
            await JSRuntime.InvokeVoidAsync("starChatSounds.playReceived", sound.Id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // O navegador pode ter bloqueado o áudio; a mensagem continua visível.
        }
    }
}
