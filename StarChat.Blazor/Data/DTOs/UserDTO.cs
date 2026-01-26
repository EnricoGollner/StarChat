using Microsoft.AspNetCore.Identity;
using StarChat.Blazor.Models;

namespace StarChat.Blazor.Data.DTOs
{
    public class UserDTO
    {
        public string Id { get; set; } = null!;
        public string UserName { get; set; } = null!;
    }
}
