using StarChat.Core;
using StarChat.Core.Entities;

namespace StarChat.API.Services.Interfaces
{
    /// <summary>Foto de perfil dos usuários, guardada no storage e referenciada por <c>ApplicationUser.AvatarKey</c>.</summary>
    public interface IAvatarService
    {
        /// <summary>Valida, recorta em quadrado e grava a nova foto do usuário; a anterior é removida do storage.</summary>
        /// <returns>URL pré-assinada da nova foto.</returns>
        Task<Result<PressignedURL>> SetAsync(string userId, IFormFile file, CancellationToken cancellationToken = default);

        /// <summary>Remove a foto do usuário, que volta a ser exibido com as iniciais. Não faz nada se ele não tiver foto.</summary>
        Task<Result> RemoveAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>URL pré-assinada nova da foto do usuário, ou null se ele não existir ou não tiver foto.</summary>
        Task<PressignedURL?> GetURLAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>URL pré-assinada para uma chave de foto já lida do banco, ou null quando não há foto.</summary>
        PressignedURL? ToURL(string? avatarKey);
    }
}
