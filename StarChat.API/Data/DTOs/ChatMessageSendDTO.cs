using System.ComponentModel.DataAnnotations;

namespace StarChat.API.Data.DTOs
{
    public class ChatMessageSendDTO
    {
        [Required]
        [MaxLength(1000, ErrorMessage = "A mensagem deve ter no máximo 1.000 caracteres.")]
        public string Content { get; set; } = string.Empty;
    }
}
