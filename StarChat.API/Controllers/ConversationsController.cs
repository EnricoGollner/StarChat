using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.API.Utils;
using System.Security.Claims;

namespace StarChat.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/conversations")]
public sealed class ConversationsController(ConversationService conversations, IChatService chat, RoomInviteService invites) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool IsAdmin => User.IsInRole(AppRoles.Admin);

    [HttpGet]
    public async Task<ActionResult<APIResponse<List<ConversationDTO>>>> List(CancellationToken cancellationToken) =>
        APIResponse<List<ConversationDTO>>.Success(await conversations.List(UserId, IsAdmin, cancellationToken));

    [HttpGet("people")]
    public async Task<ActionResult<APIResponse<List<ConversationUserDTO>>>> People(CancellationToken cancellationToken) =>
        APIResponse<List<ConversationUserDTO>>.Success(await conversations.Directory(UserId, null, cancellationToken));

    [HttpGet("{id:long:min(1)}/people")]
    public async Task<ActionResult<APIResponse<List<ConversationUserDTO>>>> PeopleInConversation(long id, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return APIResponse<List<ConversationUserDTO>>.Success(await conversations.Directory(UserId, id, cancellationToken));
    }

    [HttpPost("rooms")]
    public async Task<ActionResult<APIResponse<long>>> CreateRoom(CreateRoomDTO request, CancellationToken cancellationToken)
    {
        var id = await conversations.CreateRoom(UserId, request, cancellationToken);
        return id is { } room ? StatusCode(StatusCodes.Status201Created, APIResponse<long>.Success(room))
            : BadRequest(APIResponse<object>.Fail("Confira o nome da sala e os participantes selecionados."));
    }

    [HttpPost("direct")]
    public async Task<ActionResult<APIResponse<long>>> StartDirect(StartDirectDTO request, CancellationToken cancellationToken)
    {
        var id = await conversations.StartDirect(UserId, request.UserId, cancellationToken);
        return id is { } conversation ? Ok(APIResponse<long>.Success(conversation))
            : BadRequest(APIResponse<object>.Fail("Não foi possível iniciar a conversa com esta pessoa."));
    }

    [HttpPut("{id:long:min(1)}/members")]
    public async Task<IActionResult> SetMember(long id, UpdateRoomMemberDTO request, CancellationToken cancellationToken) =>
        await conversations.ModifyMember(id, UserId, request, cancellationToken) ? NoContent() : NotFound();

    [HttpPut("{id:long:min(1)}")]
    public async Task<IActionResult> UpdateRoom(long id, UpdateRoomDTO request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(APIResponse<object>.Fail("Informe o nome da sala."));
        return await conversations.UpdateRoom(id, UserId, IsAdmin, request.Name, request.Description, cancellationToken, request.Icon, request.Color)
            ? NoContent() : NotFound();
    }

    [HttpPut("{id:long:min(1)}/owner")]
    public async Task<IActionResult> TransferRoom(long id, TransferRoomDTO request, CancellationToken cancellationToken) =>
        await conversations.TransferRoom(id, UserId, IsAdmin, request.UserId, cancellationToken) ? NoContent()
            : BadRequest(APIResponse<object>.Fail("Não foi possível transferir a sala para esta pessoa."));

    [HttpPut("{id:long:min(1)}/block")]
    public async Task<IActionResult> SetBlock(long id, SetBlockDTO request, CancellationToken cancellationToken) =>
        await conversations.SetBlock(id, UserId, request.Blocked, cancellationToken) ? NoContent() : NotFound();

    [HttpPut("{id:long:min(1)}/mute")]
    [EnableRateLimiting(ChatActionRateLimit.Name)]
    public async Task<IActionResult> SetMuted(long id, SetMuteDTO request, CancellationToken cancellationToken) =>
        await conversations.SetMuted(id, UserId, request.Muted, cancellationToken) ? NoContent() : NotFound();

    [HttpDelete("{id:long:min(1)}/membership")]
    public async Task<IActionResult> LeaveRoom(long id, CancellationToken cancellationToken) =>
        await conversations.LeaveRoom(id, UserId, cancellationToken) ? NoContent() : NotFound();

    [HttpDelete("{id:long:min(1)}")]
    public async Task<IActionResult> DeleteRoom(long id, CancellationToken cancellationToken) =>
        await chat.DeleteConversation(id, UserId, IsAdmin, cancellationToken) ? NoContent() : NotFound();

    [HttpPut("{id:long:min(1)}/read")]
    public async Task<IActionResult> MarkRead(long id, ReadConversationDTO request, CancellationToken cancellationToken) =>
        await conversations.MarkRead(id, UserId, request.MessageId, cancellationToken) ? NoContent() : NotFound();

    [HttpGet("{id:long:min(1)}/invites")]
    public async Task<ActionResult<APIResponse<List<RoomInviteDTO>>>> Invites(long id, CancellationToken cancellationToken) =>
        await invites.List(id, UserId, IsAdmin, cancellationToken) is { } list ? APIResponse<List<RoomInviteDTO>>.Success(list) : NotFound();

    [HttpPost("{id:long:min(1)}/invites")]
    public async Task<ActionResult<APIResponse<RoomInviteDTO>>> CreateInvite(long id, CreateRoomInviteDTO request, CancellationToken cancellationToken) =>
        await invites.Create(id, UserId, IsAdmin, request, cancellationToken) is { } invite
            ? StatusCode(StatusCodes.Status201Created, APIResponse<RoomInviteDTO>.Success(invite))
            : BadRequest(APIResponse<object>.Fail("Não foi possível gerar o convite. Confira as opções e o limite de convites ativos."));

    [HttpDelete("{id:long:min(1)}/invites/{inviteId:long:min(1)}")]
    public async Task<IActionResult> RevokeInvite(long id, long inviteId, CancellationToken cancellationToken) =>
        await invites.Revoke(id, inviteId, UserId, IsAdmin, cancellationToken) ? NoContent() : NotFound();

    /// <summary>Entra em uma sala restrita pelo código ou link do convite. Responde o id da sala.</summary>
    [HttpPost("join")]
    [EnableRateLimiting(RoomInviteRateLimit.Name)]
    [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<APIResponse<long>>> JoinByInvite(JoinRoomDTO request, CancellationToken cancellationToken)
    {
        var result = await invites.Join(UserId, request.Code, cancellationToken);
        return result.Success ? Ok(APIResponse<long>.Success(result.Data))
            : NotFound(APIResponse<object>.Fail(result.Errors[0]));
    }

    /// <summary>Quem ligou registra a chamada não atendida na conversa direta. O texto da mensagem é do servidor.</summary>
    [HttpPost("{id:long:min(1)}/calls")]
    [EnableRateLimiting(ChatMessageRateLimitPolicy.Name)]
    [ProducesResponseType<APIResponse<object>>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<APIResponse<ChatMessageResponseDTO>>> RecordCall(long id, RecordCallDTO request, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound(APIResponse<object>.Fail("Conversa não encontrada."));
        if (await conversations.IsBlocked(id, UserId, cancellationToken))
            return StatusCode(StatusCodes.Status403Forbidden, APIResponse<object>.Fail("Não é possível enviar mensagens nesta conversa."));

        var result = await chat.RecordCall(UserId, id, request, cancellationToken);
        return result.Success ? Ok(APIResponse<ChatMessageResponseDTO>.Success(result.Data!))
            : BadRequest(APIResponse<object>.Fail(result.Errors[0]));
    }

    [HttpGet("{id:long:min(1)}/threads")]
    public async Task<ActionResult<APIResponse<List<ThreadSummaryDTO>>>> Threads(long id, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return APIResponse<List<ThreadSummaryDTO>>.Success(await chat.GetThreadSummaries(id, UserId, cancellationToken));
    }

    [HttpGet("{id:long:min(1)}/threads/{rootId:long:min(1)}")]
    public async Task<ActionResult<APIResponse<ChatThreadDTO>>> Thread(long id, long rootId, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return await chat.GetThread(id, rootId, cancellationToken) is { } thread ? APIResponse<ChatThreadDTO>.Success(thread) : NotFound();
    }

    [HttpPut("{id:long:min(1)}/threads/{rootId:long:min(1)}/read")]
    [EnableRateLimiting(ChatActionRateLimit.Name)]
    public async Task<IActionResult> MarkThreadRead(long id, long rootId, ReadThreadDTO request, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return await chat.MarkThreadRead(id, rootId, UserId, request.MessageId, cancellationToken) ? NoContent() : NotFound();
    }

    [HttpGet("{id:long:min(1)}/pins")]
    public async Task<ActionResult<APIResponse<List<ChatMessageResponseDTO>>>> Pins(long id, [FromQuery] long? before, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return APIResponse<List<ChatMessageResponseDTO>>.Success(await chat.GetPins(id, before, cancellationToken));
    }

    [HttpPut("{id:long:min(1)}/pins/{messageId:long:min(1)}")]
    public async Task<IActionResult> SetPin(long id, long messageId, SetPinDTO request, CancellationToken cancellationToken) =>
        await chat.SetPin(id, messageId, UserId, IsAdmin, request.Pinned, cancellationToken) > 0 ? NoContent() : NotFound();

    [HttpGet("{id:long:min(1)}/gallery")]
    public async Task<ActionResult<APIResponse<ConversationGalleryPageDTO>>> Gallery(long id, [FromQuery] ConversationGalleryKind kind,
        [FromQuery] long? before, CancellationToken cancellationToken)
    {
        if (!await conversations.CanAccess(id, UserId, cancellationToken))
            return NotFound();
        return APIResponse<ConversationGalleryPageDTO>.Success(await chat.GetGallery(id, kind, before, cancellationToken));
    }
}
