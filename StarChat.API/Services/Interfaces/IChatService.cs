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
            CancellationToken cancellationToken, bool isSticker = false, long? replyToMessageId = null, long conversationId = ConversationDTO.GeneralId, long? threadRootId = null,
            string? soundKey = null);
        Task<Result<ChatMessageResponseDTO>> SaveStickerMessage(string userId, long stickerId, long? replyToMessageId,
            CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        /// <summary>Copia a mensagem (texto e anexos) para outra conversa, marcada como encaminhada.</summary>
        Task<Result<ChatMessageResponseDTO>> ForwardMessage(string userId, long sourceConversationId, long messageId, long targetConversationId, CancellationToken cancellationToken);
        /// <summary>Registra na conversa direta uma chamada não atendida (uma vez por chamada), como mensagem de quem ligou.</summary>
        Task<Result<ChatMessageResponseDTO>> RecordCall(string userId, long conversationId, RecordCallDTO request, CancellationToken cancellationToken);
        /// <summary>Cria uma enquete como mensagem da conversa.</summary>
        Task<Result<ChatMessageResponseDTO>> CreatePoll(string userId, CreatePollDTO request, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        /// <summary>Define as opções votadas pelo usuário (troca o voto; vazio remove).</summary>
        Task<Result<PollUpdateDTO>> VotePoll(string userId, long messageId, IReadOnlyCollection<long> optionIds, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        /// <summary>Encerra a enquete; só o autor pode.</summary>
        Task<Result<PollUpdateDTO>> ClosePoll(string userId, long messageId, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(long? beforeId, int limit, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        /// <summary>Mensagens posteriores a <paramref name="afterId"/>, em ordem cronológica crescente.</summary>
        Task<IEnumerable<ChatMessageResponseDTO>> GetMessagesAfter(long afterId, int limit, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<ChatSearchPageDTO> SearchMessages(ChatSearchQueryDTO filter, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<ChatMessageUpdateDTO?> EditMessage(long id, string userId, string text, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<ChatMessageUpdateDTO?> SetReaction(long id, string userId, SetChatReactionDTO request, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<ChatMessage?> GetMessageById(long? id, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task<Result<PressignedURL>> GetPressignedURL(string fileKey, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId);
        Task DeleteMessage(ChatMessage message, CancellationToken cancellationToken);
        Task DeleteAllMessages(CancellationToken cancellationToken);
        Task<bool> DeleteConversation(long id, string userId, bool admin, CancellationToken cancellationToken);
        Task<List<ChatMessageResponseDTO>> GetPins(long conversationId, long? before, CancellationToken cancellationToken);
        Task<int> SetPin(long conversationId, long id, string userId, bool admin, bool pinned, CancellationToken cancellationToken);
        /// <summary>Mensagem raiz e respostas do fio; nulo se a raiz não existe na conversa ou é ela mesma uma resposta.</summary>
        Task<ChatThreadDTO?> GetThread(long conversationId, long rootId, CancellationToken cancellationToken);
        /// <summary>Fios da conversa com ao menos uma resposta; as não lidas só contam nos fios em que o usuário participa.</summary>
        Task<List<ThreadSummaryDTO>> GetThreadSummaries(long conversationId, string userId, CancellationToken cancellationToken);
        Task<bool> MarkThreadRead(long conversationId, long rootId, string userId, long messageId, CancellationToken cancellationToken);
        Task<ConversationGalleryPageDTO> GetGallery(long conversationId, ConversationGalleryKind kind, long? before, CancellationToken cancellationToken);
    }
}
