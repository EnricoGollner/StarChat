using Microsoft.AspNetCore.Identity;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Extensions
{
    /// <summary>
    /// Garante o papel Admin e, quando configurado (Admin:UserName e Admin:Password), o usuário administrador.
    /// Um usuário existente com esse nome apenas recebe o papel; a senha dele nunca é alterada.
    /// </summary>
    public static class AdminSeeder
    {
        public static async Task EnsureAdminAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
        {
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

            if (!await roleManager.RoleExistsAsync(AppRoles.Admin))
                await roleManager.CreateAsync(new IdentityRole(AppRoles.Admin));

            string? userName = configuration["Admin:UserName"];
            string? password = configuration["Admin:Password"];

            if (string.IsNullOrWhiteSpace(userName))
                return;

            ApplicationUser? user = await userManager.FindByNameAsync(userName);

            if (user == null)
            {
                if (string.IsNullOrEmpty(password))
                {
                    logger.LogWarning("Admin:UserName definido, mas Admin:Password está vazio: o administrador não foi criado.");
                    return;
                }

                user = new ApplicationUser { UserName = userName };
                IdentityResult created = await userManager.CreateAsync(user, password);

                if (!created.Succeeded)
                {
                    logger.LogError("Não foi possível criar o administrador: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                    return;
                }

                logger.LogInformation("Administrador '{UserName}' criado.", userName);
            }

            if (!await userManager.IsInRoleAsync(user, AppRoles.Admin))
                await userManager.AddToRoleAsync(user, AppRoles.Admin);
        }
    }
}
