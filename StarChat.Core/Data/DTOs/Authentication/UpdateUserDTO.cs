using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Novo nome de login e nome de exibição de um usuário (usado pelo próprio usuário e pelo administrador).</summary>
    public class UpdateUserDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório")]
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.MaxLengthError)]
        public string UserName { get; set; } = null!;

        [Required(ErrorMessage = "O nome de exibição é obrigatório")]
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.DisplayNameMaxLengthError)]
        public string DisplayName { get; set; } = null!;
    }
}
