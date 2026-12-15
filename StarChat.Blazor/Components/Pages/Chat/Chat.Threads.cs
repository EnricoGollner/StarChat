using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>Threads: contador de respostas na mensagem raiz, diálogo do fio e atualização em tempo real.</summary>
public partial class Chat
{
    /// <summary>Resumo dos fios da conversa ativa, por mensagem raiz.</summary>
    private Dictionary<long, ThreadSummaryDTO> _threads = [];
    private int _threadGeneration;

    private void InitializeThreads()
    {
        ChatService.OnThreadChanged += OnThreadChanged;
        ChatService.OnMessageDeleted += OnThreadMessageDeleted;
    }

    private void DisposeThreads()
    {
        ChatService.OnThreadChanged -= OnThreadChanged;
        ChatService.OnMessageDeleted -= OnThreadMessageDeleted;
    }

    private void OnThreadChanged(long conversationId, long rootId)
    {
        if (conversationId == _activeConversationId)
            _ = InvokeAsync(RefreshThreadSummariesAsync);
    }

    // A exclusão de uma resposta só informa o id; reler os resumos mantém o contador correto.
    private void OnThreadMessageDeleted(long id)
    {
        if (_threads.Count > 0)
            _ = InvokeAsync(RefreshThreadSummariesAsync);
    }

    private async Task RefreshThreadSummariesAsync()
    {
        if (_disposed || !_historyReady) return;

        long conversationId = _activeConversationId;
        int generation = ++_threadGeneration;
        var result = await ChatService.GetThreadSummariesAsync(conversationId);
        if (_disposed || generation != _threadGeneration || conversationId != _activeConversationId || !result.Success)
            return;

        _threads = result.Data!.ToDictionary(t => t.RootId);
        StateHasChanged();
    }

    private async Task OpenThreadAsync(ChatMessage message)
    {
        long conversationId = _activeConversationId;
        var dialog = await DialogService.ShowAsync<ThreadDialog>("Fio de respostas", new DialogParameters
        {
            [nameof(ThreadDialog.ConversationId)] = conversationId,
            [nameof(ThreadDialog.RootId)] = message.Id,
            [nameof(ThreadDialog.CurrentUserId)] = currentUser.Id,
            [nameof(ThreadDialog.OnChanged)] = Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, RefreshThreadSummariesAsync)
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

        await TrackConversationDialogAsync(dialog);
        await RefreshThreadSummariesAsync();
    }
}
