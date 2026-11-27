using StarChat.Core.Entities;

namespace StarChat.Core.Data.DTOs.Chat
{
    /// <summary>Figurinha salva na coleção do usuário.</summary>
    public class UserStickerDTO
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long Size { get; set; }
        public bool Favorite { get; set; }
        public DateTime CreatedAt { get; set; }
        public PressignedURL PresignedURL { get; set; } = new();
    }

    /// <summary>Pedido para marcar ou desmarcar uma figurinha como favorita.</summary>
    public class UpdateStickerFavoriteDTO
    {
        public bool Favorite { get; set; }
    }

    /// <summary>Pedido de envio de uma figurinha salva na coleção do usuário.</summary>
    public class SendStickerRequestDTO
    {
        public long StickerId { get; set; }
        public long? ReplyToMessageId { get; set; }
    }
}
