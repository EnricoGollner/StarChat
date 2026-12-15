namespace StarChat.API.Data.Entities.Chat;

/// <summary>Bloqueio entre duas pessoas: enquanto existir, nenhuma das duas inicia conversa direta nem envia mensagens na que já existe.</summary>
public sealed class UserBlock
{
    public string BlockerId { get; set; } = null!;
    public string BlockedId { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
