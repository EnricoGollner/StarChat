using Microsoft.AspNetCore.Identity;
using StarChat.API.Data.Entities.Chat;

namespace StarChat.Data
{
    public class ApplicationUser : IdentityUser
    {
        public ICollection<ChatMessage> Messages { get; set; } = [];
        public bool IsActive { get; set; }

        /// <summary>Nome mostrado no chat. Único (sem diferenciar maiúsculas); o login é o <see cref="IdentityUser.UserName"/>.</summary>
        public string DisplayName { get; set; } = string.Empty;
    }
}
