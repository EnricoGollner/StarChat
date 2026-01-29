using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    public class LoginDTO
    {
        [Required(ErrorMessage = "O nome de usuário é obrigatório")]
        public string UserName { get; set; } = null!;

        [Required(ErrorMessage = "A senha é obrigatória")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = null!;
    }
}
