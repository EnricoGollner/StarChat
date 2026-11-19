using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;

namespace StarChat.API.Utils
{
    /// <summary>Regras comuns de nome de login e nome de exibição, usadas no cadastro, na edição do perfil e na edição pelo administrador.</summary>
    public static class UserProfileUpdater
    {
        public const string DisplayNameTakenError = "Já existe um usuário com esse nome de exibição.";

        /// <summary>Indica se algum outro usuário já usa o nome de exibição (sem diferenciar maiúsculas).</summary>
        public static Task<bool> IsDisplayNameTaken(UserManager<ApplicationUser> userManager, string displayName, string? exceptUserId)
        {
            string normalized = ApplicationUser.NormalizeDisplayName(displayName);
            return userManager.Users.AnyAsync(u => u.Id != exceptUserId && u.NormalizedDisplayName == normalized);
        }

        /// <summary>
        /// Executa a gravação do usuário e converte a violação do índice único do nome de exibição
        /// (outro usuário gravou o mesmo nome entre a checagem e a gravação) em <see cref="DisplayNameTakenError"/>.
        /// Outras falhas de banco são relançadas.
        /// </summary>
        public static async Task<Result> SaveHandlingDisplayNameConflict(UserManager<ApplicationUser> userManager, string displayName, string? exceptUserId, Func<Task<IdentityResult>> save)
        {
            IdentityResult result;
            try
            {
                result = await save();
            }
            catch (DbUpdateException)
            {
                if (await IsDisplayNameTaken(userManager, displayName, exceptUserId))
                    return Result.Fail(DisplayNameTakenError);
                throw;
            }

            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }

        /// <summary>Valida e aplica o novo login e o novo nome de exibição ao usuário. Não altera nada se algo for inválido.</summary>
        public static async Task<Result> Apply(UserManager<ApplicationUser> userManager, ApplicationUser user, string newUserName, string newDisplayName)
        {
            string userName = UserNameRules.Normalize(newUserName);
            string displayName = UserNameRules.Normalize(newDisplayName);

            if (userName.Length == 0)
                return Result.Fail("O nome de usuário é obrigatório");
            if (userName.Length > UserNameRules.MaxLength)
                return Result.Fail(UserNameRules.MaxLengthError);
            if (displayName.Length == 0)
                return Result.Fail("O nome de exibição é obrigatório");
            if (displayName.Length > UserNameRules.MaxLength)
                return Result.Fail(UserNameRules.DisplayNameMaxLengthError);

            if (displayName != user.DisplayName && await IsDisplayNameTaken(userManager, displayName, user.Id))
                return Result.Fail(DisplayNameTakenError);

            user.DisplayName = displayName;

            return await SaveHandlingDisplayNameConflict(userManager, displayName, user.Id, () => user.UserName == userName
                ? userManager.UpdateAsync(user)
                : userManager.SetUserNameAsync(user, userName));
        }
    }
}
