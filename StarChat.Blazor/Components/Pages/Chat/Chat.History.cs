using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Blazor.Data.Entity;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class Chat
    {
        [Inject]
        private ChatCircuitConnection CircuitConnection { get; set; } = null!;

        private bool _historyReady;
        private bool _synchronizingHistory;
        private bool _historySyncFailed;
        private int _historyGeneration;
        private long? _historyLowerBound;
        private HashSet<long>? _deletedDuringSync;
        private List<ChatMessage>? _historicalMessages;
        private bool _openingMessage;
        private long? _focusMessageId;
        private long? _highlightedMessageId;
        private readonly HashSet<long> _changingReactions = [];
        private bool _choosingReaction;

        private IEnumerable<ChatMessage> LoadedMessages =>
            _historicalMessages == null ? Messages : Messages.Concat(_historicalMessages);

        private static string MessageElementId(long id) => $"chat-message-{id}";

        /// <summary>Primeira carga do chat ou troca de conversa: a lista ainda não tem as mensagens da conversa ativa.</summary>
        private bool LoadingMessages => !_historyReady || _switchingConversation;

        private void OnConnectionRestored() => OnConversationChanged(_activeConversationId, true);

        private async Task SynchronizeHistoryAsync()
        {
            if (!_historyReady || !IsConnected || _synchronizingHistory)
                return;

            _synchronizingHistory = true;
            _historySyncFailed = false;
            int generation = _historyGeneration;
            long conversationId = _activeConversationId;
            var loadedIds = Messages.Select(message => message.Id).ToHashSet();
            var deletedIds = _deletedDuringSync = [];
            var freshMessages = new List<ChatMessage>();
            long? after = _historyLowerBound;
            const int pageSize = 100;
            StateHasChanged();

            try
            {
                while (generation == _historyGeneration)
                {
                    string? token = await AuthService.GetValidTokenAsync();
                    var page = await ChatService.GetMessages(token, limit: pageSize, after: after, conversationId: conversationId);
                    if (generation != _historyGeneration)
                        return;
                    if (!page.Success)
                    {
                        _historySyncFailed = true;
                        return;
                    }

                    var fetched = page.Data!;
                    freshMessages.AddRange(fetched);
                    if (after == null)
                    {
                        SetOlderHistoryCursor(fetched, pageSize);
                        break;
                    }
                    if (fetched.Count < pageSize)
                        break;

                    after = fetched[^1].Id;
                }

                var foundIds = freshMessages.Select(message => message.Id).ToHashSet();
                var currentIds = Messages.Select(message => message.Id).ToHashSet();
                bool shouldScroll = freshMessages.Any(message => !currentIds.Contains(message.Id));
                Messages.RemoveAll(message => loadedIds.Contains(message.Id) && !foundIds.Contains(message.Id));
                foreach (ChatMessage message in freshMessages)
                {
                    if (message.ReplyTo is { } reference && deletedIds.Contains(reference.Id))
                        message.ReplyTo = null;
                }
                MergeRecentMessages(freshMessages.Where(message => !deletedIds.Contains(message.Id)));
                if (_replyTarget is { } target && loadedIds.Contains(target.Id) && !foundIds.Contains(target.Id))
                    _replyTarget = null;

                if (_highlightedMessageId is { } highlighted)
                {
                    var context = await ChatService.GetMessageContextAsync(highlighted, conversationId);
                    if (generation != _historyGeneration)
                        return;
                    if (_highlightedMessageId == highlighted)
                    {
                        _historicalMessages = context.Success ? context.Data : null;
                        if (!context.Success)
                            _highlightedMessageId = null;
                    }
                }
                BuildChatGroups();
                StateHasChanged();
                if (shouldScroll)
                    await ScrollToBottom();
                if (shouldScroll)
                    await MarkActiveReadAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
            {
                _historySyncFailed = true;
            }
            finally
            {
                _deletedDuringSync = null;
                _synchronizingHistory = false;
                StateHasChanged();
            }
        }

        private void SetOlderHistoryCursor(List<ChatMessage> page, int pageSize)
        {
            hasMoreMessages = page.Count == pageSize;
            _historyLowerBound = hasMoreMessages ? page[0].Id - 1 : 0;
        }

        private void MergeRecentMessages(IEnumerable<ChatMessage> incoming)
        {
            var existing = Messages.ToDictionary(message => message.Id);
            foreach (ChatMessage message in incoming)
            {
                if (existing.TryGetValue(message.Id, out var current) && current.Revision > message.Revision)
                {
                    message.Text = current.Text;
                    message.EditedAt = current.EditedAt;
                    message.Revision = current.Revision;
                    message.Reactions = current.Reactions;
                    message.PinnedAt = current.PinnedAt;
                    message.MentionedUserIds = current.MentionedUserIds;
                }
                message.Reactions.RemoveAll(reaction => _deletedUserIds.Contains(reaction.UserId));
                existing[message.Id] = message;
            }
            Messages = [.. existing.Values];
        }

        private async Task ShowHistorySearchAsync()
        {
            long conversationId = _activeConversationId;
            var dialog = await DialogService.ShowAsync<ChatSearchDialog>("Buscar no histórico",
                new DialogParameters { [nameof(ChatSearchDialog.UserTimeZone)] = _userTimeZone,
                    [nameof(ChatSearchDialog.ConversationId)] = conversationId },
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });

            if (await TrackConversationDialogAsync(dialog) is { Canceled: false, Data: long id } && conversationId == _activeConversationId)
                await OpenMessageAsync(id);
        }

        private async Task OpenMessageAsync(long id)
        {
            if (_openingMessage)
                return;

            _openingMessage = true;
            int generation = _historyGeneration;
            try
            {
                var result = await ChatService.GetMessageContextAsync(id, _activeConversationId);
                if (generation != _historyGeneration)
                    return;
                if (!result.Success)
                {
                    Snackbar.Add(result.Errors[0], Severity.Error);
                    return;
                }

                _historicalMessages = result.Data!;
                _highlightedMessageId = _focusMessageId = id;
                BuildChatGroups();
            }
            finally
            {
                _openingMessage = false;
            }
        }

        private async Task ReturnToRecentAsync()
        {
            _historicalMessages = null;
            _highlightedMessageId = _focusMessageId = null;
            BuildChatGroups();
            await ScrollToBottom();
            await MarkActiveReadAsync();
        }

        private void OnMessageUpdated(ChatMessageUpdateDTO update) => _ = InvokeAsync(() =>
        {
            if (_activeConversationId != ConversationDTO.GeneralId) return;
            foreach (ChatMessage message in LoadedMessages)
            {
                if (message.Id == update.Id && message.Revision <= update.Revision)
                {
                    message.Text = update.Text;
                    message.EditedAt = update.EditedAt;
                    message.Revision = update.Revision;
                    message.Reactions = update.Reactions.Where(reaction => !_deletedUserIds.Contains(reaction.UserId)).ToList();
                    message.MentionedUserIds = update.MentionedUserIds;
                }
                if (message.ReplyTo is { } reference && reference.Id == update.Id && reference.Revision < update.Revision)
                    message.ReplyTo = reference with { Text = update.Text, Revision = update.Revision };
            }
            if (_replyTarget is { } target && target.Id == update.Id && target.Revision < update.Revision)
            {
                target.Text = update.Text;
                target.Revision = update.Revision;
            }

            StateHasChanged();
        });

        private async Task OpenEditMessageAsync(ChatMessage message)
        {
            var dialog = await DialogService.ShowAsync<EditChatMessageDialog>("Editar mensagem", new DialogParameters
            {
                [nameof(EditChatMessageDialog.MessageId)] = message.Id,
                [nameof(EditChatMessageDialog.CurrentText)] = message.Text,
                [nameof(EditChatMessageDialog.ConversationId)] = message.ConversationId
            }, new DialogOptions { CloseOnEscapeKey = true, MaxWidth = MaxWidth.Small, FullWidth = true });
            await TrackConversationDialogAsync(dialog);
        }

        private bool HasReacted(ChatMessage message, string emoji) =>
            message.Reactions.Any(reaction => reaction.UserId == currentUser.Id && reaction.Emoji == emoji);

        private async Task ChooseReactionAsync(ChatMessage message)
        {
            if (_choosingReaction || !IsConnected) return;
            _choosingReaction = true;
            try
            {
                var dialog = await DialogService.ShowAsync<ChatReactionDialog>("Reagir à mensagem",
                    new DialogParameters { [nameof(ChatReactionDialog.CurrentEmoji)] = message.Reactions.FirstOrDefault(r => r.UserId == currentUser.Id)?.Emoji },
                    new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
                if (await dialog.Result is { Canceled: false, Data: string emoji })
                    await ToggleReactionAsync(message, emoji);
            }
            finally { _choosingReaction = false; }
        }

        private async Task ToggleReactionAsync(ChatMessage message, string emoji)
        {
            if (!_changingReactions.Add(message.Id))
                return;

            try
            {
                var result = await ChatService.SetReactionAsync(message.Id, emoji, !HasReacted(message, emoji), message.ConversationId);
                if (!result.Success)
                    Snackbar.Add(result.Errors[0], Severity.Error);
            }
            finally
            {
                _changingReactions.Remove(message.Id);
            }
        }
    }
}
