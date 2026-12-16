namespace StarChat.Core.Data.DTOs
{
    using Chat;

    public class ChatMessageResponseDTO
    {
        public const string DeletedUserDisplayName = "Usuário excluído";

        public long Id { get; set; }
        public long ConversationId { get; set; } = ConversationDTO.GeneralId;
        public DateTime? PinnedAt { get; set; }
        public List<string> MentionedUserIds { get; set; } = [];
        public string? Text { get; set; }
        public bool IsSticker { get; set; }
        /// <summary>Id do som da lista fixa, quando a mensagem foi enviada pelo seletor de sons. Só ele toca o som; o texto é apenas o que se lê.</summary>
        public string? SoundKey { get; set; }
        /// <summary>Mensagem encaminhada de outra conversa.</summary>
        public bool Forwarded { get; set; }
        public ChatMessageReferenceDTO? ReplyTo { get; set; }
        /// <summary>Quando preenchido, a mensagem é resposta no fio dessa mensagem raiz e não aparece na linha do tempo da conversa.</summary>
        public long? ThreadRootId { get; set; }
        /// <summary>Enquete, quando a mensagem é uma enquete (o texto traz a pergunta).</summary>
        public Chat.PollDTO? Poll { get; set; }
        /// <summary>Registro de chamada não atendida, quando a mensagem é um (o autor é quem ligou).</summary>
        public CallOutcome? Call { get; set; }
        public DateTime SentAt { get; set; }
        public DateTime? EditedAt { get; set; }
        public long Revision { get; set; }
        public List<ChatReactionDTO> Reactions { get; set; } = [];
        public List<ChatMessageAttachmentResponseDTO> Attachments { get; set; } = [];
        public string? UserId { get; set; }
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>Foto de perfil do autor, ou null quando ele usa as iniciais ou a conta foi excluída.</summary>
        public Entities.PressignedURL? Avatar { get; set; }
    }
}
