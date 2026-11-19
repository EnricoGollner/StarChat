using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Services.Gifs;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Controllers
{
    [Route("api/v1/gifs")]
    [ApiController]
    [Authorize]
    public class GifsController(IGifCatalogService catalog) : ControllerBase
    {
        /// <summary>GIFs em alta, ou o resultado da busca quando <paramref name="q"/> é informado.</summary>
        [HttpGet]
        public async Task<ActionResult<APIResponse<GifPageDTO>>> Search(
            [FromQuery] string? q, [FromQuery] int offset = 0, [FromQuery] int limit = 24, CancellationToken cancellationToken = default)
        {
            var result = await catalog.SearchAsync(q, Math.Clamp(offset, 0, 4000), Math.Clamp(limit, 1, 50), cancellationToken);
            if (!result.Success)
                return StatusCode(StatusCodes.Status503ServiceUnavailable, APIResponse<GifPageDTO>.Fail(result.Errors[0]));

            return Ok(APIResponse<GifPageDTO>.Success(result.Data!));
        }
    }
}
