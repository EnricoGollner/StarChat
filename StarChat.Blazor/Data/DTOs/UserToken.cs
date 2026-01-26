using Microsoft.AspNetCore.Identity;
using StarChat.Blazor.Models;

namespace StarChat.Blazor.Data.DTOs
{
    public class UserToken
    {
        public string Token { get; set; } = null!;
        public DateTime Expiration { get; set; }
    }
}
