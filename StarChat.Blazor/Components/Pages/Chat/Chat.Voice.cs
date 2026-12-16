using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>Canal de voz das salas: botão no cabeçalho e quem está em cada canal na lista de conversas.</summary>
public partial class Chat
{
    private VoicePanel? _voicePanel;

    /// <summary>Só as salas que esta pessoa enxerga são redesenhadas (e mostradas).</summary>
    private void OnVoiceChanged(long conversationId) => InvokeAsync(() =>
    {
        if (CanSeeConversation(conversationId))
            StateHasChanged();
    });

    private IReadOnlyList<VoiceParticipant> VoiceParticipants(ConversationDTO conversation) =>
        conversation.Kind == ConversationKind.Direct ? [] : ChatService.GetVoiceParticipants(conversation.Id);

    private static string VoiceNames(IReadOnlyList<VoiceParticipant> participants) =>
        participants.Count == 0 ? "Ninguém no canal de voz" : "No canal de voz: " + string.Join(", ", participants.Select(p => p.DisplayName));

    private async Task ToggleVoiceAsync(ConversationDTO room)
    {
        if (_voicePanel == null)
            return;

        if (_voicePanel.RoomId == room.Id)
            await _voicePanel.LeaveAsync();
        else
            await _voicePanel.JoinAsync(room.Id, room.Name);
    }
}
