using Microsoft.AspNetCore.Identity;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Data;

namespace StarChat.API.Services
{
    public class AuthenticateService : IAuthenticateService
    {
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
                var result = await _signInManager.PasswordSignInAsync(userName, password, false, lockoutOnFailure: false);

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
        public async Task<Result<string>> RegisterUser(string userName, string password)
        {
            var applicationUser = new ApplicationUser
            {
                UserName = userName,
            };

            var result = await _userManager.CreateAsync(applicationUser, password);

            if (result.Succeeded)
            {
                return Result<string>.Ok();
            }

            var errors = result.Errors.Select(e => e.Description);
            return Result<string>.Fail(errors);
        }

        public async Task Logout()
        {
            await _signInManager.SignOutAsync();
        }
    }
}
