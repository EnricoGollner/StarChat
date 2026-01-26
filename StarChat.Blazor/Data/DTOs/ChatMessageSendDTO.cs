using StarChat.Blazor.Data.Enums;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.DTOs
{
    public class ChatMessageSendDTO
    {
        [Required]
        [MaxLength(1000, ErrorMessage = "A mensagem deve ter no máximo 1.000 caracteres.")]
        public string Content { get; set; } = string.Empty;
    }
}
