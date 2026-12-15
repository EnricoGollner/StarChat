using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Entities;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    /// <summary>Foto de perfil: o próprio usuário envia ou remove a sua, e qualquer usuário autenticado obtém a URL da foto de outro.</summary>
    [Route("api/v1/profile")]
    [ApiController]
    [Authorize]
    public class ProfileController(IAvatarService avatars) : ControllerBase
    {
        /// <summary>Envia ou troca a foto de perfil do usuário autenticado (JPEG, JFIF ou PNG, até 5 MB).</summary>
        [HttpPut("avatar")]
        [EnableRateLimiting("auth")]
        [RequestSizeLimit(AttachmentRules.MaxAvatarSizeBytes + 64 * 1024)]
        public async Task<ActionResult<APIResponse<PressignedURL>>> SetAvatar([FromForm] IFormFile? file, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<PressignedURL>.Fail("Usuário não autenticado."));

            if (file == null)
                return BadRequest(APIResponse<PressignedURL>.Fail("Selecione uma foto."));

            Result<PressignedURL> result = await avatars.SetAsync(CurrentUserId, file, cancellationToken);
            return result.Success
                ? Ok(APIResponse<PressignedURL>.Success(result.Data!, message: "Foto de perfil atualizada."))
                : BadRequest(APIResponse<PressignedURL>.Fail(result.Errors[0]));
        }

        /// <summary>Remove a foto de perfil do usuário autenticado.</summary>
        [HttpDelete("avatar")]
        public async Task<IActionResult> RemoveAvatar(CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            Result result = await avatars.RemoveAsync(CurrentUserId, cancellationToken);
            return result.Success ? NoContent() : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
        }

        /// <summary>URL pré-assinada nova da foto de um usuário, para renovar uma que venceu. 404 quando ele não tem foto.</summary>
        [HttpGet("{userId}/avatar")]
        public async Task<ActionResult<APIResponse<PressignedURL>>> GetAvatar(string userId, CancellationToken cancellationToken)
        {
            PressignedURL? url = await avatars.GetURLAsync(userId, cancellationToken);
            return url == null
                ? NotFound(APIResponse<PressignedURL>.Fail(AvatarService.NoAvatarMessage))
                : Ok(APIResponse<PressignedURL>.Success(url));
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }
}
