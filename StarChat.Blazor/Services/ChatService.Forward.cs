using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

public partial class ChatService
{
    /// <summary>Pede à API que copie a mensagem para outra conversa e publica a mensagem devolvida, como qualquer outra enviada.</summary>
    public async Task<Result> ForwardMessageAsync(long sourceConversationId, long messageId, long targetConversationId)
    {
        using var body = JsonContent.Create(new ForwardMessageDTO(targetConversationId));
        var result = await PersistMessage(body, WithConversation($"chat/{messageId}/forward", sourceConversationId));
        if (!result.Success)
            return Result.Fail(result.Errors);

        PublishSavedMessage(result.Data!);
        return Result.Ok();
    }
}
