using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    [Route("api/v1/chat")]
    [ApiController]
    [Authorize]
    public class ChatController(IChatService chatService) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<IEnumerable<ChatMessageResponseDTO>>> GetMessages(CancellationToken cancellationToken)
        {
            var messages = await chatService.GetMessages(cancellationToken);
            if (messages == null)
                return NotFound("Mensagens não encontradas");

            return Ok(messages);
        }

        [HttpPost]
        public async Task<ActionResult<APIResponse<object>>> SaveMessage([FromBody] ChatMessageSendRequestDTO dto, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return BadRequest(APIResponse<object>.Fail("Dados inválidos", ModelState));

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            if (string.IsNullOrWhiteSpace(dto.Content) && dto.Attachments.Count == 0)
                return BadRequest(APIResponse<object>.Fail("Mensagem vazia e sem anexos."));

            if (dto.Attachments.Any(file => file.Size > 10_485_760))
                return BadRequest(APIResponse<object>.Fail(
                    "Um ou mais anexos excedem o tamanho máximo permitido de 10 MB."
                ));

            var result = await chatService.SaveMessage(userId, dto, cancellationToken);
            
            if (!result.Success)
                return BadRequest(APIResponse<object>.Fail(result.Errors[0]));

            return Ok(APIResponse<ChatMessageResponseDTO>.Success(
                result.Data!,
                message: "Mensagem salva com sucesso."
            ));
        }

        [HttpDelete("{id:long}")]
        public async Task<ActionResult> DeleteMessageById(long id, CancellationToken cancellationToken)
        {
            ChatMessage? message = await chatService.GetMessageById(id, cancellationToken);
            if (message == null)
                return NotFound("Mensagem não encontrada");

            await chatService.DeleteMessage(message, cancellationToken);
            return NoContent();
        }

        [HttpDelete]
        public async Task<ActionResult> DeleteAllMessages(CancellationToken cancellationToken)
        {
            await chatService.DeleteAllMessages(cancellationToken);
            return NoContent();
        }
    }
}
