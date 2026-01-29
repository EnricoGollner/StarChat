using Microsoft.AspNetCore.Identity;
using StarChat.API.Data.Entities.Chat;

namespace StarChat.Data
{
    public class ApplicationUser : IdentityUser
    {
        public ICollection<ChatMessage> Messages { get; set; } = [];
        public bool IsActive { get; set; }
    }
}
