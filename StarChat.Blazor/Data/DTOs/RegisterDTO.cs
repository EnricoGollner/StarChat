using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.DTOs
{
    public class RegisterDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório")]
        [MinLength(3, ErrorMessage = "Mínimo de 3 caracteres")]
        [MaxLength(20, ErrorMessage = "Máximo de 20 caracteres")]
        [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "Use apenas letras, números, _ ou -")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "A senha é obrigatória")]
        [DataType(DataType.Password)]
        [MinLength(6, ErrorMessage = "Mínimo de 6 caracteres")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirme a senha")]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "As senhas não coincidem")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
