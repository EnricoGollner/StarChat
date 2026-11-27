using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services.Interfaces
{
    public interface IStickerService
    {
        Task<IReadOnlyList<UserStickerDTO>> ListAsync(string userId, CancellationToken cancellationToken = default);
        Task<Result<UserStickerDTO>> ImportAsync(string userId, IFormFile file, string? name, CancellationToken cancellationToken = default);
        Task<Result<UserStickerDTO>> SetFavoriteAsync(string userId, long stickerId, bool favorite, CancellationToken cancellationToken = default);
        Task<Result> DeleteAsync(string userId, long stickerId, CancellationToken cancellationToken = default);
    }
}
