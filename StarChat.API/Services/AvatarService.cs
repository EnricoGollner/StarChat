using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class AvatarService(AppDBContext context, IFileStorageService storage, ILogger<AvatarService> logger) : IAvatarService
    {
        public const string UserNotFoundMessage = "Usuário não encontrado.";
        public const string NoAvatarMessage = "O usuário não tem foto de perfil.";
        public const string ContentType = "image/jpeg";

        public async Task<Result<PressignedURL>> SetAsync(string userId, IFormFile file, CancellationToken cancellationToken = default)
        {
            if (file.Length <= 0 || file.Length > AttachmentRules.MaxAvatarSizeBytes)
                return Result<PressignedURL>.Fail($"A foto precisa ter entre 1 byte e {AttachmentRules.MaxAvatarSizeBytes / (1024 * 1024)} MB.");

            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result<PressignedURL>.Fail(UserNotFoundMessage);

            byte[] content;
            await using (Stream source = file.OpenReadStream())
            using (var buffer = new MemoryStream())
            {
                await source.CopyToAsync(buffer, cancellationToken);
                content = buffer.ToArray();
            }

            string? validationError = FileValidator.ValidateAvatar(file.FileName, file.ContentType, content);
            if (validationError != null)
                return Result<PressignedURL>.Fail(validationError);

            string? newKey = null;
            try
            {
                using MemoryStream avatar = Compressor.CropSquare(content, AttachmentRules.AvatarSize);
                newKey = await storage.UploadFileAsync(avatar, "avatar.jpg", ContentType, cancellationToken);

                string? previousKey = user.AvatarKey;
                user.AvatarKey = newKey;
                await context.SaveChangesAsync(cancellationToken);

                await DeleteQuietly(previousKey);
                return Result<PressignedURL>.Ok(storage.GeneratePreSignedURL(newKey));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falha ao salvar a foto de perfil do usuário {UserId}.", userId);
                await DeleteQuietly(newKey);
                return Result<PressignedURL>.Fail("Não foi possível salvar a foto.");
            }
        }

        public async Task<Result> RemoveAsync(string userId, CancellationToken cancellationToken = default)
        {
            ApplicationUser? user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (user == null)
                return Result.Fail(UserNotFoundMessage);

            string? previousKey = user.AvatarKey;
            if (previousKey == null)
                return Result.Ok();

            user.AvatarKey = null;
            await context.SaveChangesAsync(cancellationToken);
            await DeleteQuietly(previousKey);
            return Result.Ok();
        }

        public async Task<PressignedURL?> GetURLAsync(string userId, CancellationToken cancellationToken = default) =>
            ToURL(await context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.AvatarKey).FirstOrDefaultAsync(cancellationToken));

        public PressignedURL? ToURL(string? avatarKey) => avatarKey == null ? null : storage.GeneratePreSignedURL(avatarKey);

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
                logger.LogError(exception, "Falha ao remover do storage a foto de perfil {StorageKey}.", key);
            }
        }
    }
}
