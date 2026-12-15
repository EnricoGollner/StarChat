using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Novo status do usuário autenticado e o texto de status (opcional).</summary>
    public class UpdateStatusDTO
    {
        public const int MaxTextLength = 80;

        [EnumDataType(typeof(UserStatus), ErrorMessage = "Status inválido.")]
        public UserStatus Status { get; set; }

        [StringLength(MaxTextLength, ErrorMessage = "O texto de status pode ter no máximo 80 caracteres.")]
        public string? StatusText { get; set; }
    }
}
