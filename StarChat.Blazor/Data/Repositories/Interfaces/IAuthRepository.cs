using Microsoft.AspNetCore.Identity.Data;
using StarChat.Blazor.Data.DTOs;

namespace StarChat.Blazor.Data.Repositories.Interfaces
{
    public interface IAuthRepository
    {
        Task<Result> AuthenticateAsync(LoginDTO request);
        Task<Result> RegisterUserAsync(RegisterDTO request);
    }
}
