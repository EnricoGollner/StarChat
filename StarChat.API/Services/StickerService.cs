using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services
{
    public class StickerService(AppDBContext context, IFileStorageService storage, ILogger<StickerService> logger) : IStickerService
    {
        public const string NotFoundMessage = "Figurinha não encontrada.";

        public async Task<IReadOnlyList<UserStickerDTO>> ListAsync(string userId, CancellationToken cancellationToken = default)
        {
            List<UserSticker> stickers = await context.UserStickers
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.CreatedAt)
                .ThenByDescending(s => s.Id)
                .ToListAsync(cancellationToken);

            return stickers.Select(ToDto).ToList();
        }

        public async Task<Result<UserStickerDTO>> ImportAsync(
            string userId,
            IFormFile file,
            string? name,
            CancellationToken cancellationToken = default)
        {
            int currentCount = await context.UserStickers
                .AsNoTracking()
                .CountAsync(s => s.UserId == userId, cancellationToken);

            if (currentCount >= AttachmentRules.MaxUserStickers)
                return Result<UserStickerDTO>.Fail($"Limite de {AttachmentRules.MaxUserStickers} figurinhas na coleção atingido.");

            string? validationError = await FileValidator.ValidateStickerAsync(file, cancellationToken);
            if (validationError != null)
                return Result<UserStickerDTO>.Fail(validationError);

            string stickerName = NormalizeName(name, file.FileName);
            string contentType = file.ContentType.ToLowerInvariant();
            string extension = contentType == "image/webp" ? ".webp" : ".png";

            string? storageKey = null;
            try
            {
                await using Stream source = file.OpenReadStream();
                using var buffer = new MemoryStream();
                await source.CopyToAsync(buffer, cancellationToken);
                buffer.Position = 0;

                storageKey = await storage.UploadFileAsync(buffer, stickerName + extension, contentType, cancellationToken);

                UserSticker sticker = new()
                {
                    UserId = userId,
                    Name = stickerName,
                    ContentType = contentType,
                    Size = buffer.Length,
                    StorageKey = storageKey,
                    Favorite = false,
                    CreatedAt = DateTime.UtcNow,
                };

                context.UserStickers.Add(sticker);
                await context.SaveChangesAsync(cancellationToken);

                return Result<UserStickerDTO>.Ok(ToDto(sticker));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falha ao importar figurinha para o usuário {UserId}.", userId);

                if (storageKey != null)
                {
                    try
                    {
                        await storage.DeleteFileAsync(storageKey, CancellationToken.None);
                    }
                    catch (Exception cleanupException)
                    {
                        logger.LogError(cleanupException, "Falha ao remover do storage a figurinha {StorageKey}.", storageKey);
                    }
                }

                return Result<UserStickerDTO>.Fail("Não foi possível salvar a figurinha.");
            }
        }

        public async Task<Result<UserStickerDTO>> SetFavoriteAsync(
            string userId,
            long stickerId,
            bool favorite,
            CancellationToken cancellationToken = default)
        {
            UserSticker? sticker = await context.UserStickers
                .FirstOrDefaultAsync(s => s.Id == stickerId && s.UserId == userId, cancellationToken);

            if (sticker == null)
                return Result<UserStickerDTO>.Fail(NotFoundMessage);

            sticker.Favorite = favorite;
            await context.SaveChangesAsync(cancellationToken);

            return Result<UserStickerDTO>.Ok(ToDto(sticker));
        }

        public async Task<Result> DeleteAsync(string userId, long stickerId, CancellationToken cancellationToken = default)
        {
            UserSticker? sticker = await context.UserStickers
                .FirstOrDefaultAsync(s => s.Id == stickerId && s.UserId == userId, cancellationToken);

            if (sticker == null)
                return Result.Fail(NotFoundMessage);

            string storageKey = sticker.StorageKey;
            context.UserStickers.Remove(sticker);
            await context.SaveChangesAsync(cancellationToken);

            try
            {
                await storage.DeleteFileAsync(storageKey, CancellationToken.None);
            }
            catch (Exception cleanupException)
            {
                logger.LogError(cleanupException, "Falha ao remover do storage a figurinha {StorageKey}.", storageKey);
            }

            return Result.Ok();
        }

        private UserStickerDTO ToDto(UserSticker sticker) => new()
        {
            Id = sticker.Id,
            Name = sticker.Name,
            ContentType = sticker.ContentType,
            Size = sticker.Size,
            Favorite = sticker.Favorite,
            CreatedAt = sticker.CreatedAt,
            PresignedURL = storage.GeneratePreSignedURL(sticker.StorageKey)
        };

        private static string NormalizeName(string? name, string fileName)
        {
            string raw = string.IsNullOrWhiteSpace(name)
                ? Path.GetFileNameWithoutExtension(fileName)
                : name;

            string trimmed = raw.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return "Figurinha";

            return trimmed.Length > AttachmentRules.MaxStickerNameLength
                ? trimmed[..AttachmentRules.MaxStickerNameLength]
                : trimmed;
        }
    }
}
