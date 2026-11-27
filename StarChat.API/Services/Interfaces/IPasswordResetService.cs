using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.API.Services.Interfaces
{
    public interface IPasswordResetService
    {
        /// <summary>Permite ao administrador principal alterar diretamente a senha de outro usuário e retorna a nova versão de sessão.</summary>
        Task<Result<long>> SetPasswordByMasterAsync(string actorId, string targetUserId, string newPassword, CancellationToken cancellationToken = default);

        /// <summary>Gera um token de uso único (com expiração) para que o usuário alvo redefina a própria senha.</summary>
        Task<Result<PasswordResetLinkDTO>> CreateResetLinkAsync(string actorId, string targetUserId, CancellationToken cancellationToken = default);

        /// <summary>Conclui a redefinição de senha usando um token de uso único e o nome de usuário correspondente.</summary>
        Task<Result> CompleteResetAsync(string userName, string token, string newPassword, CancellationToken cancellationToken = default);

        /// <summary>Comando de emergência: redefine a senha do administrador principal e devolve o nome de usuário dele.</summary>
        Task<Result<string>> ResetMasterPasswordAsync(string newPassword, CancellationToken cancellationToken = default);
    }
}
