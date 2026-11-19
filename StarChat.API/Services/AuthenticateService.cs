using Microsoft.AspNetCore.Identity;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class AuthenticateService : IAuthenticateService
    {
        public const string BannedMessage = "Esta conta foi banida pelo administrador.";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public AuthenticateService(UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager)
        {
            _signInManager = signInManager;
            _userManager = userManager;
        }

        public async Task<Result<ApplicationUser>> Authenticate(string userName, string password)
        {
            try
            {
                var result = await _signInManager.PasswordSignInAsync(userName, password, false, lockoutOnFailure: true);

                if (result.Succeeded)
                {
                    var user = await _userManager.FindByNameAsync(userName);
                    return Result<ApplicationUser>.Ok(user!);
                }

                // Só revela o banimento a quem acerta a senha, para não confirmar que um nome existe.
                if (result.IsLockedOut)
                {
                    var locked = await _userManager.FindByNameAsync(userName);
                    if (locked != null && UserAdminService.IsBanned(locked) && await _userManager.CheckPasswordAsync(locked, password))
                        return Result<ApplicationUser>.Fail(BannedMessage);
                }

                return Result<ApplicationUser>.Fail("Usuário ou senha inválidos");
            } catch
            {
                return Result<ApplicationUser>.Fail("Ocorreu um erro na conexão com o servidor");
            }
        }
        public async Task<Result> RegisterUser(string userName, string password, string? displayName = null)
        {
            string shownName = UserNameRules.Normalize(displayName);
            if (shownName.Length == 0)
                shownName = userName;

            if (shownName.Length > UserNameRules.MaxLength)
                return Result.Fail(UserNameRules.DisplayNameMaxLengthError);

            if (await UserProfileUpdater.IsDisplayNameTaken(_userManager, shownName, null))
                return Result.Fail(UserProfileUpdater.DisplayNameTakenError);

            var applicationUser = new ApplicationUser
            {
                UserName = userName,
                DisplayName = shownName,
            };

            // O índice único barra um cadastro simultâneo com o mesmo nome que passou pela checagem acima.
            return await UserProfileUpdater.SaveHandlingDisplayNameConflict(_userManager, shownName, null,
                () => _userManager.CreateAsync(applicationUser, password));
        }

        public async Task<Result<ApplicationUser>> UpdateProfile(string userId, string newUserName, string newDisplayName)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return Result<ApplicationUser>.Fail("Usuário não encontrado");

            Result result = await UserProfileUpdater.Apply(_userManager, user, newUserName, newDisplayName);
            return result.Success ? Result<ApplicationUser>.Ok(user) : Result<ApplicationUser>.Fail(result.Errors);
        }

        public Task<ApplicationUser?> GetUser(string userId) => _userManager.FindByIdAsync(userId);

        public Task<IList<string>?> GetRoles(string userId) => GetRoles(userId, null);

        public Task<IList<string>?> GetSessionRoles(string userId, long sessionVersion) => GetRoles(userId, sessionVersion);

        private async Task<IList<string>?> GetRoles(string userId, long? sessionVersion)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            return user == null || UserAdminService.IsBanned(user) ||
                (sessionVersion.HasValue && user.SessionVersion != sessionVersion)
                ? null : await _userManager.GetRolesAsync(user);
        }

        public Task<IList<string>> GetRoles(ApplicationUser user) => _userManager.GetRolesAsync(user);
    }
}
