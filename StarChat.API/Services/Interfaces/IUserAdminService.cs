using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.API.Services.Interfaces
{
    public interface IUserAdminService
    {
        /// <summary>Todos os usuários, em ordem alfabética, indicando quais são administradores.</summary>
        Task<IReadOnlyList<UserSummaryDTO>> ListUsers(CancellationToken cancellationToken = default);

        /// <summary>Resumo de um único usuário, ou null se ele não existir.</summary>
        Task<UserSummaryDTO?> GetUser(string userId);

        /// <summary>Concede o perfil de administrador ao usuário. Não faz nada se ele já for administrador.</summary>
        Task<Result> PromoteToAdmin(string userId);

        /// <summary>Remove o perfil de administrador. O administrador principal (papel MasterAdmin) nunca pode ser rebaixado.</summary>
        Task<Result> DemoteFromAdmin(string userId);

        /// <summary>
        /// Troca o nome de usuário (login) e o nome de exibição de outro usuário. O administrador principal só pode ser alterado por ele mesmo
        /// e os demais administradores só pelo administrador principal.
        /// </summary>
        Task<Result> UpdateUser(string actorId, string userId, string newUserName, string newDisplayName);

        /// <summary>Bane o usuário: ele deixa de conseguir entrar e usar a API. Não vale para si mesmo nem para o principal.</summary>
        Task<Result> BanUser(string actorId, string userId);

        /// <summary>Remove o banimento do usuário.</summary>
        Task<Result> UnbanUser(string actorId, string userId);

        /// <summary>Invalida as sessões do usuário e devolve a versão que os próximos logins devem usar.</summary>
        Task<Result<long>> DisconnectUser(string actorId, string userId);

        /// <summary>Exclui o usuário e todas as mensagens e anexos dele. Não vale para si mesmo nem para o principal.</summary>
        Task<Result> DeleteUser(string actorId, string userId, CancellationToken cancellationToken = default);

        /// <summary>Remove a foto de perfil de outro usuário (moderação), seguindo as mesmas regras de hierarquia da edição.</summary>
        Task<Result> RemoveAvatar(string actorId, string userId, CancellationToken cancellationToken = default);
    }
}
