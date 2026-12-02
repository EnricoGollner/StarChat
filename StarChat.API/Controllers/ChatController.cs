using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Gifs;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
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
    public class ChatController(IChatService chatService, IGifCatalogService gifCatalog) : ControllerBase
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

        /// <summary>Envia um GIF do catálogo: o servidor o baixa e o guarda como anexo, sem depender do provedor depois.</summary>
        [HttpPost("gif")]
        [EnableRateLimiting(ChatMessageRateLimitPolicy.Name)]
        [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<APIResponse<object>>> SendGif(
            [FromBody] SendGifRequestDTO request, CancellationToken cancellationToken)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            var download = await gifCatalog.DownloadAsync(request.GifId, cancellationToken);
            if (!download.Success)
                return download.Errors[0] == GiphyCatalogService.UnavailableMessage
                    ? StatusCode(StatusCodes.Status503ServiceUnavailable, APIResponse<object>.Fail(download.Errors[0]))
                    : BadRequest(APIResponse<object>.Fail(download.Errors[0]));

            using var content = new MemoryStream(download.Data!);
            var file = new FormFile(content, 0, content.Length, "files", $"gif-{request.GifId}.gif")
            {
                Headers = new HeaderDictionary(),
                ContentType = "image/gif"
            };

            var result = await chatService.SaveMessage(
                userId, null, [file], cancellationToken, replyToMessageId: request.ReplyToMessageId);

            if (!result.Success)
                return BadRequest(APIResponse<object>.Fail(result.Errors[0]));

            return Ok(APIResponse<ChatMessageResponseDTO>.Success(result.Data!, message: "Mensagem salva com sucesso."));
        }

        /// <summary>Envia uma figurinha da coleção do usuário: o servidor copia o arquivo para um anexo independente da mensagem.</summary>
        [HttpPost("sticker")]
        [EnableRateLimiting(ChatMessageRateLimitPolicy.Name)]
        [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
        public async Task<ActionResult<APIResponse<object>>> SendSticker(
            [FromBody] SendStickerRequestDTO request, CancellationToken cancellationToken)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized(APIResponse<object>.Fail("Usuário não autenticado."));

            var result = await chatService.SaveStickerMessage(userId, request.StickerId, request.ReplyToMessageId, cancellationToken);
            if (!result.Success)
                return result.Errors[0] == StickerService.NotFoundMessage
                    ? NotFound(APIResponse<object>.Fail(result.Errors[0]))
                    : BadRequest(APIResponse<object>.Fail(result.Errors[0]));

            return Ok(APIResponse<ChatMessageResponseDTO>.Success(result.Data!, message: "Mensagem salva com sucesso."));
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

        /// <summary>Pesquisa texto e nomes de arquivos, com filtros. Use NextBefore para continuar a busca.</summary>
        [HttpGet("search")]
        public async Task<ActionResult<APIResponse<ChatSearchPageDTO>>> Search([FromQuery] ChatSearchQueryDTO filter, CancellationToken cancellationToken)
        {
            if (filter.From >= filter.Until)
                return BadRequest(APIResponse<object>.Fail("O período da busca é inválido."));

            return Ok(APIResponse<ChatSearchPageDTO>.Success(await chatService.SearchMessages(filter, cancellationToken)));
        }

        /// <summary>Retorna a mensagem indicada e as vizinhas, em ordem cronológica.</summary>
        [HttpGet("{id:long:min(1)}/context")]
        public async Task<ActionResult<APIResponse<List<ChatMessageResponseDTO>>>> GetContext(long id, CancellationToken cancellationToken)
        {
            const int neighbors = 15;
            var before = await chatService.GetMessages(id, neighbors, cancellationToken);
            var fromTarget = (await chatService.GetMessagesAfter(id - 1, neighbors + 1, cancellationToken)).ToList();
            if (fromTarget.FirstOrDefault()?.Id != id)
                return NotFound(APIResponse<object>.Fail("A mensagem não está mais disponível."));

            return Ok(APIResponse<List<ChatMessageResponseDTO>>.Success([.. before, .. fromTarget]));
        }

        [HttpPatch("{id:long:min(1)}")]
        public async Task<ActionResult<APIResponse<ChatMessageUpdateDTO>>> Edit(long id, [FromBody] EditChatMessageDTO request, CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var message = await chatService.GetMessageById(id, cancellationToken);
            if (message == null)
                return NotFound(APIResponse<object>.Fail("Mensagem não encontrada."));
            if (message.UserId != userId)
                return Forbid();
            if (message.IsSticker || string.IsNullOrWhiteSpace(message.Content) || string.IsNullOrWhiteSpace(request.Text))
                return BadRequest(APIResponse<object>.Fail("Informe o novo texto de uma mensagem que contém texto."));

            var update = await chatService.EditMessage(id, userId, request.Text.Trim(), cancellationToken);
            return update == null
                ? NotFound(APIResponse<object>.Fail("Mensagem não encontrada."))
                : Ok(APIResponse<ChatMessageUpdateDTO>.Success(update));
        }

        [HttpPut("{id:long:min(1)}/reaction")]
        public async Task<ActionResult<APIResponse<ChatMessageUpdateDTO>>> SetReaction(long id, [FromBody] SetChatReactionDTO request, CancellationToken cancellationToken)
        {
            string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();
            if (!StarChat.Core.Emojis.EmojiCatalog.BySymbol.ContainsKey(request.Emoji))
                return BadRequest(APIResponse<object>.Fail("Reação inválida."));

            var update = await chatService.SetReaction(id, userId, request, cancellationToken);
            return update == null
                ? NotFound(APIResponse<object>.Fail("Mensagem não encontrada."))
                : Ok(APIResponse<ChatMessageUpdateDTO>.Success(update));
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
