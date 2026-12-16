using Microsoft.AspNetCore.WebUtilities;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Globalization;

namespace StarChat.Blazor.Services;

public partial class ChatService
{
    public event Action<long, bool>? OnConversationChanged;
    public event Action? OnConversationRead;
    /// <summary>Outra pessoa marcou uma conversa como lida (recebe o id dela); base do "visto" nas conversas diretas.</summary>
    public event Action<string>? OnPeerConversationRead;

    private void HandleConversationChanged(long id, bool reload) => OnConversationChanged?.Invoke(id, reload);
    private void HandleConversationRead(string userId)
    {
        if (userId == _joinedUserId)
            OnConversationRead?.Invoke();
        else
            OnPeerConversationRead?.Invoke(userId);
    }

    private static string WithConversation(string url, long id) => id == ConversationDTO.GeneralId ? url :
        QueryHelpers.AddQueryString(url, "conversationId", id.ToString(CultureInfo.InvariantCulture));

    private void PublishConversationChange(long id, bool reload = false) =>
        _eventBus.PublishConversationChanged(id, reload || id != ConversationDTO.GeneralId);

    private void PublishSavedMessage(ChatMessageResponseDTO message)
    {
        // Resposta de fio não entra na linha do tempo: só avisa que o fio mudou (e a lista, para os contadores).
        if (message.ThreadRootId is { } rootId)
        {
            _eventBus.PublishThreadChanged(message.ConversationId, rootId);
            return;
        }

        // Mensagens privadas nunca atravessam o barramento global. Cada circuito relê a API com seu próprio token.
        if (message.ConversationId == ConversationDTO.GeneralId)
            _eventBus.PublishMessageReceived(message);
        PublishConversationChange(message.ConversationId);
    }

    public Task<Result<List<ConversationDTO>>> GetConversationsAsync() =>
        GetConversationDataAsync<List<ConversationDTO>>("conversations", "Não foi possível carregar as conversas.");

    public async Task<Result<List<ConversationUserDTO>>> GetPeopleAsync(long? conversationId = null)
    {
        var result = await GetConversationDataAsync<List<ConversationUserDTO>>(conversationId is { } id ? $"conversations/{id}/people" : "conversations/people",
            "Não foi possível carregar as pessoas.");
        if (result.Success)
            foreach (ConversationUserDTO person in result.Data!)
                RememberAvatar(person.Id, person.Avatar);
        return result;
    }

    public async Task<Result<long>> CreateRoomAsync(CreateRoomDTO room) =>
        await OpenConversationAsync("conversations/rooms", JsonContent.Create(room), "Não foi possível criar a sala.");

    public async Task<Result<long>> StartDirectAsync(string userId) =>
        await OpenConversationAsync("conversations/direct", JsonContent.Create(new StartDirectDTO(userId)), "Não foi possível iniciar a conversa.");

    private async Task<Result<long>> OpenConversationAsync(string route, HttpContent content, string fallback)
    {
        using (content)
        {
            var result = await RequestChatDataAsync<long>(HttpMethod.Post, route, await GetValidTokenAsync(), fallback, content);
            if (result.Success && result.Data > 0)
                _eventBus.PublishConversationChanged(result.Data, false);

            return result.Success && result.Data <= 0 ? Result<long>.Fail(fallback) : result;
        }
    }

    public async Task<Result> SetRoomMemberAsync(long id, string userId, bool include)
    {
        var result = await PutConversationAsync($"conversations/{id}/members", new UpdateRoomMemberDTO(userId, include),
            "Não foi possível alterar os participantes.");
        if (result.Success)
        {
            if (!include)
                _voice.RemoveUser(id, userId);
            _eventBus.PublishConversationChanged(id, false);
        }
        return result;
    }

    public async Task<Result> MarkConversationReadAsync(long id, long messageId)
    {
        var result = await PutConversationAsync($"conversations/{id}/read", new ReadConversationDTO(messageId),
            "Não foi possível atualizar a leitura.");
        if (result.Success && _joinedUserId is { } userId)
            _eventBus.PublishConversationRead(userId);
        return result;
    }

    public async Task<Result<List<ChatMessage>>> GetPinsAsync(long id, long? before) =>
        await ReadMessagesAsync($"conversations/{id}/pins?before={before}", await GetValidTokenAsync(),
            "Não foi possível carregar as fixadas.");

    public async Task<Result> SetPinAsync(long id, long messageId, bool pinned)
    {
        var result = await PutConversationAsync($"conversations/{id}/pins/{messageId}", new SetPinDTO(pinned),
            "Não foi possível alterar a mensagem fixada.");
        if (result.Success)
            PublishConversationChange(id, reload: true);
        return result;
    }

    public Task<Result<ConversationGalleryPageDTO>> GetGalleryAsync(long id, ConversationGalleryKind kind, long? before) =>
        GetConversationDataAsync<ConversationGalleryPageDTO>($"conversations/{id}/gallery?kind={kind}&before={before}",
            "Não foi possível carregar a galeria.");

    private async Task<Result<T>> GetConversationDataAsync<T>(string url, string fallback) =>
        await RequestChatDataAsync<T>(HttpMethod.Get, url, await GetValidTokenAsync(), fallback);

    public Task<Result> UpdateRoomAsync(long id, string name, string? description, string? icon = null, string? color = null) =>
        ChangeRoomAsync(id, HttpMethod.Put, $"conversations/{id}", new UpdateRoomDTO(name, description, icon, color), "Não foi possível salvar a sala.");

    public Task<Result> TransferRoomAsync(long id, string userId) =>
        ChangeRoomAsync(id, HttpMethod.Put, $"conversations/{id}/owner", new TransferRoomDTO(userId), "Não foi possível transferir a sala.");

    public async Task<Result> SetBlockAsync(long id, bool blocked)
    {
        var result = await ChangeRoomAsync(id, HttpMethod.Put, $"conversations/{id}/block", new SetBlockDTO(blocked),
            blocked ? "Não foi possível bloquear esta pessoa." : "Não foi possível desbloquear esta pessoa.");
        if (result.Success && blocked && _joinedUserId is { } userId)
        {
            var conversations = await GetConversationsAsync();
            if (conversations.Data?.FirstOrDefault(c => c.Id == id)?.DirectUserId is { } peerId)
                _calls.EndBetween(userId, peerId);
        }
        return result;
    }

    public async Task<Result> LeaveRoomAsync(long id)
    {
        var result = await ChangeRoomAsync<object?>(id, HttpMethod.Delete, $"conversations/{id}/membership", null, "Não foi possível sair da sala.");
        if (result.Success && _joinedUserId is { } userId)
            _voice.RemoveUser(id, userId);
        return result;
    }

    public async Task<Result> DeleteRoomAsync(long id)
    {
        var result = await ChangeRoomAsync<object?>(id, HttpMethod.Delete, $"conversations/{id}", null, "Não foi possível excluir a sala.");
        if (result.Success)
            _voice.CloseRoom(id);
        return result;
    }

    /// <summary>Altera a sala na API e, se deu certo, avisa os circuitos para relerem a lista (quem perdeu o acesso sai da sala).</summary>
    private async Task<Result> ChangeRoomAsync<T>(long id, HttpMethod method, string url, T request, string fallback)
    {
        var result = await SendConversationAsync(method, url, request, fallback);
        if (result.Success)
            _eventBus.PublishConversationChanged(id, false);
        return result;
    }

    private Task<Result> PutConversationAsync<T>(string url, T request, string fallback) =>
        SendConversationAsync(HttpMethod.Put, url, request, fallback);

    private async Task<Result> SendConversationAsync<T>(HttpMethod method, string url, T request, string fallback)
    {
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            using var content = request is null ? null : JsonContent.Create(request);
            using var response = await _httpClient.SendAuthorizedAsync(method, url, token, content);
            return response.IsSuccessStatusCode ? Result.Ok() : Result.Fail(await ReadErrorOrDefaultAsync(response, fallback));
        }
        catch (Exception)
        {
            return Result.Fail(fallback);
        }
    }
}
