using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Utils;
using StarChat.API.Services.LinkPreview;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Controllers
{
    [Route("api/v1/link-preview")]
    [ApiController]
    [Authorize]
    public class LinkPreviewController(ILinkPreviewService previews) : ControllerBase
    {
        /// <summary>Preview (título/imagem) de um link; 204 quando desligado, destino não permitido ou sem metadados.</summary>
        [HttpGet]
        [EnableRateLimiting(LinkPreviewRateLimit.Name)]
        public async Task<ActionResult<APIResponse<LinkPreviewDTO>>> Get([FromQuery] string? url, CancellationToken cancellationToken)
        {
            var preview = await previews.GetAsync(url, cancellationToken);
            return preview is null ? NoContent() : Ok(APIResponse<LinkPreviewDTO>.Success(preview));
        }
    }
}
