using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    public class ChangeUserNameDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório")]
        [StringLength(UserNameRules.MaxLength, ErrorMessage = UserNameRules.MaxLengthError)]
        public string UserName { get; set; } = null!;
    }
}
