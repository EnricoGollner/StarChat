using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Entities;

namespace StarChat.API.Services.Interfaces
{
    /// <summary>Capa e cor de destaque do perfil dos usuários, e o cartão de perfil que as reúne com a foto.</summary>
    public interface IProfileCardService
    {
        /// <summary>Dados do cartão de perfil, ou null se o usuário não existir.</summary>
        Task<ProfileCardDTO?> GetAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>Valida, recorta e grava a nova capa; a anterior é removida do storage.</summary>
        Task<Result<PressignedURL>> SetBannerAsync(string userId, IFormFile file, CancellationToken cancellationToken = default);

        Task<Result> RemoveBannerAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>Define a cor de destaque (#RRGGBB); null remove a cor.</summary>
        Task<Result> SetAccentColorAsync(string userId, string? color, CancellationToken cancellationToken = default);
    }
}
