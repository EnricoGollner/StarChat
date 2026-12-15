using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    private long _activeConversationId = ConversationDTO.GeneralId;
    private List<ConversationDTO> _conversations = [];
    private readonly Dictionary<long, ConversationDraft> _conversationDrafts = [];
    private readonly HashSet<long> _pendingHistoryRefresh = [];
    private readonly HashSet<IDialogReference> _conversationDialogs = [];
    private bool _conversationRefreshPending;
    private bool _refreshingConversations;
    private bool _switchingConversation;
    private bool _conversationListFailed;
    private bool _focusComposerAfterRender;
    private long? _firstUnread;
    private long? _firstMention;
    private bool _tabVisible;
    private DotNetObjectReference<Chat>? _visibilityRef;
    private long _readInFlight;
    /// <summary>Sala que este usuário acabou de deixar ou excluir; a troca para a Geral não mostra o aviso de acesso perdido.</summary>
    private long _leftConversationId;
    private readonly Dictionary<long, long> _lastRead = [];
    /// <summary>Conversa cuja descrição foi aberta pelo botão de informações; ao trocar de conversa ela volta a ficar oculta.</summary>
    private long? _descriptionShownFor;

    private bool DescriptionVisible => _descriptionShownFor == _activeConversationId;

    private void ToggleDescription() => _descriptionShownFor = DescriptionVisible ? null : _activeConversationId;

    private sealed record ConversationDraft(string Text, List<UploadAttachment> Files, ChatMessage? ReplyTo);
    private ConversationDTO? ActiveConversation => _conversations.Find(c => c.Id == _activeConversationId);
    private bool CanSwitchConversation => !_switchingConversation && !_loading && !_recordingAudio && !_pastingImages && !_editingAttachments;
    private bool CanPinMessage => ActiveConversation?.CanPin ?? (_activeConversationId == ConversationDTO.GeneralId && IsAdmin);

    private void OnConversationChanged(long id, bool reload) => _ = InvokeAsync(async () =>
    {
        if (reload) _pendingHistoryRefresh.Add(id);
        await RefreshConversationsAsync();
    });

    private void OnConversationRead() => _ = InvokeAsync(RefreshConversationsAsync);

    /// <summary>Só a conversa direta aberta com essa pessoa precisa mostrar o novo "visto"; as demais relêem a lista quando precisarem.</summary>
    private void OnPeerConversationRead(string userId)
    {
        if (ActiveConversation is { Kind: ConversationKind.Direct } direct && direct.DirectUserId == userId)
            _ = InvokeAsync(RefreshConversationsAsync);
    }

    /// <summary>A outra pessoa da conversa direta já leu esta mensagem enviada por mim.</summary>
    private bool IsSeenByPeer(ChatMessage message) =>
        message.UserId == currentUser.Id && ActiveConversation is { Kind: ConversationKind.Direct, PeerLastReadMessageId: > 0 } direct
        && message.Id <= direct.PeerLastReadMessageId;

    private async Task RefreshConversationsAsync()
    {
        if (!_historyReady || _disposed) return;
        _conversationRefreshPending = true;
        if (_refreshingConversations) return;

        _refreshingConversations = true;
        try
        {
            while (_conversationRefreshPending && !_disposed)
            {
                _conversationRefreshPending = false;
                long selected = _activeConversationId;
                bool reload = _pendingHistoryRefresh.Remove(selected);
                _pendingHistoryRefresh.Clear();
                var result = await ChatService.GetConversationsAsync();
                _conversationListFailed = !result.Success;
                if (!result.Success)
                {
                    if (reload)
                        await SynchronizeHistoryAsync();
                    continue;
                }

                _conversations = result.Data!;
                foreach (var conversation in _conversations)
                    _lastRead[conversation.Id] = Math.Max(_lastRead.GetValueOrDefault(conversation.Id), conversation.LastReadMessageId);
                await NotifyConversationsAsync();

                var allowed = _conversations.Select(c => c.Id).ToHashSet();
                _typing.Retain(new HashSet<long>(allowed) { ConversationDTO.GeneralId });
                var removed = _conversationDrafts.Keys.Concat(_lastRead.Keys).Where(id => !allowed.Contains(id)).Distinct().ToArray();
                foreach (long id in removed)
                {
                    _conversationDrafts.Remove(id);
                    _lastRead.Remove(id);
                }
                if (removed.Length > 0)
                    await ReleaseRemovedImagePreviewsAsync();

                if (!allowed.Contains(_activeConversationId) && _activeConversationId != ConversationDTO.GeneralId)
                {
                    await SwitchConversationAsync(ConversationDTO.GeneralId, accessRevoked: true);
                    continue;
                }

                if (ActiveConversation is { } active)
                {
                    _firstUnread ??= active.FirstUnreadMessageId;
                    _firstMention ??= active.FirstMentionMessageId;
                }
                if (reload && selected == _activeConversationId)
                {
                    if (_switchingConversation)
                        _pendingHistoryRefresh.Add(selected);
                    else
                        await SynchronizeHistoryAsync();
                }
            }
        }
        finally
        {
            _refreshingConversations = false;
            if (!_disposed) StateHasChanged();
        }
    }

    private async Task SwitchConversationAsync(long id, bool accessRevoked = false)
    {
        if (id == _activeConversationId || (!accessRevoked && !CanSwitchConversation))
            return;

        _switchingConversation = true;
        StopTyping();
        long previous = _activeConversationId;
        int generation = ++_historyGeneration;
        foreach (var dialog in _conversationDialogs.ToArray())
            dialog.Close(DialogResult.Cancel());

        if (accessRevoked)
        {
            _conversationDrafts.Remove(previous);
            _lastRead.Remove(previous);
            // Quem saiu ou excluiu a sala já recebe o próprio aviso.
            if (previous != _leftConversationId)
                Snackbar.Add("A conversa não está mais disponível para você.", Severity.Info);
        }
        else
            _conversationDrafts[previous] = new(messageInput, selectedFiles, _replyTarget);

        _activeConversationId = id;
        _threads = [];
        _firstUnread = ActiveConversation?.FirstUnreadMessageId;
        _firstMention = ActiveConversation?.FirstMentionMessageId;
        _conversationDrafts.Remove(id, out var draft);
        messageInput = draft?.Text ?? string.Empty;
        selectedFiles = draft?.Files ?? [];
        _replyTarget = draft?.ReplyTo;
        Messages = [];
        _historicalMessages = null;
        _focusMessageId = _highlightedMessageId = null;
        _historySyncFailed = false;
        _historyLowerBound = null;
        hasMoreMessages = false;
        BuildChatGroups();
        StateHasChanged();

        try
        {
            await ReleaseRemovedImagePreviewsAsync();
            var result = await ChatService.GetMessages(await AuthService.GetValidTokenAsync(), conversationId: id);
            if (generation != _historyGeneration)
                return;

            if (result.Success)
            {
                MergeRecentMessages(result.Data!);
                SetOlderHistoryCursor(result.Data!, StarChat.Blazor.Services.ChatService.PageSize);
            }
            else
            {
                _historySyncFailed = true;
                Snackbar.Add(result.Errors[0], Severity.Error);
            }
            BuildChatGroups();
            // Encerra o carregamento antes de rolar: o render que consome o pedido de rolagem já precisa conter as mensagens,
            // senão a rolagem é gasta sobre o indicador de carregamento e a lista aparece depois, em outra posição.
            _switchingConversation = false;
            _ = RefreshThreadSummariesAsync();
            await ScrollToBottom();
        }
        finally
        {
            if (_activeConversationId == id) _switchingConversation = false;
        }
        await MarkActiveReadAsync();
        if (_pendingHistoryRefresh.Contains(id))
            await RefreshConversationsAsync();
    }

    private async Task MarkActiveReadAsync()
    {
        if (!_historyReady || !_tabVisible || _disposed || _switchingConversation || _historicalMessages != null || Messages.Count == 0)
            return;

        long conversationId = _activeConversationId;
        long messageId = Messages.Max(m => m.Id);
        if (_readInFlight == conversationId || messageId <= _lastRead.GetValueOrDefault(conversationId))
            return;

        _readInFlight = conversationId;
        try
        {
            var result = await ChatService.MarkConversationReadAsync(conversationId, messageId);
            if (result.Success)
                _lastRead[conversationId] = Math.Max(_lastRead.GetValueOrDefault(conversationId), messageId);
        }
        finally
        {
            if (_readInFlight == conversationId) _readInFlight = 0;
        }
        if (conversationId == _activeConversationId && Messages.Any(m => m.Id > messageId))
            await MarkActiveReadAsync();
    }

    private async Task WatchConversationVisibilityAsync()
    {
        _visibilityRef = DotNetObjectReference.Create(this);
        try
        {
            _tabVisible = await JSRuntime.InvokeAsync<bool>("starChatHistory.watchVisibility", _visibilityRef);
            await MarkActiveReadAsync();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException) { }
    }

    [JSInvokable]
    public Task ConversationVisibilityChanged(bool visible) => InvokeAsync(async () =>
    {
        _tabVisible = visible;
        if (visible) await MarkActiveReadAsync();
    });

    private async ValueTask DisposeConversationVisibilityAsync()
    {
        if (_visibilityRef == null) return;
        try { await JSRuntime.InvokeVoidAsync("starChatHistory.unwatchVisibility"); }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException) { }
        _visibilityRef.Dispose();
    }

    private async Task<DialogResult?> TrackConversationDialogAsync(IDialogReference dialog)
    {
        _conversationDialogs.Add(dialog);
        try { return await dialog.Result; }
        finally { _conversationDialogs.Remove(dialog); }
    }

    private async Task ShowConversationPickerAsync(ConversationPickerDialog.Purpose purpose)
    {
        long current = _activeConversationId;
        string title = purpose switch
        {
            ConversationPickerDialog.Purpose.Room => "Criar sala",
            ConversationPickerDialog.Purpose.Direct => "Nova conversa direta",
            ConversationPickerDialog.Purpose.Members => "Participantes da sala",
            _ => "Mencionar alguém"
        };
        var dialog = await DialogService.ShowAsync<ConversationPickerDialog>(title, new DialogParameters
        {
            [nameof(ConversationPickerDialog.Mode)] = purpose,
            [nameof(ConversationPickerDialog.ConversationId)] = current
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

        var result = await TrackConversationDialogAsync(dialog);
        if (result is { Canceled: false, Data: long id })
        {
            await RefreshConversationsAsync();
            await SwitchConversationAsync(id);
        }
        else if (result is { Canceled: false, Data: string name } && current == _activeConversationId)
        {
            string mention = ConversationText.Mention(name);
            string draft = messageInput.TrimEnd();
            string updated = draft.EndsWith('@') ? draft[..^1] + mention + " " :
                (draft.Length == 0 ? "" : draft + " ") + mention + " ";
            if (updated.Length > MaxMessageLength)
                Snackbar.Add("A menção excede o limite da mensagem.", Severity.Warning);
            else
            {
                messageInput = updated;
                _focusComposerAfterRender = true;
            }
        }
    }

    private async Task ShowConversationContentAsync(bool pins)
    {
        long id = _activeConversationId;
        var dialog = await DialogService.ShowAsync<ConversationContentDialog>(pins ? "Mensagens fixadas" : "Galeria da conversa",
            new DialogParameters
            {
                [nameof(ConversationContentDialog.ConversationId)] = id,
                [nameof(ConversationContentDialog.Pins)] = pins,
                [nameof(ConversationContentDialog.CanPin)] = CanPinMessage,
                [nameof(ConversationContentDialog.OpenAttachment)] = EventCallback.Factory.Create<ChatMessageAttachment>(this, OpenGalleryAttachmentAsync)
            }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Medium });

        if (await TrackConversationDialogAsync(dialog) is { Canceled: false, Data: long messageId } && id == _activeConversationId)
            await OpenMessageAsync(messageId);
    }

    private Task OpenGalleryAttachmentAsync(ChatMessageAttachment attachment) => OpenFile(attachment);

    private async Task TogglePinAsync(ChatMessage message)
    {
        var result = await ChatService.SetPinAsync(message.ConversationId, message.Id, message.PinnedAt == null);
        if (!result.Success)
            Snackbar.Add(result.Errors[0], Severity.Error);
    }

    private async Task EditRoomAsync(ConversationDTO room)
    {
        var dialog = await DialogService.ShowAsync<EditRoomDialog>("Editar sala", new DialogParameters
        {
            [nameof(EditRoomDialog.ConversationId)] = room.Id,
            [nameof(EditRoomDialog.CurrentName)] = room.Name,
            [nameof(EditRoomDialog.CurrentDescription)] = room.Description,
            [nameof(EditRoomDialog.CurrentIcon)] = room.Icon,
            [nameof(EditRoomDialog.CurrentColor)] = room.Color
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

        if (await TrackConversationDialogAsync(dialog) is { Canceled: false })
            Snackbar.Add("Sala atualizada.", Severity.Success);
    }

    private async Task TransferRoomAsync(ConversationDTO room)
    {
        var dialog = await DialogService.ShowAsync<ConversationPickerDialog>("Transferir posse da sala", new DialogParameters
        {
            [nameof(ConversationPickerDialog.Mode)] = ConversationPickerDialog.Purpose.Owner,
            [nameof(ConversationPickerDialog.ConversationId)] = room.Id
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

        if (await TrackConversationDialogAsync(dialog) is not { Canceled: false, Data: ConversationUserDTO heir })
            return;
        if (await DialogService.ShowMessageBox("Transferir posse",
            $"A posse de \"{room.Name}\" passará para {heir.DisplayName}, que poderá renomear, excluir e gerenciar os participantes. Deseja continuar?",
            yesText: "Transferir", cancelText: "Cancelar") != true)
            return;

        var result = await ChatService.TransferRoomAsync(room.Id, heir.Id);
        Snackbar.Add(result.Success ? $"A posse de \"{room.Name}\" passou para {heir.DisplayName}." : result.Errors[0],
            result.Success ? Severity.Success : Severity.Error);
    }

    private async Task SetBlockAsync(ConversationDTO conversation, bool blocked)
    {
        if (blocked && await DialogService.ShowMessageBox("Bloquear",
            $"Você e {conversation.Name} não poderão trocar mensagens nesta conversa enquanto o bloqueio durar. O histórico continua visível. Deseja continuar?",
            yesText: "Bloquear", cancelText: "Cancelar") != true)
            return;

        var result = await ChatService.SetBlockAsync(conversation.Id, blocked);
        Snackbar.Add(result.Success ? (blocked ? $"Bloqueio ativado para {conversation.Name}." : $"Bloqueio removido para {conversation.Name}.") : result.Errors[0],
            result.Success ? Severity.Success : Severity.Error);
    }

    private Task LeaveRoomAsync(ConversationDTO room) => RemoveRoomAsync(room,
        "Sair da sala", $"Você deixará de ver as mensagens de \"{room.Name}\" até o dono da sala adicionar você de novo. Deseja continuar?",
        "Sair", ChatService.LeaveRoomAsync, $"Você saiu da sala \"{room.Name}\".");

    private Task DeleteRoomAsync(ConversationDTO room) => RemoveRoomAsync(room,
        "Excluir sala", $"A sala \"{room.Name}\" será excluída com todas as mensagens e anexos, para todos os participantes. Esta ação não pode ser desfeita. Deseja continuar?",
        "Excluir", ChatService.DeleteRoomAsync, $"Sala \"{room.Name}\" excluída.");

    private async Task RemoveRoomAsync(ConversationDTO room, string title, string message, string yesText,
        Func<long, Task<StarChat.Core.Result>> remove, string done)
    {
        if (await DialogService.ShowMessageBox(title, message, yesText: yesText, cancelText: "Cancelar") != true)
            return;

        _leftConversationId = room.Id;
        var result = await remove(room.Id);
        if (!result.Success)
        {
            _leftConversationId = 0;
            Snackbar.Add(result.Errors[0], Severity.Error);
            return;
        }

        Snackbar.Add(done, Severity.Success);
        // O aviso do barramento já relê a lista e volta para a Geral; isto cobre uma releitura que tenha falhado.
        if (_activeConversationId == room.Id)
            await SwitchConversationAsync(ConversationDTO.GeneralId, accessRevoked: true);
    }

    private async Task OpenUnreadAsync(long id, bool mention)
    {
        await OpenMessageAsync(id);
        if (mention && _firstMention == id) _firstMention = null;
        if (_firstUnread == id) _firstUnread = null;
    }
}
