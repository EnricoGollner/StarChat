using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StarChat.API.Data.DTOs;
using StarChat.API.Data.Entities;
using StarChat.API.Services.Interfaces;
using System.Security.Claims;

namespace StarChat.API.Controllers
{
    [Route("api/v1/chat")]
    [ApiController]
    [Authorize]
    public class ChatController : ControllerBase
    {
        private readonly IChatService _chatService;

        public ChatController(IChatService chatService)
        {
            _chatService = chatService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ChatMessageResponseDTO>>> GetMessages()
        {
            var messages = await _chatService.GetMessages();

            if (messages == null)
                return NotFound("Mensagens não encontradas");

            return Ok(messages);
        }

        [HttpPost]
        public async Task<ActionResult> Save([FromBody] ChatMessageSendDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var messageResponse = await _chatService.SaveMessage(userId, dto.Content);

            if (messageResponse == null)
                return BadRequest();

            return Ok(messageResponse);
        }

        [HttpDelete("{id:long}")]
        public async Task<ActionResult> DeleteMessageById(long id)
        {
            var message = await _chatService.GetMessageById(id);
            if (message == null)
                return NotFound("Mensagem não encontrada");

            await _chatService.DeleteMessage(message);
            return NoContent();
        }

        [HttpDelete]
        public async Task<ActionResult> DeleteAllMessages()
        {
            await _chatService.DeleteAllMessages();
            return NoContent();
        }
    }
}
