using StarChat.API.Data.Entities.Chat;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;

namespace StarChat.API.Services.Interfaces
{
    public interface IChatService
    {
        Task<Result<ChatMessageResponseDTO>> SaveMessage(string userId, string? textMessage, List<IFormFile> files,
            CancellationToken cancellationToken, bool isSticker = false, long? replyToMessageId = null);
        Task<Result<ChatMessageResponseDTO>> SaveStickerMessage(string userId, long stickerId, long? replyToMessageId,
            CancellationToken cancellationToken);
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(long? beforeId, int limit, CancellationToken cancellationToken);
        /// <summary>Mensagens posteriores a <paramref name="afterId"/>, em ordem cronológica crescente.</summary>
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessagesAfter(long afterId, int limit, CancellationToken cancellationToken);
        Task<ChatSearchPageDTO> SearchMessages(ChatSearchQueryDTO filter, CancellationToken cancellationToken);
        Task<ChatMessageUpdateDTO?> EditMessage(long id, string userId, string text, CancellationToken cancellationToken);
        Task<ChatMessageUpdateDTO?> SetReaction(long id, string userId, SetChatReactionDTO request, CancellationToken cancellationToken);
        Task<ChatMessage?> GetMessageById(long? id, CancellationToken cancellationToken);
        Task<Result<PressignedURL>> GetPressignedURL(string fileKey, CancellationToken cancellationToken);
        Task DeleteMessage(ChatMessage message, CancellationToken cancellationToken);
        Task DeleteAllMessages(CancellationToken cancellationToken);
        /// <summary>Remove todas as mensagens (e os anexos no storage) de um usuário.</summary>
    }
}
