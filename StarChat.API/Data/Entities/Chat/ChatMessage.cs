using StarChat.Data;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace StarChat.API.Data.Entities.Chat
{
    public class ChatMessage
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        [MaxLength(1000)]
        public string? Content { get; set; } = null;

        public bool IsSticker { get; set; }

        /// <summary>Id do som da lista fixa (<see cref="StarChat.Core.Sounds.SoundCatalog"/>) quando a mensagem foi enviada pelo seletor de sons.</summary>
        [MaxLength(StarChat.Core.Sounds.SoundCatalog.MaxIdLength)]
        public string? SoundKey { get; set; }

        /// <summary>Mensagem encaminhada de outra conversa (o conteúdo e os anexos são cópias).</summary>
        public bool Forwarded { get; set; }
        public long ConversationId { get; set; } = StarChat.Core.Data.DTOs.Chat.ConversationDTO.GeneralId;
        public ChatConversation Conversation { get; set; } = null!;
        public DateTime? PinnedAt { get; set; }
        public List<ChatMessageMention> Mentions { get; set; } = [];

        /// <summary>Mensagem raiz do fio, quando esta é uma resposta em thread (um nível só: a raiz nunca é resposta).</summary>
        public long? ThreadRootId { get; set; }

        public long? ReplyToMessageId { get; set; }

        [JsonIgnore]
        public ChatMessage? ReplyToMessage { get; set; }

        public ICollection<ChatMessageAttachment> Attachments { get; set; } = [];

        public DateTime SentAt { get; set; } = DateTime.UtcNow;
        public DateTime? EditedAt { get; set; }
        public long Revision { get; set; }
        public ICollection<ChatMessageReaction> Reactions { get; set; } = [];

        /// <summary>Enquete, quando a mensagem é uma enquete.</summary>
        public ChatPoll? Poll { get; set; }

        /// <summary>Registro de chamada não atendida da conversa direta (o autor é quem ligou). O texto é gerado pelo servidor.</summary>
        public StarChat.Core.Data.DTOs.Chat.CallOutcome? CallOutcome { get; set; }

        /// <summary>Id da chamada registrada: único, para a mesma chamada não ser gravada duas vezes.</summary>
        public Guid? CallId { get; set; }

        public string? UserId { get; set; }

        [JsonIgnore]
        public ApplicationUser? User { get; set; }
    }
}
