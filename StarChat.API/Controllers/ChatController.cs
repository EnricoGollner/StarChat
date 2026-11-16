using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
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
        public async Task<ActionResult<APIResponse<object>>> SaveMessage([FromForm] string? textMessage, [FromForm] List<IFormFile> files, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
                return BadRequest(APIResponse<object>.Fail("Dados inválidos", ModelState));

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            if (string.IsNullOrWhiteSpace(textMessage) && files.Count == 0)
                return BadRequest(APIResponse<object>.Fail("Mensagem vazia e sem anexos."));

            if (files.Count > 10)
                return BadRequest(APIResponse<object>.Fail("Máximo de 10 anexos por mensagem."));

            if (files.Any(file => file.Length > 10_485_760))
                return BadRequest(APIResponse<object>.Fail(
                    "Um ou mais anexos excedem o tamanho máximo permitido de 10 MB."
                ));

            var result = await chatService.SaveMessage(userId, textMessage, files, cancellationToken);

            if (!result.Success)
                return BadRequest(APIResponse<object>.Fail(result.Errors[0]));

            return Ok(APIResponse<ChatMessageResponseDTO>.Success(
                result.Data!,
                message: "Mensagem salva com sucesso."
            ));
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ChatMessageResponseDTO>>> GetMessages(CancellationToken cancellationToken)
        {
            var messages = await chatService.GetMessages(cancellationToken);
            if (messages == null)
                return NotFound("Mensagens não encontradas");

            return Ok(messages);
        }

        [HttpGet("attachment/{*attachmentKey}")]
        public async Task<ActionResult<PressignedURL>> GetAttachmentURL(string attachmentKey, CancellationToken cancellationToken)
        {
            Result<PressignedURL> result = chatService.GetPressignedURL(attachmentKey, cancellationToken);

            if (!result.Success)
                return BadRequest(result.Errors[0]);

            return Ok(result.Data);
        } 

        [HttpDelete("{id:long}")]
        public async Task<ActionResult> DeleteMessageById(long id, CancellationToken cancellationToken)
        {
            ChatMessage? message = await chatService.GetMessageById(id, cancellationToken);
            if (message == null)
                return NotFound("Mensagem não encontrada");

            // Somente o autor pode apagar a própria mensagem.
            if (message.UserId != User.FindFirstValue(ClaimTypes.NameIdentifier))
                return Forbid();

            await chatService.DeleteMessage(message, cancellationToken);
            return NoContent();
        }

        /// <summary>
        /// Apaga todo o histórico. Não existe perfil de administrador, então fica disponível apenas em Desenvolvimento.
        /// </summary>
        [HttpDelete]
        public async Task<ActionResult> DeleteAllMessages([FromServices] IWebHostEnvironment environment, CancellationToken cancellationToken)
        {
            if (!environment.IsDevelopment())
                return NotFound();

            await chatService.DeleteAllMessages(cancellationToken);
            return NoContent();
        }
    }
}
