using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class UserAdminService : IUserAdminService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        private readonly string? _masterUserName;

        public UserAdminService(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, IConfiguration configuration)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _masterUserName = configuration["Admin:UserName"];
        }

        /// <summary>O administrador principal é o usuário configurado em Admin:UserName (o criado pelo AdminSeeder).</summary>
        private bool IsMaster(ApplicationUser user) =>
            !string.IsNullOrWhiteSpace(_masterUserName)
            && string.Equals(user.UserName, _masterUserName, StringComparison.OrdinalIgnoreCase);

        public async Task<IReadOnlyList<UserSummaryDTO>> ListUsers(CancellationToken cancellationToken = default)
        {
            HashSet<string> adminIds = (await _userManager.GetUsersInRoleAsync(AppRoles.Admin)).Select(u => u.Id).ToHashSet();

            List<ApplicationUser> users = await _userManager.Users.OrderBy(u => u.UserName).ToListAsync(cancellationToken);

            return [.. users.Select(u => new UserSummaryDTO { Id = u.Id, UserName = u.UserName ?? string.Empty, IsAdmin = adminIds.Contains(u.Id), IsMaster = IsMaster(u) })];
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

            if (IsMaster(user))
                return Result.Fail("O administrador principal não pode ser rebaixado.");

            if (!await _userManager.IsInRoleAsync(user, AppRoles.Admin))
                return Result.Ok();

            // Sem administrador principal configurado, ainda assim nunca se remove o último admin.
            if ((await _userManager.GetUsersInRoleAsync(AppRoles.Admin)).Count <= 1)
                return Result.Fail("Não é possível rebaixar o único administrador.");

            IdentityResult result = await _userManager.RemoveFromRoleAsync(user, AppRoles.Admin);
            return result.Succeeded ? Result.Ok() : Result.Fail(result.Errors.Select(e => e.Description));
        }
    }
}
