namespace StarChat.API.Data.Entities.Chat;

/// <summary>Código de convite de uma sala restrita, com expiração e limite de usos opcionais.</summary>
public sealed class ChatRoomInvite
{
    public long Id { get; set; }
    public long ConversationId { get; set; }
    public string Code { get; set; } = null!;
    public string? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
    public int? MaxUses { get; set; }
    public int Uses { get; set; }
    public DateTime? RevokedAt { get; set; }
}
