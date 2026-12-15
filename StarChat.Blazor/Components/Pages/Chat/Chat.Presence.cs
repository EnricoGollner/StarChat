using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    /// <summary>Texto de presença de outro usuário: status, ou "visto por último às…" quando está offline.</summary>
    private string PresenceText(string userId)
    {
        UserDTO? online = ChatService.ConnectedUsers.FirstOrDefault(u => u.Id == userId && u.Status != UserStatus.Invisible);
        if (online != null)
            return StatusLabel(online.Status);

        DateTime? seen = ChatService.GetLastSeen(userId);
        if (seen == null)
            return "Offline";

        DateTime local = seen.Value.ToLocalTime();
        return local.Date == DateTime.Now.Date ? $"Visto por último às {local:HH:mm}" : $"Visto por último em {local:dd/MM} às {local:HH:mm}";
    }

    private string PresenceClass(string userId) =>
        ChatService.ConnectedUsers.FirstOrDefault(u => u.Id == userId && u.Status != UserStatus.Invisible) is { } online ? StatusClass(online.Status) : "status-invisible";
}
