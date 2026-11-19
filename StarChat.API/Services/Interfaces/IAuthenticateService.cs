using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Services.Interfaces
{
    public interface IAuthenticateService
    {
        Task<Result<ApplicationUser>> Authenticate(string userName, string password);
        /// <summary>Cadastra o usuário. Sem nome de exibição, usa o nome de usuário.</summary>
        Task<Result> RegisterUser(string userName, string password, string? displayName = null);
        /// <summary>Papéis atuais do usuário, ou null quando o usuário não existe mais ou foi banido (o que invalida o token dele).</summary>
        Task<IList<string>?> GetRoles(string userId);
        Task<IList<string>?> GetSessionRoles(string userId, long sessionVersion);
        Task<IList<string>> GetRoles(ApplicationUser user);
        /// <summary>Troca o nome de usuário (login) e o nome de exibição. Vale também para o administrador principal, que é identificado pelo papel MasterAdmin.</summary>
        Task<Result<ApplicationUser>> UpdateProfile(string userId, string newUserName, string newDisplayName);
        /// <summary>Usuário atual pelo id, ou null quando não existe mais.</summary>
        Task<ApplicationUser?> GetUser(string userId);
    }
}
