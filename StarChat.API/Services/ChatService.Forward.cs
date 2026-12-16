using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core;
using StarChat.Core.Data.DTOs;

namespace StarChat.API.Services;

public partial class ChatService
{
    public const string ForwardPollMessage = "Enquetes não podem ser encaminhadas.";
    public const string ForwardCallMessage = "Registros de chamada não podem ser encaminhados.";
    public const string ForwardSourceUnavailableMessage = "A mensagem original não está mais disponível.";

    /// <summary>
    /// Copia a mensagem para outra conversa como mensagem nova do usuário, marcada como encaminhada. Os anexos (e as miniaturas)
    /// são copiados para chaves próprias, então apagar um lado não afeta o outro. Menções e resposta não são levadas.
    /// A autorização (acesso às duas conversas, bloqueio) é do chamador.
    /// </summary>
    public async Task<Result<ChatMessageResponseDTO>> ForwardMessage(string userId, long sourceConversationId, long messageId,
        long targetConversationId, CancellationToken cancellationToken)
    {
        var source = await context.ChatMessages.AsNoTracking()
            .Where(m => m.Id == messageId && m.ConversationId == sourceConversationId)
            .Select(m => new
            {
                m.Content,
                m.IsSticker,
                HasPoll = m.Poll != null,
                IsCall = m.CallOutcome != null,
                Files = m.Attachments.OrderBy(a => a.Id).Select(a => new
                    { a.FileName, a.ContentType, a.Size, a.StorageKey, a.ThumbnailKey, a.DurationMs, a.Waveform }).ToList()
            }).SingleOrDefaultAsync(cancellationToken);
        if (source == null)
            return Result<ChatMessageResponseDTO>.Fail(ForwardSourceUnavailableMessage);

        if (source.HasPoll)
            return Result<ChatMessageResponseDTO>.Fail(ForwardPollMessage);
        if (source.IsCall)
            return Result<ChatMessageResponseDTO>.Fail(ForwardCallMessage);

        var copiedKeys = new List<string>();
        try
        {
            var attachments = new List<ChatMessageAttachment>(source.Files.Count);
            foreach (var file in source.Files)
            {
                string key = await s3Service.CopyFileAsync(file.StorageKey, file.FileName, file.ContentType, cancellationToken);
                copiedKeys.Add(key);

                // A miniatura é opcional: sem ela, o anexo copiado segue só com o original.
                string? thumbnailKey = null;
                if (file.ThumbnailKey != null)
                {
                    try
                    {
                        thumbnailKey = await s3Service.CopyFileAsync(file.ThumbnailKey, "thumb_" + file.FileName, file.ContentType, cancellationToken);
                        copiedKeys.Add(thumbnailKey);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        logger.LogWarning(exception, "Falha ao copiar a miniatura de {FileName} no encaminhamento.", file.FileName);
                    }
                }

                attachments.Add(new ChatMessageAttachment
                {
                    FileName = file.FileName,
                    ContentType = file.ContentType,
                    Size = file.Size,
                    StorageKey = key,
                    ThumbnailKey = thumbnailKey,
                    DurationMs = file.DurationMs,
                    Waveform = file.Waveform,
                    UploadedAt = DateTime.UtcNow
                });
            }

            var message = new ChatMessage
            {
                ConversationId = targetConversationId,
                UserId = userId,
                Content = source.Content,
                IsSticker = source.IsSticker,
                Forwarded = true,
                SentAt = DateTime.UtcNow,
                Attachments = attachments
            };
            context.ChatMessages.Add(message);
            await context.SaveChangesAsync(cancellationToken);

            var response = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.Id == message.Id)).SingleAsync(cancellationToken);
            return Result<ChatMessageResponseDTO>.Ok(response);
        }
        catch (OperationCanceledException)
        {
            await DeleteUploadedFiles(copiedKeys);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Falha ao encaminhar a mensagem {MessageId} do usuário {UserId}.", messageId, userId);
            await DeleteUploadedFiles(copiedKeys);
            return Result<ChatMessageResponseDTO>.Fail("Não foi possível encaminhar a mensagem.");
        }
    }
}
