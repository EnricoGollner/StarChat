using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Data.Repositories.Interfaces
{
    public interface IAuthRepository
    {
        Task<Result> AuthenticateAsync(LoginDTO request);
        Task<Result> RegisterUserAsync(RegisterDTO request);
    }
}
