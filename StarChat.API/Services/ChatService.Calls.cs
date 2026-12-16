using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services;

public partial class ChatService
{
    public const string CallConversationMessage = "Chamadas só são registradas em conversas diretas.";
    public const string CallInvalidMessage = "Registro de chamada inválido.";

    /// <summary>
    /// Registra na conversa direta uma chamada não atendida, como mensagem de quem ligou. O texto é fixo (não vem do cliente) e
    /// cada chamada vira no máximo uma mensagem: repetir o pedido devolve a já gravada. Acesso e bloqueio são do chamador.
    /// </summary>
    public async Task<Result<ChatMessageResponseDTO>> RecordCall(string userId, long conversationId, RecordCallDTO request,
        CancellationToken cancellationToken)
    {
        if (request.CallId == Guid.Empty || !Enum.IsDefined(request.Outcome))
            return Result<ChatMessageResponseDTO>.Fail(CallInvalidMessage);

        bool direct = await context.ChatConversations.AnyAsync(c => c.Id == conversationId && c.Kind == ConversationKind.Direct
            && c.Members.Any(m => m.UserId == userId), cancellationToken);
        if (!direct)
            return Result<ChatMessageResponseDTO>.Fail(CallConversationMessage);

        if (await ExistingCall(userId, conversationId, request.CallId, cancellationToken) is { } existing)
            return existing;

        var message = new ChatMessage
        {
            ConversationId = conversationId,
            UserId = userId,
            Content = RecordCallDTO.Text(request.Outcome),
            CallOutcome = request.Outcome,
            CallId = request.CallId,
            SentAt = DateTime.UtcNow
        };
        context.ChatMessages.Add(message);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // Dois pedidos simultâneos da mesma chamada: o segundo bate no índice único e devolve o primeiro.
            context.Entry(message).State = EntityState.Detached;
            logger.LogInformation(exception, "Chamada {CallId} já registrada.", request.CallId);
            return await ExistingCall(userId, conversationId, request.CallId, cancellationToken)
                ?? Result<ChatMessageResponseDTO>.Fail(CallInvalidMessage);
        }

        var response = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.Id == message.Id)).SingleAsync(cancellationToken);
        return Result<ChatMessageResponseDTO>.Ok(response);
    }

    /// <summary>A chamada já registrada; um id de chamada de outra pessoa ou conversa é recusado.</summary>
    private async Task<Result<ChatMessageResponseDTO>?> ExistingCall(string userId, long conversationId, Guid callId,
        CancellationToken cancellationToken)
    {
        var found = await context.ChatMessages.AsNoTracking().Where(m => m.CallId == callId)
            .Select(m => new { m.Id, m.UserId, m.ConversationId }).SingleOrDefaultAsync(cancellationToken);
        if (found == null)
            return null;
        if (found.UserId != userId || found.ConversationId != conversationId)
            return Result<ChatMessageResponseDTO>.Fail(CallInvalidMessage);

        var response = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.Id == found.Id)).SingleAsync(cancellationToken);
        return Result<ChatMessageResponseDTO>.Ok(response);
    }
}
