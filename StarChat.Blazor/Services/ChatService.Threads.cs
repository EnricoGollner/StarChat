using StarChat.Blazor.Data.Entity;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;
using System.Globalization;

namespace StarChat.Blazor.Services;

/// <summary>Mensagem raiz e respostas de um fio, já adaptadas a este circuito.</summary>
public sealed record ChatThreadView(ChatMessage Root, List<ChatMessage> Replies, bool HasMore);

/// <summary>Threads (respostas em fio). Respostas não passam pelo barramento de mensagens: só o aviso de que o fio mudou.</summary>
public partial class ChatService
{
    /// <summary>Um fio recebeu uma resposta (ou perdeu uma): id da conversa e da mensagem raiz.</summary>
    public event Action<long, long>? OnThreadChanged;

    private void HandleThreadChanged(long conversationId, long rootId) => OnThreadChanged?.Invoke(conversationId, rootId);

    public async Task<Result<ChatThreadView>> GetThreadAsync(long conversationId, long rootId)
    {
        var result = await GetConversationDataAsync<ChatThreadDTO>($"conversations/{conversationId}/threads/{rootId}",
            "Não foi possível carregar o fio.");
        if (!result.Success)
            return Result<ChatThreadView>.Fail(result.Errors);

        var thread = result.Data!;
        return Result<ChatThreadView>.Ok(new ChatThreadView(ToChatMessage(thread.Root),
            thread.Replies.Select(ToChatMessage).ToList(), thread.HasMore));
    }

    public Task<Result<List<ThreadSummaryDTO>>> GetThreadSummariesAsync(long conversationId) =>
        GetConversationDataAsync<List<ThreadSummaryDTO>>($"conversations/{conversationId}/threads", "Não foi possível carregar os fios.");

    public Task<Result> MarkThreadReadAsync(long conversationId, long rootId, long messageId) =>
        PutConversationAsync($"conversations/{conversationId}/threads/{rootId}/read", new ReadThreadDTO(messageId),
            "Não foi possível atualizar a leitura do fio.");

    /// <summary>Envia uma resposta de texto ao fio da mensagem raiz e avisa os circuitos.</summary>
    public async Task<Result> SendThreadReplyAsync(long conversationId, long rootId, string text)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(text), "textMessage" },
            { new StringContent(rootId.ToString(CultureInfo.InvariantCulture)), "threadRootId" }
        };
        return await SendMessage(content, conversationId);
    }
}
