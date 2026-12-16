using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;
using StarChat.Core.Entities;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    /// <summary>Foto de perfil: o próprio usuário envia ou remove a sua, e qualquer usuário autenticado obtém a URL da foto de outro.</summary>
    [Route("api/v1/profile")]
    [ApiController]
    [Authorize]
    public class ProfileController(IAvatarService avatars, IProfileCardService cards, AppDBContext context) : ControllerBase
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

        /// <summary>Cartão de perfil de um usuário: nome, foto, capa e cor de destaque.</summary>
        [HttpGet("{userId}")]
        public async Task<ActionResult<APIResponse<ProfileCardDTO>>> GetCard(string userId, CancellationToken cancellationToken)
        {
            ProfileCardDTO? card = await cards.GetAsync(userId, cancellationToken);
            return card == null
                ? NotFound(APIResponse<ProfileCardDTO>.Fail(AvatarService.UserNotFoundMessage))
                : Ok(APIResponse<ProfileCardDTO>.Success(card));
        }

        /// <summary>Envia ou troca a capa do perfil do usuário autenticado (JPEG, JFIF ou PNG, até 5 MB; recortada em 3:1).</summary>
        [HttpPut("banner")]
        [EnableRateLimiting("auth")]
        [RequestSizeLimit(AttachmentRules.MaxAvatarSizeBytes + 64 * 1024)]
        public async Task<ActionResult<APIResponse<PressignedURL>>> SetBanner([FromForm] IFormFile? file, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<PressignedURL>.Fail("Usuário não autenticado."));

            if (file == null)
                return BadRequest(APIResponse<PressignedURL>.Fail("Selecione uma imagem."));

            Result<PressignedURL> result = await cards.SetBannerAsync(CurrentUserId, file, cancellationToken);
            return result.Success
                ? Ok(APIResponse<PressignedURL>.Success(result.Data!, message: "Capa do perfil atualizada."))
                : BadRequest(APIResponse<PressignedURL>.Fail(result.Errors[0]));
        }

        /// <summary>Remove a capa do perfil do usuário autenticado.</summary>
        [HttpDelete("banner")]
        public async Task<IActionResult> RemoveBanner(CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            Result result = await cards.RemoveBannerAsync(CurrentUserId, cancellationToken);
            return result.Success ? NoContent() : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
        }

        /// <summary>Define (ou remove, com null) a cor de destaque do perfil do usuário autenticado.</summary>
        [HttpPut("accent-color")]
        public async Task<IActionResult> SetAccentColor([FromBody] UpdateAccentColorDTO dto, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            Result result = await cards.SetAccentColorAsync(CurrentUserId, dto.AccentColor, cancellationToken);
            return result.Success ? NoContent() : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
        }

        /// <summary>Tema e cor do app guardados na conta do usuário autenticado, para valer em qualquer dispositivo.</summary>
        [HttpGet("appearance")]
        public async Task<ActionResult<APIResponse<AppAppearanceDTO>>> GetAppearance(CancellationToken cancellationToken)
        {
            AppAppearanceDTO? appearance = string.IsNullOrEmpty(CurrentUserId) ? null : await cards.GetAppearanceAsync(CurrentUserId, cancellationToken);
            return appearance == null
                ? Unauthorized(APIResponse<AppAppearanceDTO>.Fail("Usuário não autenticado."))
                : Ok(APIResponse<AppAppearanceDTO>.Success(appearance));
        }

        /// <summary>Grava o tema e a cor do app (null volta à cor padrão) na conta do usuário autenticado.</summary>
        [HttpPut("appearance")]
        public async Task<IActionResult> SetAppearance([FromBody] AppAppearanceDTO dto, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(CurrentUserId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            Result result = await cards.SetAppearanceAsync(CurrentUserId, dto, cancellationToken);
            return result.Success ? NoContent() : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
        }

        /// <summary>Define o status (online, ausente, não perturbe, invisível) e o texto de status do usuário autenticado.</summary>
        [HttpPut("status")]
        [EnableRateLimiting(ProfileStatusRateLimit.Name)]
        public async Task<ActionResult<APIResponse<UpdateStatusDTO>>> SetStatus([FromBody] UpdateStatusDTO dto, CancellationToken cancellationToken)
        {
            ApplicationUser? user = string.IsNullOrEmpty(CurrentUserId) ? null : await context.Users.FirstOrDefaultAsync(u => u.Id == CurrentUserId, cancellationToken);
            if (user == null)
                return Unauthorized(APIResponse<UpdateStatusDTO>.Fail("Usuário não autenticado."));

            string? text = string.IsNullOrWhiteSpace(dto.StatusText) ? null : dto.StatusText.Trim();
            user.Status = dto.Status;
            user.StatusText = text;
            await context.SaveChangesAsync(cancellationToken);

            return Ok(APIResponse<UpdateStatusDTO>.Success(new UpdateStatusDTO { Status = user.Status, StatusText = user.StatusText }));
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }
}
