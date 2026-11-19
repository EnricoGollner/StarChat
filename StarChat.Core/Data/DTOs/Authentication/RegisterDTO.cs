using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    public class RegisterDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório")]
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.MaxLengthError)]
        public string UserName { get; set; } = null!;

        /// <summary>Nome mostrado no chat. Opcional: quando vazio, usa o nome de usuário.</summary>
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.DisplayNameMaxLengthError)]
        public string? DisplayName { get; set; }

        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = null!;

        [DataType(DataType.Password)]
        [Display(Name = "Confirmação de senha")]
        public string ConfirmPassword { get; set; } = null!;
    }
}
