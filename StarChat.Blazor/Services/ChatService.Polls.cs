using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

public partial class ChatService
{
    /// <summary>Votos ou encerramento de uma enquete (recebe o estado completo dela).</summary>
    public event Action<PollUpdateDTO>? OnPollUpdated;

    private void HandlePollUpdated(PollUpdateDTO update) => OnPollUpdated?.Invoke(update);

    /// <summary>Cria a enquete na API e a publica como qualquer mensagem enviada.</summary>
    public async Task<Result> CreatePollAsync(CreatePollDTO poll, long conversationId = ConversationDTO.GeneralId)
    {
        using var body = JsonContent.Create(poll);
        var result = await PersistMessage(body, WithConversation("chat/poll", conversationId));
        if (!result.Success)
            return Result.Fail(result.Errors);

        PublishSavedMessage(result.Data!);
        return Result.Ok();
    }

    /// <summary>Define as opções votadas pelo usuário (troca o voto; vazio remove) e avisa os demais.</summary>
    public Task<Result> VotePollAsync(long messageId, IEnumerable<long> optionIds, long conversationId) =>
        ChangePollAsync(HttpMethod.Put, $"chat/{messageId}/poll/vote", JsonContent.Create(new VotePollDTO([.. optionIds])),
            "Não foi possível registrar o voto.", conversationId);

    /// <summary>Encerra a enquete (só o autor) e avisa os demais.</summary>
    public Task<Result> ClosePollAsync(long messageId, long conversationId) =>
        ChangePollAsync(HttpMethod.Post, $"chat/{messageId}/poll/close", null, "Não foi possível encerrar a enquete.", conversationId);

    private async Task<Result> ChangePollAsync(HttpMethod method, string url, HttpContent? content, string fallback, long conversationId)
    {
        using (content)
        {
            var result = await RequestChatDataAsync<PollUpdateDTO>(method, WithConversation(url, conversationId), await GetValidTokenAsync(), fallback, content);
            if (!result.Success)
                return Result.Fail(result.Errors);

            // Conversas privadas nunca atravessam o barramento global: cada circuito relê a API.
            if (conversationId == ConversationDTO.GeneralId)
                _eventBus.PublishPollUpdated(result.Data!);
            else
                HandlePollUpdated(result.Data!);
            PublishConversationChange(conversationId);
            return Result.Ok();
        }
    }
}
