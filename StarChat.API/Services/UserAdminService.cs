using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class UserAdminService : IUserAdminService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ConversationService? _conversations;
        private readonly IAvatarService? _avatars;

        /// <summary>Data de fim do bloqueio usada para banir (na prática, para sempre); o bloqueio temporário por senha errada dura minutos.</summary>
        public static readonly DateTimeOffset BanEnd = new(9000, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public UserAdminService(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager,
            ConversationService? conversations = null, IAvatarService? avatars = null)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _conversations = conversations;
            _avatars = avatars;
        }

        /// <summary>Indica se o bloqueio da conta é um banimento (e não o bloqueio temporário por tentativas de login).</summary>
        public static bool IsBanned(ApplicationUser user) => user.LockoutEnd is { } end && end >= BanEnd.AddYears(-100);

        public async Task<IReadOnlyList<UserSummaryDTO>> ListUsers(CancellationToken cancellationToken = default)
        {
            HashSet<string> adminIds = (await _userManager.GetUsersInRoleAsync(AppRoles.Admin)).Select(u => u.Id).ToHashSet();
            HashSet<string> masterIds = (await _userManager.GetUsersInRoleAsync(AppRoles.MasterAdmin)).Select(u => u.Id).ToHashSet();

            List<ApplicationUser> users = await _userManager.Users.OrderBy(u => u.UserName).ToListAsync(cancellationToken);

            return [.. users.Select(u => new UserSummaryDTO { Id = u.Id, UserName = u.UserName ?? string.Empty, DisplayName = u.DisplayName, IsAdmin = adminIds.Contains(u.Id), IsMaster = masterIds.Contains(u.Id), IsBanned = IsBanned(u), Avatar = _avatars?.ToURL(u.AvatarKey) })];
        }

        public async Task<UserSummaryDTO?> GetUser(string userId)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return null;

            IList<string> roles = await _userManager.GetRolesAsync(user);
            return new UserSummaryDTO { Id = user.Id, UserName = user.UserName ?? string.Empty, DisplayName = user.DisplayName, IsAdmin = roles.Contains(AppRoles.Admin), IsMaster = roles.Contains(AppRoles.MasterAdmin), IsBanned = IsBanned(user), Avatar = _avatars?.ToURL(user.AvatarKey) };
        }

        public async Task<Result> PromoteToAdmin(string userId)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return Result.Fail("Usuário não encontrado.");

            if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
                return Result.Ok();

            if (!await _roleManager.RoleExistsAsync(AppRoles.Admin))
                await _roleManager.CreateAsync(new IdentityRole(AppRoles.Admin));

            IdentityResult result = await _userManager.AddToRoleAsync(user, AppRoles.Admin);
            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result> DemoteFromAdmin(string userId)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return Result.Fail("Usuário não encontrado.");

            if (await _userManager.IsInRoleAsync(user, AppRoles.MasterAdmin))
                return Result.Fail("O administrador principal não pode ser rebaixado.");

            if (!await _userManager.IsInRoleAsync(user, AppRoles.Admin))
                return Result.Ok();

            // Sem administrador principal, ainda assim nunca se remove o último admin.
            if ((await _userManager.GetUsersInRoleAsync(AppRoles.Admin)).Count <= 1)
                return Result.Fail("Não é possível rebaixar o único administrador.");

            IdentityResult result = await _userManager.RemoveFromRoleAsync(user, AppRoles.Admin);
            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result> UpdateUser(string actorId, string userId, string newUserName, string newDisplayName)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: true);
            if (denied != null)
                return denied;

            return await UserProfileUpdater.Apply(_userManager, user!, newUserName, newDisplayName);
        }

        public async Task<Result> BanUser(string actorId, string userId)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: false);
            if (denied != null)
                return denied;

            IdentityResult enabled = await _userManager.SetLockoutEnabledAsync(user!, true);
            if (!enabled.Succeeded)
                return Result.Fail(enabled.Errors.Select(e => e.Description));

            IdentityResult result = await _userManager.SetLockoutEndDateAsync(user!, BanEnd);
            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result> UnbanUser(string actorId, string userId)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: false);
            if (denied != null)
                return denied;

            IdentityResult result = await _userManager.SetLockoutEndDateAsync(user!, null);
            if (result.Succeeded)
                await _userManager.ResetAccessFailedCountAsync(user!);

            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result<long>> DisconnectUser(string actorId, string userId)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: false);
            if (denied != null)
                return Result<long>.Fail(denied.Errors);

            user!.SessionVersion++;
            IdentityResult result = await _userManager.UpdateAsync(user);
            return result.Succeeded
                ? Result<long>.Ok(user.SessionVersion)
                : Result<long>.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result> DeleteUser(string actorId, string userId, CancellationToken cancellationToken = default)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: false);
            if (denied != null)
                return denied;

            cancellationToken.ThrowIfCancellationRequested();
            // As salas do usuário mudam de dono antes da exclusão, que apagaria a referência ao dono.
            if (_conversations != null)
                await _conversations.HandOverRooms(user!.Id, cancellationToken);
            IdentityResult result = await _userManager.DeleteAsync(user!);
            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        public async Task<Result> RemoveAvatar(string actorId, string userId, CancellationToken cancellationToken = default)
        {
            (ApplicationUser? user, Result? denied) = await FindTarget(actorId, userId, allowSelf: true);
            if (denied != null)
                return denied;

            return _avatars == null ? Result.Fail("Fotos de perfil indisponíveis.") : await _avatars.RemoveAsync(user!.Id, cancellationToken);
        }

        /// <summary>
        /// Localiza o usuário alvo e aplica as regras de hierarquia: o principal só é alterado por ele mesmo (e nunca banido/excluído),
        /// outros administradores só pelo principal, e ninguém bane ou exclui a si mesmo.
        /// </summary>
        private async Task<(ApplicationUser? User, Result? Denied)> FindTarget(string actorId, string userId, bool allowSelf)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return (null, Result.Fail("Usuário não encontrado."));

            bool self = user.Id == actorId;
            if (self && !allowSelf)
                return (null, Result.Fail("Você não pode fazer isso com a sua própria conta."));

            if (self)
                return (user, null);

            if (await _userManager.IsInRoleAsync(user, AppRoles.MasterAdmin))
                return (null, Result.Fail("O administrador principal não pode ser alterado."));

            if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
            {
                ApplicationUser? actor = await _userManager.FindByIdAsync(actorId);
                if (actor == null || !await _userManager.IsInRoleAsync(actor, AppRoles.MasterAdmin))
                    return (null, Result.Fail("Somente o administrador principal pode alterar outro administrador."));
            }

            return (user, null);
        }
    }
}
