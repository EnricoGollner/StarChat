using StarChat.API.Utils;
using StarChat.Data;

namespace StarChat.API.Services.Interfaces
{
    public interface IAuthenticateService
    {
        Task<Result<ApplicationUser>> Authenticate(string userName, string password);
        Task<Result<string>> RegisterUser(string userName, string password);
        Task Logout();
    }
}
