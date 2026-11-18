using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.API.Services.Interfaces
{
    public interface IUserAdminService
    {
        /// <summary>Todos os usuários, em ordem alfabética, indicando quais são administradores.</summary>
        Task<IReadOnlyList<UserSummaryDTO>> ListUsers(CancellationToken cancellationToken = default);

        /// <summary>Concede o perfil de administrador ao usuário. Não faz nada se ele já for administrador.</summary>
        Task<Result> PromoteToAdmin(string userId);

        /// <summary>Remove o perfil de administrador. O administrador principal (papel MasterAdmin) nunca pode ser rebaixado.</summary>
        Task<Result> DemoteFromAdmin(string userId);
    }
}
