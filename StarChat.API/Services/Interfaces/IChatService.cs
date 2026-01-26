using StarChat.API.Data.DTOs;
using StarChat.API.Data.Entities;

namespace StarChat.API.Services.Interfaces
{
    public interface IChatService
    {
        Task<ChatMessageResponseDTO?> SaveMessage(string userId, string content);
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessages();
        Task<ChatMessage?> GetMessageById(long? id);
        Task DeleteMessage(ChatMessage message);
        Task DeleteAllMessages();
    }
}
