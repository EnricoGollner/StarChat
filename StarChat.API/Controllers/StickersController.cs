using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    [Route("api/v1/stickers")]
    [ApiController]
    [Authorize]
    public class StickersController(IStickerService stickerService) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<APIResponse<IReadOnlyList<UserStickerDTO>>>> List(CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<IReadOnlyList<UserStickerDTO>>.Fail("Usuário não autenticado."));

            IReadOnlyList<UserStickerDTO> stickers = await stickerService.ListAsync(userId, cancellationToken);
            return Ok(APIResponse<IReadOnlyList<UserStickerDTO>>.Success(stickers));
        }

        [HttpPost]
        public async Task<ActionResult<APIResponse<UserStickerDTO>>> Import(
            [FromForm] IFormFile? file,
            [FromForm] string? name,
            CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<UserStickerDTO>.Fail("Usuário não autenticado."));

            if (file == null)
                return BadRequest(APIResponse<UserStickerDTO>.Fail("Selecione uma figurinha para importar."));

            if (file.Length > AttachmentRules.MaxStickerSizeBytes)
                return BadRequest(APIResponse<UserStickerDTO>.Fail("A figurinha precisa ter entre 1 byte e 512 KB."));

            Result<UserStickerDTO> result = await stickerService.ImportAsync(userId, file, name, cancellationToken);
            if (!result.Success)
                return BadRequest(APIResponse<UserStickerDTO>.Fail(result.Errors[0]));

            return Ok(APIResponse<UserStickerDTO>.Success(result.Data!, message: "Figurinha importada com sucesso."));
        }

        [HttpPatch("{id:long}/favorite")]
        public async Task<ActionResult<APIResponse<UserStickerDTO>>> SetFavorite(
            long id,
            [FromBody] UpdateStickerFavoriteDTO request,
            CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<UserStickerDTO>.Fail("Usuário não autenticado."));

            Result<UserStickerDTO> result = await stickerService.SetFavoriteAsync(userId, id, request.Favorite, cancellationToken);
            if (!result.Success)
                return result.Errors[0] == StickerService.NotFoundMessage
                    ? NotFound(APIResponse<UserStickerDTO>.Fail(result.Errors[0]))
                    : BadRequest(APIResponse<UserStickerDTO>.Fail(result.Errors[0]));

            return Ok(APIResponse<UserStickerDTO>.Success(result.Data!));
        }

        [HttpDelete("{id:long}")]
        public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            Result result = await stickerService.DeleteAsync(userId, id, cancellationToken);
            if (!result.Success)
                return NotFound(APIResponse<object>.Fail(result.Errors[0]));

            return NoContent();
        }
    }
}
