using StarChat.API.Data.Entities.Chat;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services.Interfaces
{
    public interface IChatService
    {
        Task<Result<ChatMessageResponseDTO>> SaveMessage(string userId, ChatMessageSendRequestDTO dto, CancellationToken cancellationToken);
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(CancellationToken cancellationToken);
        Task<ChatMessage?> GetMessageById(long? id, CancellationToken cancellationToken);
        Task DeleteMessage(ChatMessage message, CancellationToken cancellationToken);
        Task DeleteAllMessages(CancellationToken cancellationToken);
    }
}
