using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace StarChat.API.Services
{
    public class PasswordResetService(
        UserManager<ApplicationUser> userManager,
        AppDBContext db,
        IRefreshTokenService refreshTokens,
        IConfiguration configuration,
        TimeProvider time) : IPasswordResetService
    {
        public const string InvalidLinkMessage = "Link de redefinição inválido ou expirado.";
        public const int DefaultExpirationMinutes = 30;

        private TimeSpan Lifetime
        {
            get
            {
                int minutes = configuration.GetValue("PasswordReset:ExpirationMinutes", DefaultExpirationMinutes);
                return TimeSpan.FromMinutes(minutes > 0 ? minutes : DefaultExpirationMinutes);
            }
        }

        public async Task<Result<long>> SetPasswordByMasterAsync(
            string actorId,
            string targetUserId,
            string newPassword,
            CancellationToken cancellationToken = default)
        {
            (ApplicationUser? target, Result? denied) = await ValidateMasterTargetAsync(actorId, targetUserId, rejectBanned: false);
            if (denied != null)
                return Result<long>.Fail(denied.Errors);

            Result applyResult = await ApplyNewPasswordAsync(target!, newPassword, clearBan: false, cancellationToken);
            if (!applyResult.Success)
                return Result<long>.Fail(applyResult.Errors);

            return Result<long>.Ok(target!.SessionVersion);
        }

        public async Task<Result<PasswordResetLinkDTO>> CreateResetLinkAsync(
            string actorId,
            string targetUserId,
            CancellationToken cancellationToken = default)
        {
            (ApplicationUser? target, Result? denied) = await ValidateMasterTargetAsync(actorId, targetUserId, rejectBanned: true);
            if (denied != null)
                return Result<PasswordResetLinkDTO>.Fail(denied.Errors);

            DateTime now = time.GetUtcNow().UtcDateTime;

            // Invalida links anteriores ainda não usados para manter apenas o mais recente ativo.
            await db.PasswordResetTokens
                .Where(t => t.UserId == target!.Id && t.UsedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

            string token = Generate();
            DateTime expiresAt = now + Lifetime;

            db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = target!.Id,
                TokenHash = Hash(token),
                CreatedAt = now,
                ExpiresAt = expiresAt,
            });
            await db.SaveChangesAsync(cancellationToken);

            return Result<PasswordResetLinkDTO>.Ok(new PasswordResetLinkDTO
            {
                Token = token,
                ExpiresAt = expiresAt,
            });
        }

        public async Task<Result> CompleteResetAsync(
            string userName,
            string token,
            string newPassword,
            CancellationToken cancellationToken = default)
        {
            string normalizedInput = UserNameRules.Normalize(userName);
            if (string.IsNullOrEmpty(normalizedInput) || string.IsNullOrWhiteSpace(token))
                return Result.Fail(InvalidLinkMessage);

            DateTime now = time.GetUtcNow().UtcDateTime;
            string hash = Hash(token.Trim());

            PasswordResetToken? stored = await db.PasswordResetTokens
                .AsNoTracking()
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == hash && t.UsedAt == null && t.ExpiresAt > now, cancellationToken);

            if (stored == null)
                return Result.Fail(InvalidLinkMessage);

            string? expectedNormalized = userManager.NormalizeName(normalizedInput);
            if (!string.Equals(stored.User.NormalizedUserName, expectedNormalized, StringComparison.Ordinal)
                || UserAdminService.IsBanned(stored.User))
                return Result.Fail(InvalidLinkMessage);

            ApplicationUser? user = await userManager.FindByIdAsync(stored.UserId);
            if (user == null || UserAdminService.IsBanned(user))
                return Result.Fail(InvalidLinkMessage);

            // Valida a nova senha antes de consumir o token de uso único, para erros de digitação não queimarem o link.
            Result passwordValidation = await ValidatePasswordAsync(user, newPassword);
            if (!passwordValidation.Success)
                return passwordValidation;

            // Reivindicação atômica: garante uso único mesmo em requisições simultâneas.
            int claimed = await db.PasswordResetTokens
                .Where(t => t.Id == stored.Id && t.UsedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

            if (claimed == 0)
                return Result.Fail(InvalidLinkMessage);

            Result applyResult = await ApplyNewPasswordAsync(user, newPassword, clearBan: false, cancellationToken);
            if (!applyResult.Success)
                return applyResult;

            return Result.Ok();
        }

        public async Task<Result<string>> ResetMasterPasswordAsync(string newPassword, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(newPassword))
                return Result<string>.Fail("A nova senha é obrigatória.");

            IList<ApplicationUser> masters = await userManager.GetUsersInRoleAsync(AppRoles.MasterAdmin);
            ApplicationUser? master = masters.FirstOrDefault();
            if (master == null)
                return Result<string>.Fail("Nenhum administrador principal encontrado no banco de dados.");

            Result applyResult = await ApplyNewPasswordAsync(master, newPassword, clearBan: true, cancellationToken);
            if (!applyResult.Success)
                return Result<string>.Fail(applyResult.Errors);

            return Result<string>.Ok(master.UserName ?? master.DisplayName);
        }

        private async Task<(ApplicationUser? Target, Result? Denied)> ValidateMasterTargetAsync(
            string actorId,
            string targetUserId,
            bool rejectBanned)
        {
            ApplicationUser? actor = await userManager.FindByIdAsync(actorId);
            if (actor == null || !await userManager.IsInRoleAsync(actor, AppRoles.MasterAdmin))
                return (null, Result.Fail("Somente o administrador principal pode executar esta ação."));

            ApplicationUser? target = await userManager.FindByIdAsync(targetUserId);
            if (target == null)
                return (null, Result.Fail("Usuário não encontrado."));

            if (target.Id == actorId)
                return (null, Result.Fail("Você não pode fazer isso com a sua própria conta."));

            if (await userManager.IsInRoleAsync(target, AppRoles.MasterAdmin))
                return (null, Result.Fail("O administrador principal não pode ser alterado."));

            if (rejectBanned && UserAdminService.IsBanned(target))
                return (null, Result.Fail("Não é possível gerar link de redefinição para um usuário banido."));

            return (target, null);
        }

        private async Task<Result> ValidatePasswordAsync(ApplicationUser user, string newPassword)
        {
            List<string> errors = [];
            foreach (IPasswordValidator<ApplicationUser> validator in userManager.PasswordValidators)
            {
                IdentityResult result = await validator.ValidateAsync(userManager, user, newPassword);
                if (!result.Succeeded)
                    errors.AddRange(result.Errors.Select(e => e.Description));
            }

            return errors.Count == 0 ? Result.Ok() : Result.Fail(errors);
        }

        private async Task<Result> ApplyNewPasswordAsync(
            ApplicationUser user,
            string newPassword,
            bool clearBan,
            CancellationToken cancellationToken)
        {
            string resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
            IdentityResult resetResult = await userManager.ResetPasswordAsync(user, resetToken, newPassword);
            if (!resetResult.Succeeded)
                return Result.Fail(resetResult.Errors.Select(e => e.Description));

            // Derruba sessões ativas e limpa bloqueios temporários de tentativas de login (preservando banimento, salvo emergência).
            user.SessionVersion++;
            if (clearBan || !UserAdminService.IsBanned(user))
            {
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
            }

            IdentityResult updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
                return Result.Fail(updateResult.Errors.Select(e => e.Description));

            await refreshTokens.RevokeAll(user.Id);

            DateTime now = time.GetUtcNow().UtcDateTime;
            await db.PasswordResetTokens
                .Where(t => t.UserId == user.Id && t.UsedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now), cancellationToken);

            return Result.Ok();
        }

        private static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
