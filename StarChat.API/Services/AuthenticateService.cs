using Microsoft.AspNetCore.Identity;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class AuthenticateService : IAuthenticateService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly string? _masterUserName;

        public AuthenticateService(UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager, IConfiguration configuration)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _masterUserName = configuration["Admin:UserName"];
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

                return Result<ApplicationUser>.Fail("Usuário ou senha inválidos");
            } catch
            {
                return Result<ApplicationUser>.Fail("Ocorreu um erro na conexão com o servidor");
            }
        }
        public async Task<Result> RegisterUser(string userName, string password)
        {
            var applicationUser = new ApplicationUser
            {
                UserName = userName,
            };

            var result = await _userManager.CreateAsync(applicationUser, password);

            if (result.Succeeded)
            {
                return Result.Ok();
            }

            var errors = result.Errors.Select(e => e.Description);
            return Result.Fail(errors);
        }

        public async Task<Result<ApplicationUser>> ChangeUserName(string userId, string newUserName)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return Result<ApplicationUser>.Fail("Usuário não encontrado");

            if (!string.IsNullOrWhiteSpace(_masterUserName) && string.Equals(user.UserName, _masterUserName, StringComparison.OrdinalIgnoreCase))
                return Result<ApplicationUser>.Fail("O nome do administrador principal é definido na configuração (Admin:UserName) e não pode ser alterado aqui");

            if (user.UserName == newUserName)
                return Result<ApplicationUser>.Ok(user);

            IdentityResult result = await _userManager.SetUserNameAsync(user, newUserName);
            if (!result.Succeeded)
                return Result<ApplicationUser>.Fail(result.Errors.Select(e => e.Description));

            return Result<ApplicationUser>.Ok(user);
        }

        public Task<ApplicationUser?> GetUser(string userId) => _userManager.FindByIdAsync(userId);

        public async Task<IList<string>?> GetRoles(string userId)
        {
            ApplicationUser? user = await _userManager.FindByIdAsync(userId);
            return user == null ? null : await _userManager.GetRolesAsync(user);
        }

        public Task<IList<string>> GetRoles(ApplicationUser user) => _userManager.GetRolesAsync(user);

        public async Task Logout()
        {
            await _signInManager.SignOutAsync();
        }
    }
}
