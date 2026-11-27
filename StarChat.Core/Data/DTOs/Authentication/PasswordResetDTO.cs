using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Pedido do administrador principal para definir diretamente uma nova senha para outro usuário.</summary>
    public class AdminResetPasswordDTO
    {
        [Required(ErrorMessage = "A nova senha é obrigatória.")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "A confirmação de senha é obrigatória.")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    /// <summary>Token de uso único gerado pelo administrador principal para um usuário redefinir a própria senha.</summary>
    public class PasswordResetLinkDTO
    {
        public string Token { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
    }

    /// <summary>Pedido público para concluir a redefinição de senha usando um link de uso único.</summary>
    public class CompletePasswordResetDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório.")]
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.MaxLengthError)]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "O código de redefinição é obrigatório.")]
        public string Token { get; set; } = string.Empty;

        [Required(ErrorMessage = "A nova senha é obrigatória.")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "A confirmação de senha é obrigatória.")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
