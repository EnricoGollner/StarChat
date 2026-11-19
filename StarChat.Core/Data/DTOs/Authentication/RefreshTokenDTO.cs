using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    public class RefreshTokenDTO
    {
        [Required]
        public string RefreshToken { get; set; } = null!;
    }
}
