using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Entities;
using StarChat.Data;
using System.Text.RegularExpressions;

namespace StarChat.API.Services
{
    public partial class ProfileCardService(AppDBContext context, IFileStorageService storage, IAvatarService avatars, ILogger<ProfileCardService> logger) : IProfileCardService
    {
        private const string ContentType = "image/jpeg";

        public async Task<ProfileCardDTO?> GetAsync(string userId, CancellationToken cancellationToken = default)
        {
            var user = await context.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.Id, u.DisplayName, u.AvatarKey, u.BannerKey, u.AccentColor })
                .FirstOrDefaultAsync(cancellationToken);

            return user == null ? null : new ProfileCardDTO
            {
                Id = user.Id,
                DisplayName = user.DisplayName,
                Avatar = avatars.ToURL(user.AvatarKey),
                Banner = user.BannerKey == null ? null : storage.GeneratePreSignedURL(user.BannerKey),
                AccentColor = user.AccentColor,
            };
        }

        public async Task<Result<PressignedURL>> SetBannerAsync(string userId, IFormFile file, CancellationToken cancellationToken = default)
        {
            if (file.Length <= 0 || file.Length > AttachmentRules.MaxAvatarSizeBytes)
                return Result<PressignedURL>.Fail($"A imagem precisa ter entre 1 byte e {AttachmentRules.MaxAvatarSizeBytes / (1024 * 1024)} MB.");

            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result<PressignedURL>.Fail(AvatarService.UserNotFoundMessage);

            byte[] content;
            await using (Stream source = file.OpenReadStream())
            using (var buffer = new MemoryStream())
            {
                await source.CopyToAsync(buffer, cancellationToken);
                content = buffer.ToArray();
            }

            string? validationError = FileValidator.ValidateAvatar(file.FileName, file.ContentType, content);
            if (validationError != null)
                return Result<PressignedURL>.Fail(validationError.Replace("foto", "imagem"));

            string? newKey = null;
            try
            {
                using MemoryStream banner = Compressor.CropCover(content, AttachmentRules.BannerWidth, AttachmentRules.BannerHeight);
                newKey = await storage.UploadFileAsync(banner, "banner.jpg", ContentType, cancellationToken);

                string? previousKey = user.BannerKey;
                user.BannerKey = newKey;
                await context.SaveChangesAsync(cancellationToken);

                await DeleteQuietly(previousKey);
                return Result<PressignedURL>.Ok(storage.GeneratePreSignedURL(newKey));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falha ao salvar a capa de perfil do usuário {UserId}.", userId);
                await DeleteQuietly(newKey);
                return Result<PressignedURL>.Fail("Não foi possível salvar a imagem.");
            }
        }

        public async Task<Result> RemoveBannerAsync(string userId, CancellationToken cancellationToken = default)
        {
            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result.Fail(AvatarService.UserNotFoundMessage);

            string? previousKey = user.BannerKey;
            if (previousKey == null)
                return Result.Ok();

            user.BannerKey = null;
            await context.SaveChangesAsync(cancellationToken);
            await DeleteQuietly(previousKey);
            return Result.Ok();
        }

        public async Task<Result> SetAccentColorAsync(string userId, string? color, CancellationToken cancellationToken = default)
        {
            if (color != null && !AccentColorRegex().IsMatch(color))
                return Result.Fail("A cor precisa estar no formato #RRGGBB.");

            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result.Fail(AvatarService.UserNotFoundMessage);

            user.AccentColor = color?.ToUpperInvariant();
            await context.SaveChangesAsync(cancellationToken);
            return Result.Ok();
        }

        public async Task<AppAppearanceDTO?> GetAppearanceAsync(string userId, CancellationToken cancellationToken = default) =>
            await context.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new AppAppearanceDTO { Theme = u.AppTheme, Accent = u.AppAccentColor })
                .FirstOrDefaultAsync(cancellationToken);

        public async Task<Result> SetAppearanceAsync(string userId, AppAppearanceDTO appearance, CancellationToken cancellationToken = default)
        {
            if (appearance.Theme is { } theme && !Enum.IsDefined(theme))
                return Result.Fail("Tema inválido.");

            if (appearance.Accent != null && !AccentColorRegex().IsMatch(appearance.Accent))
                return Result.Fail("A cor precisa estar no formato #RRGGBB.");

            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result.Fail(AvatarService.UserNotFoundMessage);

            user.AppTheme = appearance.Theme;
            user.AppAccentColor = appearance.Accent?.ToUpperInvariant();
            await context.SaveChangesAsync(cancellationToken);
            return Result.Ok();
        }

        [GeneratedRegex(UpdateAccentColorDTO.Pattern)]
        private static partial Regex AccentColorRegex();

        /// <summary>Remove a chave do storage sem propagar falhas: o que sobrar é apagado pela manutenção de arquivos órfãos.</summary>
        private async Task DeleteQuietly(string? key)
        {
            if (key == null)
                return;

            try
            {
                await storage.DeleteFileAsync(key, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falha ao remover do storage a capa de perfil {StorageKey}.", key);
            }
        }
    }
}
