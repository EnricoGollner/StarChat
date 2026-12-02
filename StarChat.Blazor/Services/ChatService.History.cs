using Microsoft.AspNetCore.WebUtilities;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Globalization;
using System.Net;

namespace StarChat.Blazor.Services
{
    public partial class ChatService
    {
        public event Action<ChatMessageUpdateDTO>? OnMessageUpdated;

        private void HandleMessageUpdated(ChatMessageUpdateDTO update) => OnMessageUpdated?.Invoke(update);

        public async Task<Result<ChatSearchPageDTO>> SearchMessagesAsync(ChatSearchQueryDTO filter, long conversationId = ConversationDTO.GeneralId)
        {
            string url = QueryHelpers.AddQueryString("chat/search", new Dictionary<string, string?>
            {
                ["text"] = filter.Text,
                ["author"] = filter.Author,
                ["from"] = filter.From?.ToString("O", CultureInfo.InvariantCulture),
                ["until"] = filter.Until?.ToString("O", CultureInfo.InvariantCulture),
                ["attachment"] = filter.Attachment?.ToString(),
                ["before"] = filter.Before?.ToString(CultureInfo.InvariantCulture)
            });
            return await RequestChatDataAsync<ChatSearchPageDTO>(HttpMethod.Get, WithConversation(url, conversationId),
                await GetValidTokenAsync(), "Não foi possível pesquisar o histórico.");
        }

        public async Task<Result<List<ChatMessage>>> GetMessageContextAsync(long id, long conversationId = ConversationDTO.GeneralId) =>
            await ReadMessagesAsync(WithConversation($"chat/{id}/context", conversationId), await GetValidTokenAsync(), "Não foi possível abrir a mensagem.");

        public Task<Result> EditMessageAsync(long id, string content, long conversationId = ConversationDTO.GeneralId) =>
            ChangeMessageAsync(HttpMethod.Patch, $"chat/{id}", JsonContent.Create(new EditChatMessageDTO(content)),
                "Não foi possível editar a mensagem.", conversationId);

        public Task<Result> SetReactionAsync(long id, string emoji, bool active, long conversationId = ConversationDTO.GeneralId) =>
            ChangeMessageAsync(HttpMethod.Put, $"chat/{id}/reaction", JsonContent.Create(new SetChatReactionDTO(emoji, active)),
                "Não foi possível atualizar a reação.", conversationId);

        private async Task<Result> ChangeMessageAsync(HttpMethod method, string url, HttpContent content, string fallback, long conversationId)
        {
            using (content)
            {
                var result = await RequestChatDataAsync<ChatMessageUpdateDTO>(method, WithConversation(url, conversationId), await GetValidTokenAsync(), fallback, content);
                if (!result.Success)
                    return Result.Fail(result.Errors);

                if (conversationId == ConversationDTO.GeneralId)
                    _eventBus.PublishMessageUpdated(result.Data!);
                PublishConversationChange(conversationId);
                return Result.Ok();
            }
        }

        private async Task<Result<List<ChatMessage>>> ReadMessagesAsync(string url, string? token, string fallback)
        {
            var result = await RequestChatDataAsync<List<ChatMessageResponseDTO>>(HttpMethod.Get, url, token, fallback);
            return result.Success
                ? Result<List<ChatMessage>>.Ok(result.Data!.Select(ToChatMessage).ToList())
                : Result<List<ChatMessage>>.Fail(result.Errors);
        }

        private async Task<Result<T>> RequestChatDataAsync<T>(HttpMethod method, string url, string? token, string fallback, HttpContent? content = null)
        {
            if (string.IsNullOrEmpty(token))
                return Result<T>.Fail("Usuário não autenticado.");

            try
            {
                using var response = await _httpClient.SendAuthorizedAsync(method, url, token, content);
                if (response.StatusCode == HttpStatusCode.Forbidden && method == HttpMethod.Patch)
                    return Result<T>.Fail("Você só pode editar suas próprias mensagens.");
                if (!response.IsSuccessStatusCode)
                    return Result<T>.Fail(await ReadErrorOrDefaultAsync(response, fallback));

                var payload = await response.Content.ReadFromJsonAsync<APIResponse<T>>();
                return payload is { Data: { } data } ? Result<T>.Ok(data) : Result<T>.Fail("Resposta inválida vinda do servidor.");
            }
            catch (Exception)
            {
                return Result<T>.Fail(fallback);
            }
        }
    }
}
