using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Services.Interfaces
{
    public interface IAuthenticateService
    {
        Task<Result<ApplicationUser>> Authenticate(string userName, string password);
        Task<Result> RegisterUser(string userName, string password);
        /// <summary>Papéis atuais do usuário, ou null quando o usuário não existe mais.</summary>
        Task<IList<string>?> GetRoles(string userId);
        Task<IList<string>> GetRoles(ApplicationUser user);
        /// <summary>Troca o nome do usuário. O administrador principal (Admin:UserName) não pode trocar, pois é identificado pelo nome.</summary>
        Task<Result<ApplicationUser>> ChangeUserName(string userId, string newUserName);
        /// <summary>Usuário atual pelo id, ou null quando não existe mais.</summary>
        Task<ApplicationUser?> GetUser(string userId);
        Task Logout();
    }
}
