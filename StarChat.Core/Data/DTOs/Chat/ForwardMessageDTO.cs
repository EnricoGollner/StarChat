using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Chat;

/// <param name="ConversationId">Conversa de destino do encaminhamento.</param>
public sealed record ForwardMessageDTO([Range(1, long.MaxValue)] long ConversationId);
