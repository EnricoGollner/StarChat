using Microsoft.AspNetCore.Identity;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Data;

namespace StarChat.API.Extensions
{
    /// <summary>
    /// Garante os papéis Admin e MasterAdmin e, quando configurado (Admin:UserName e Admin:Password), cria o administrador principal.
    /// A configuração só vale enquanto não existir um MasterAdmin: depois disso o principal é identificado pelo papel (e não pelo nome),
    /// então ele pode trocar de nome e uma mudança em Admin:UserName é ignorada.
    /// Um usuário existente com esse nome apenas recebe os papéis; a senha dele nunca é alterada.
    /// </summary>
    public static class AdminSeeder
    {
        public static async Task EnsureAdminAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
        {
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

            foreach (string role in new[] { AppRoles.Admin, AppRoles.MasterAdmin })
            {
                if (!await roleManager.RoleExistsAsync(role))
                    await roleManager.CreateAsync(new IdentityRole(role));
            }

            if ((await userManager.GetUsersInRoleAsync(AppRoles.MasterAdmin)).Count > 0)
                return;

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

                // O índice único do nome de exibição faria a criação lançar exceção e derrubar a inicialização.
                if (await UserProfileUpdater.IsDisplayNameTaken(userManager, userName, null))
                {
                    logger.LogError("Não foi possível criar o administrador: {Error}", UserProfileUpdater.DisplayNameTakenError);
                    return;
                }

                user = new ApplicationUser { UserName = userName, DisplayName = userName };
                IdentityResult created = await userManager.CreateAsync(user, password);

                if (!created.Succeeded)
                {
                    logger.LogError("Não foi possível criar o administrador: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                    return;
                }

                logger.LogInformation("Administrador principal '{UserName}' criado.", userName);
            }

            foreach (string role in new[] { AppRoles.Admin, AppRoles.MasterAdmin })
            {
                if (!await userManager.IsInRoleAsync(user, role))
                    await userManager.AddToRoleAsync(user, role);
            }
        }
    }
}
