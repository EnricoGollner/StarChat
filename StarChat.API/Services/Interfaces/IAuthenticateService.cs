using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Services.Interfaces
{
    public interface IAuthenticateService
    {
        Task<Result<ApplicationUser>> Authenticate(string userName, string password);
        Task<Result> RegisterUser(string userName, string password);
        /// <summary>Papéis atuais do usuário, ou null quando o usuário não existe mais ou foi banido (o que invalida o token dele).</summary>
        Task<IList<string>?> GetRoles(string userId);
        Task<IList<string>> GetRoles(ApplicationUser user);
        /// <summary>Troca o nome do usuário. Vale também para o administrador principal, que é identificado pelo papel MasterAdmin.</summary>
        Task<Result<ApplicationUser>> ChangeUserName(string userId, string newUserName);
        /// <summary>Usuário atual pelo id, ou null quando não existe mais.</summary>
        Task<ApplicationUser?> GetUser(string userId);
        Task Logout();
    }
}
