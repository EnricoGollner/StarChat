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

        public async Task<Result<ChatSearchPageDTO>> SearchMessagesAsync(ChatSearchQueryDTO filter)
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
            return await RequestChatDataAsync<ChatSearchPageDTO>(HttpMethod.Get, url,
                await GetValidTokenAsync(), "Não foi possível pesquisar o histórico.");
        }

        public async Task<Result<List<ChatMessage>>> GetMessageContextAsync(long id) =>
            await ReadMessagesAsync($"chat/{id}/context", await GetValidTokenAsync(), "Não foi possível abrir a mensagem.");

        public Task<Result> EditMessageAsync(long id, string content) =>
            ChangeMessageAsync(HttpMethod.Patch, $"chat/{id}", JsonContent.Create(new EditChatMessageDTO(content)),
                "Não foi possível editar a mensagem.");

        public Task<Result> SetReactionAsync(long id, string emoji, bool active) =>
            ChangeMessageAsync(HttpMethod.Put, $"chat/{id}/reaction", JsonContent.Create(new SetChatReactionDTO(emoji, active)),
                "Não foi possível atualizar a reação.");

        private async Task<Result> ChangeMessageAsync(HttpMethod method, string url, HttpContent content, string fallback)
        {
            using (content)
            {
                var result = await RequestChatDataAsync<ChatMessageUpdateDTO>(method, url, await GetValidTokenAsync(), fallback, content);
                if (!result.Success)
                    return Result.Fail(result.Errors);

                _eventBus.PublishMessageUpdated(result.Data!);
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
            where T : class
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
                return payload?.Data is { } data ? Result<T>.Ok(data) : Result<T>.Fail("Resposta inválida vinda do servidor.");
            }
            catch (Exception)
            {
                return Result<T>.Fail(fallback);
            }
        }
    }
}
