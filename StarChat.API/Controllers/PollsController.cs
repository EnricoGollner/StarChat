using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    /// <summary>Enquetes dentro das conversas: criar (como mensagem), votar e encerrar.</summary>
    [Route("api/v1/chat")]
    [ApiController]
    [Authorize]
    public class PollsController(IChatService chatService, ConversationService conversations) : ControllerBase
    {
        private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        /// <summary>Só membros da conversa (ou qualquer um na sala pública) enxergam e participam; sem acesso, a conversa "não existe".</summary>
        private async Task<ActionResult?> Authorize(long conversationId, bool write, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(UserId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));
            if (!await conversations.CanAccess(conversationId, UserId, cancellationToken))
                return NotFound(APIResponse<object>.Fail("Conversa não encontrada."));
            if (write && await conversations.IsBlocked(conversationId, UserId, cancellationToken))
                return StatusCode(StatusCodes.Status403Forbidden, APIResponse<object>.Fail("Não é possível enviar mensagens nesta conversa."));
            return null;
        }

        private ActionResult Respond(Result<PollUpdateDTO> result) =>
            result.Success ? Ok(APIResponse<PollUpdateDTO>.Success(result.Data!))
            : result.Errors[0] == ChatService.PollNotFoundMessage ? NotFound(APIResponse<object>.Fail(result.Errors[0]))
            : result.Errors[0] == ChatService.PollForbiddenMessage ? StatusCode(StatusCodes.Status403Forbidden, APIResponse<object>.Fail(result.Errors[0]))
            : BadRequest(APIResponse<object>.Fail(result.Errors[0]));

        [HttpPost("poll")]
        [EnableRateLimiting(ChatMessageRateLimitPolicy.Name)]
        [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<APIResponse<object>>> Create([FromBody] CreatePollDTO request, CancellationToken cancellationToken,
            [FromQuery] long conversationId = ConversationDTO.GeneralId)
        {
            if (await Authorize(conversationId, true, cancellationToken) is { } denied)
                return denied;

            var result = await chatService.CreatePoll(UserId!, request, cancellationToken, conversationId);
            return result.Success
                ? Ok(APIResponse<ChatMessageResponseDTO>.Success(result.Data!, message: "Enquete criada."))
                : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
        }

        [HttpPut("{id:long:min(1)}/poll/vote")]
        [EnableRateLimiting(ChatActionRateLimit.Name)]
        public async Task<ActionResult> Vote(long id, [FromBody] VotePollDTO request, CancellationToken cancellationToken,
            [FromQuery] long conversationId = ConversationDTO.GeneralId)
        {
            if (await Authorize(conversationId, true, cancellationToken) is { } denied)
                return denied;

            return Respond(await chatService.VotePoll(UserId!, id, request.OptionIds, cancellationToken, conversationId));
        }

        [HttpPost("{id:long:min(1)}/poll/close")]
        [EnableRateLimiting(ChatActionRateLimit.Name)]
        public async Task<ActionResult> Close(long id, CancellationToken cancellationToken, [FromQuery] long conversationId = ConversationDTO.GeneralId)
        {
            if (await Authorize(conversationId, false, cancellationToken) is { } denied)
                return denied;

            return Respond(await chatService.ClosePoll(UserId!, id, cancellationToken, conversationId));
        }
    }
}
