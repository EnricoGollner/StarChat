using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Sounds;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.Entity
{
    public class ChatMessage
    {
        public long Id { get; set; }
        public long ConversationId { get; set; } = ConversationDTO.GeneralId;
        public DateTime? PinnedAt { get; set; }
        public List<string> MentionedUserIds { get; set; } = [];

        [MaxLength(1000)]
        public string? Text { get; set; }

        public bool IsSticker { get; set; }

        /// <summary>Id do som da lista fixa, quando a mensagem foi enviada pelo seletor de sons.</summary>
        public string? SoundKey { get; set; }

        /// <summary>Som que a mensagem toca ao chegar: só o campo <see cref="SoundKey"/> conta, nunca um texto digitado igual ao do som.</summary>
        public ChatSound? Sound => SoundCatalog.FromId(SoundKey);

        /// <summary>Mensagem encaminhada de outra conversa.</summary>
        public bool Forwarded { get; set; }

        public ChatMessageReferenceDTO? ReplyTo { get; set; }

        public List<ChatMessageAttachment> Attachments { get; set; } = [];

        [Required]
        public DateTime SentAt { get; set; } = DateTime.UtcNow;
        public DateTime? EditedAt { get; set; }
        public long Revision { get; set; }
        public List<ChatReactionDTO> Reactions { get; set; } = [];

        /// <summary>Enquete, quando a mensagem é uma enquete (o texto traz a pergunta).</summary>
        public PollDTO? Poll { get; set; }

        /// <summary>Registro de chamada não atendida (o autor é quem ligou).</summary>
        public CallOutcome? Call { get; set; }

        public string? UserId { get; set; }

        public string DisplayName { get; set; } = null!;
    }
}
