using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Entities;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    [Route("api/v1/chat")]
    [ApiController]
    [Authorize]
    public class ChatController(IChatService chatService) : ControllerBase
    {
        [HttpPost]
        [EnableRateLimiting(ChatMessageRateLimitPolicy.Name)]
        [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<APIResponse<object>>> SaveMessage(
            [FromForm] string? textMessage, [FromForm] List<IFormFile> files, CancellationToken cancellationToken,
            [FromForm] bool isSticker = false, [FromForm] long? replyToMessageId = null)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            if (string.IsNullOrWhiteSpace(textMessage) && files.Count == 0)
                return BadRequest(APIResponse<object>.Fail("Mensagem vazia e sem anexos."));

            if (isSticker && (files.Count != 1 || !string.IsNullOrWhiteSpace(textMessage)))
                return BadRequest(APIResponse<object>.Fail("Envie uma figurinha por mensagem."));

            if (files.Count > AttachmentRules.MaxFiles)
                return BadRequest(APIResponse<object>.Fail($"Máximo de {AttachmentRules.MaxFiles} anexos por mensagem."));

            if (files.Any(file => file.Length > AttachmentRules.MaxFileSizeBytes))
                return BadRequest(APIResponse<object>.Fail(
                    $"Um ou mais anexos excedem o tamanho máximo permitido de {AttachmentRules.MaxFileSizeMb} MB."
                ));

            foreach (IFormFile file in files)
            {
                string? validationError = isSticker
                    ? await FileValidator.ValidateStickerAsync(file, cancellationToken)
                    : await FileValidator.ValidateAsync(file, cancellationToken);
                if (validationError != null)
                    return BadRequest(APIResponse<object>.Fail(validationError));
            }

            var result = await chatService.SaveMessage(
                userId, isSticker ? null : textMessage, files, cancellationToken, isSticker, replyToMessageId);

            if (!result.Success)
                return BadRequest(APIResponse<object>.Fail(result.Errors[0]));

            return Ok(APIResponse<ChatMessageResponseDTO>.Success(
                result.Data!,
                message: "Mensagem salva com sucesso."
            ));
        }

        /// <summary>Página de mensagens (mais recentes, anteriores a <paramref name="before"/> ou posteriores a <paramref name="after"/>), em ordem cronológica.</summary>
        [HttpGet]
        public async Task<ActionResult<APIResponse<List<ChatMessageResponseDTO>>>> GetMessages([FromQuery] long? before, [FromQuery] long? after, [FromQuery] int limit = 50, CancellationToken cancellationToken = default)
        {
            limit = Math.Clamp(limit, 1, 100);
            var messages = after == null
                ? await chatService.GetMessages(before, limit, cancellationToken)
                : await chatService.GetMessagesAfter(after.Value, limit, cancellationToken);

            return Ok(APIResponse<List<ChatMessageResponseDTO>>.Success(messages.ToList()));
        }

        [HttpGet("attachment/{*attachmentKey}")]
        public async Task<ActionResult<APIResponse<PressignedURL>>> GetAttachmentURL(string attachmentKey, CancellationToken cancellationToken)
        {
            Result<PressignedURL> result = await chatService.GetPressignedURL(attachmentKey, cancellationToken);

            if (!result.Success && result.Errors[0] == ChatService.AttachmentNotFoundMessage)
                return NotFound(APIResponse<PressignedURL>.Fail(result.Errors[0]));

            if (!result.Success)
                return BadRequest(APIResponse<PressignedURL>.Fail(result.Errors[0]));

            return Ok(APIResponse<PressignedURL>.Success(result.Data!));
        }

        [HttpDelete("{id:long}")]
        public async Task<ActionResult> DeleteMessageById(long id, CancellationToken cancellationToken)
        {
            ChatMessage? message = await chatService.GetMessageById(id, cancellationToken);
            if (message == null)
                return NotFound(APIResponse<object>.Fail("Mensagem não encontrada."));

            // O autor apaga a própria mensagem; o administrador apaga a de qualquer um.
            if (message.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier) && !User.IsInRole(AppRoles.Admin))
                return Forbid();

            await chatService.DeleteMessage(message, cancellationToken);
            return NoContent();
        }

        /// <summary>Apaga todo o histórico e os anexos. Restrito ao perfil de administrador.</summary>
        [HttpDelete]
        [Authorize(Roles = AppRoles.Admin)]
        public async Task<ActionResult> DeleteAllMessages(CancellationToken cancellationToken)
        {
            await chatService.DeleteAllMessages(cancellationToken);
            return NoContent();
        }
    }
}
