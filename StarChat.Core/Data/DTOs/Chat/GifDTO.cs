namespace StarChat.Core.Data.DTOs.Chat
{
    /// <summary>GIF do catálogo, com a miniatura exibida no seletor.</summary>
    public record GifDTO(string Id, string Title, string PreviewUrl, int Width, int Height);

    /// <summary>Página de resultados do catálogo; <paramref name="NextOffset"/> é nulo na última página.</summary>
    public record GifPageDTO(IReadOnlyList<GifDTO> Items, int? NextOffset);

    /// <summary>Pedido de envio de um GIF do catálogo.</summary>
    public class SendGifRequestDTO
    {
        public string GifId { get; set; } = string.Empty;
        public long? ReplyToMessageId { get; set; }
    }
}
