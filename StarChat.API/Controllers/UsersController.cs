using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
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
    public class UsersController(IUserAdminService userAdmin, IPasswordResetService passwordReset) : ControllerBase
    {
        [HttpGet]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            var users = await userAdmin.ListUsers(cancellationToken);
            return Ok(new APIResponse<IReadOnlyList<UserSummaryDTO>> { Message = "Sucesso", Data = users });
        }

        /// <summary>Resumo de um usuário (perfil e banimento). 404 se ele não existir (por exemplo, foi excluído).</summary>
        [HttpGet("{id}")]
        public async Task<IActionResult> Get(string id)
        {
            UserSummaryDTO? user = await userAdmin.GetUser(id);
            if (user == null)
                return NotFound(APIResponse<UserSummaryDTO>.Fail("Usuário não encontrado."));

            return Ok(APIResponse<UserSummaryDTO>.Success(user));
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

        /// <summary>Troca o nome de usuário (login) e o nome de exibição de um usuário.</summary>
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(string id, [FromBody] UpdateUserDTO dto) =>
            ToResponse(await userAdmin.UpdateUser(CurrentUserId, id, dto.UserName, dto.DisplayName), "Erro ao alterar o usuário", "Usuário alterado");

        /// <summary>Bane o usuário.</summary>
        [HttpPut("{id}/ban")]
        public async Task<IActionResult> Ban(string id) =>
            ToResponse(await userAdmin.BanUser(CurrentUserId, id), "Erro ao banir usuário", "Usuário banido");

        /// <summary>Remove o banimento do usuário.</summary>
        [HttpDelete("{id}/ban")]
        public async Task<IActionResult> Unban(string id) =>
            ToResponse(await userAdmin.UnbanUser(CurrentUserId, id), "Erro ao remover o banimento", "Banimento removido");

        [HttpDelete("{id}/sessions")]
        public async Task<IActionResult> Disconnect(string id)
        {
            var result = await userAdmin.DisconnectUser(CurrentUserId, id);
            return result.Success
                ? Ok(APIResponse<long>.Success(result.Data))
                : BadRequest(new APIResponse<IReadOnlyList<string>> { Message = "Erro ao desconectar usuário", Data = result.Errors });
        }

        /// <summary>Exclui o usuário e as mensagens dele.</summary>
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
            ToResponse(await userAdmin.DeleteUser(CurrentUserId, id, cancellationToken), "Erro ao excluir usuário", "Usuário excluído");

        /// <summary>Remove a foto de perfil do usuário (moderação).</summary>
        [HttpDelete("{id}/avatar")]
        public async Task<IActionResult> RemoveAvatar(string id, CancellationToken cancellationToken) =>
            ToResponse(await userAdmin.RemoveAvatar(CurrentUserId, id, cancellationToken), "Erro ao remover a foto", "Foto removida");

        /// <summary>Altera diretamente a senha de um usuário e invalida as sessões ativas dele. Restrito ao administrador principal.</summary>
        [HttpPut("{id}/password")]
        [Authorize(Roles = AppRoles.MasterAdmin)]
        public async Task<IActionResult> ResetPassword(string id, [FromBody] AdminResetPasswordDTO dto, CancellationToken cancellationToken)
        {
            if (dto.NewPassword != dto.ConfirmPassword)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro de validação", Data = ["As senhas não conferem."] });

            var result = await passwordReset.SetPasswordByMasterAsync(CurrentUserId, id, dto.NewPassword, cancellationToken);
            return result.Success
                ? Ok(APIResponse<long>.Success(result.Data, message: "Senha alterada com sucesso."))
                : BadRequest(new APIResponse<IReadOnlyList<string>> { Message = "Erro ao alterar a senha", Data = result.Errors });
        }

        /// <summary>Gera um link de uso único para que o próprio usuário redefina sua senha. Restrito ao administrador principal.</summary>
        [HttpPost("{id}/password-reset-link")]
        [Authorize(Roles = AppRoles.MasterAdmin)]
        public async Task<IActionResult> CreatePasswordResetLink(string id, CancellationToken cancellationToken)
        {
            var result = await passwordReset.CreateResetLinkAsync(CurrentUserId, id, cancellationToken);
            return result.Success
                ? Ok(APIResponse<PasswordResetLinkDTO>.Success(result.Data!, message: "Link de redefinição gerado."))
                : BadRequest(new APIResponse<IReadOnlyList<string>> { Message = "Erro ao gerar link de redefinição", Data = result.Errors });
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        private IActionResult ToResponse(Result result, string errorMessage, string okMessage) =>
            result.Success
                ? Ok(new APIResponse<object> { Message = okMessage })
                : BadRequest(new APIResponse<List<string>> { Message = errorMessage, Data = result.Errors.ToList() });
    }
}
