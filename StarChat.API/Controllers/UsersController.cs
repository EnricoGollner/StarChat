using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.API.Controllers
{
    /// <summary>Gerenciamento de usuários. Restrito ao perfil de administrador.</summary>
    [Route("api/v1/users")]
    [ApiController]
    [Authorize(Roles = AppRoles.Admin)]
    public class UsersController(IUserAdminService userAdmin) : ControllerBase
    {
        [HttpGet]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            var users = await userAdmin.ListUsers(cancellationToken);
            return Ok(new APIResponse<IReadOnlyList<UserSummaryDTO>> { Message = "Sucesso", Data = users });
        }

        /// <summary>Concede o perfil de administrador a outro usuário.</summary>
        [HttpPut("{id}/admin")]
        public async Task<IActionResult> PromoteToAdmin(string id)
        {
            var result = await userAdmin.PromoteToAdmin(id);
            if (!result.Success)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro ao promover usuário", Data = result.Errors.ToList() });

            return Ok(new APIResponse<object> { Message = "Usuário promovido a administrador" });
        }

        /// <summary>Remove o perfil de administrador. Nunca vale para o administrador principal.</summary>
        [HttpDelete("{id}/admin")]
        public async Task<IActionResult> DemoteFromAdmin(string id)
        {
            var result = await userAdmin.DemoteFromAdmin(id);
            if (!result.Success)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro ao rebaixar usuário", Data = result.Errors.ToList() });

            return Ok(new APIResponse<object> { Message = "Perfil de administrador removido" });
        }
    }
}
