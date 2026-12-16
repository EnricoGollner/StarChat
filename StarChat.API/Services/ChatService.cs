using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using StarChat.Core.Sounds;
using System.Collections.Concurrent;

namespace StarChat.API.Services
{
    public partial class ChatService(AppDBContext context, IFileStorageService s3Service, ILogger<ChatService> logger) : IChatService
    {
        public const string AttachmentNotFoundMessage = "Anexo não encontrado.";
        public const string UnknownSoundMessage = "Som desconhecido.";
        public const string SoundWithAttachmentsMessage = "Envie um som por mensagem, sem anexos.";

        public async Task<Result<ChatMessageResponseDTO>> SaveMessage(
            string userId,
            string? textMessage,
            List<IFormFile> files,
            CancellationToken cancellationToken,
            bool isSticker = false,
            long? replyToMessageId = null,
            long conversationId = ConversationDTO.GeneralId,
            long? threadRootId = null,
            string? soundKey = null)
        {
            // Um som vai sozinho, com o texto do catálogo (o que quem lê vê); a chave é o que faz tocar.
            ChatSound? sound = null;
            if (soundKey != null)
            {
                sound = SoundCatalog.FromId(soundKey);
                if (sound == null)
                    return Result<ChatMessageResponseDTO>.Fail(UnknownSoundMessage);
                if (files.Count > 0 || isSticker)
                    return Result<ChatMessageResponseDTO>.Fail(SoundWithAttachmentsMessage);
                textMessage = sound.MessageText;
            }

            // Chaves que chegaram ao storage; preenchida pelos uploads em paralelo.
            var uploadedS3Keys = new ConcurrentQueue<string>();
            var prepared = new List<PreparedUpload>(files.Count);

            try
            {
                ChatMessageReferenceDTO? replyTo = null;
                if (replyToMessageId.HasValue)
                {
                    replyTo = await context.ChatMessages.AsNoTracking()
                        .Where(m => m.Id == replyToMessageId && m.ConversationId == conversationId)
                        .Select(m => new ChatMessageReferenceDTO(m.Id, m.UserId,
                            m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName,
                            m.Content, m.IsSticker, m.Attachments.Count,
                            m.Attachments.OrderBy(a => a.Id).Select(a => a.ContentType).FirstOrDefault()) { Revision = m.Revision })
                        .SingleOrDefaultAsync(cancellationToken);

                    if (replyTo == null)
                        return Result<ChatMessageResponseDTO>.Fail("A mensagem original não está mais disponível.");
                }

                // O fio tem um nível só: a raiz precisa existir na conversa e não pode ser, ela mesma, uma resposta de fio.
                if (threadRootId.HasValue && !await context.ChatMessages.AsNoTracking().AnyAsync(m =>
                        m.Id == threadRootId && m.ConversationId == conversationId && m.ThreadRootId == null, cancellationToken))
                    return Result<ChatMessageResponseDTO>.Fail("A mensagem do fio não está mais disponível.");

                // Lido antes de qualquer efeito colateral, para não haver consulta ao banco depois da gravação.
                var author = await context.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.DisplayName, u.AvatarKey })
                    .SingleAsync(cancellationToken);

                // Os streams de IFormFile compartilham o corpo da requisição e não podem ser lidos em paralelo,
                // então a leitura/compressão é sequencial e só o envio ao storage é paralelo.
                // A conversão de áudio também ocorre aqui, antes de qualquer envio: se ela falhar, nada chegou ao storage.
                foreach (IFormFile file in files)
                    prepared.Add(await PrepareUpload(file, isSticker, cancellationToken));

                ChatMessageAttachment[] attachments = await Task.WhenAll(
                    prepared.Select(p => UploadAttachment(p, uploadedS3Keys, cancellationToken)));

                ChatMessage message = new()
                {
                    ConversationId = conversationId,
                    UserId = userId,
                    Content = textMessage,
                    IsSticker = isSticker,
                    SoundKey = sound?.Id,
                    ReplyToMessageId = replyToMessageId,
                    ThreadRootId = threadRootId,
                    SentAt = DateTime.UtcNow,
                    Attachments = attachments.ToList(),
                    Mentions = await ResolveMentions(textMessage, userId, conversationId, cancellationToken)
                };

                // Mensagem e anexos são gravados num único SaveChanges, que já é atômico.
                context.ChatMessages.Add(message);
                await context.SaveChangesAsync(cancellationToken);

                ChatMessageResponseDTO response = new()
                {
                    Id = message.Id,
                    ConversationId = conversationId,
                    MentionedUserIds = message.Mentions.Select(mention => mention.UserId).ToList(),
                    Text = message.Content,
                    IsSticker = message.IsSticker,
                    SoundKey = message.SoundKey,
                    ReplyTo = replyTo,
                    ThreadRootId = threadRootId,
                    SentAt = message.SentAt,
                    UserId = message.UserId,
                    DisplayName = author.DisplayName,
                    Avatar = AvatarURL(s3Service, author.AvatarKey),
                    Attachments = message.Attachments.Select(a => new ChatMessageAttachmentResponseDTO
                    {
                        Id = a.Id,
                        Name = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        DurationMs = a.DurationMs,
                        Waveform = a.Waveform,
                        PresignedURL = s3Service.GeneratePreSignedURL(a.StorageKey),
                        ThumbnailURL = a.ThumbnailKey == null ? null : s3Service.GeneratePreSignedURL(a.ThumbnailKey)
                    }).ToList()
                };

                return Result<ChatMessageResponseDTO>.Ok(response);
            }
            catch(Exception exception)
            {
                logger.LogError(exception, "Falha ao salvar a mensagem do usuário {UserId}.", userId);

                await DeleteUploadedFiles(uploadedS3Keys);

                // A mensagem do compressor é pensada para o usuário; as demais exceções são internas e não devem vazar.
                string error = exception is InvalidDataException ? exception.Message : "Não foi possível salvar a mensagem.";
                return Result<ChatMessageResponseDTO>.Fail(error);
            }
            finally
            {
                foreach (PreparedUpload upload in prepared)
                {
                    upload.Content.Dispose();
                    upload.Thumbnail?.Dispose();
                }
            }
        }

        public async Task<Result<ChatMessageResponseDTO>> SaveStickerMessage(
            string userId,
            long stickerId,
            long? replyToMessageId,
            CancellationToken cancellationToken,
            long conversationId = ConversationDTO.GeneralId)
        {
            string? copiedStorageKey = null;
            try
            {
                UserSticker? sticker = await context.UserStickers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == stickerId && s.UserId == userId, cancellationToken);

                if (sticker == null)
                    return Result<ChatMessageResponseDTO>.Fail(StickerService.NotFoundMessage);

                ChatMessageReferenceDTO? replyTo = null;
                if (replyToMessageId.HasValue)
                {
                    replyTo = await context.ChatMessages.AsNoTracking()
                        .Where(m => m.Id == replyToMessageId && m.ConversationId == conversationId)
                        .Select(m => new ChatMessageReferenceDTO(m.Id, m.UserId,
                            m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName,
                            m.Content, m.IsSticker, m.Attachments.Count,
                            m.Attachments.OrderBy(a => a.Id).Select(a => a.ContentType).FirstOrDefault()) { Revision = m.Revision })
                        .SingleOrDefaultAsync(cancellationToken);

                    if (replyTo == null)
                        return Result<ChatMessageResponseDTO>.Fail("A mensagem original não está mais disponível.");
                }

                var author = await context.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.DisplayName, u.AvatarKey })
                    .SingleAsync(cancellationToken);

                string extension = sticker.ContentType == "image/webp" ? ".webp" : ".png";
                string fileName = sticker.Name + extension;

                // Copia para uma chave independente: remover a figurinha da coleção ou apagar a mensagem não afeta o outro lado.
                copiedStorageKey = await s3Service.CopyFileAsync(sticker.StorageKey, fileName, sticker.ContentType, cancellationToken);

                ChatMessageAttachment attachment = new()
                {
                    FileName = fileName,
                    ContentType = sticker.ContentType,
                    Size = sticker.Size,
                    StorageKey = copiedStorageKey,
                    UploadedAt = DateTime.UtcNow
                };

                ChatMessage message = new()
                {
                    ConversationId = conversationId,
                    UserId = userId,
                    Content = null,
                    IsSticker = true,
                    ReplyToMessageId = replyToMessageId,
                    SentAt = DateTime.UtcNow,
                    Attachments = [attachment],
                };

                context.ChatMessages.Add(message);
                await context.SaveChangesAsync(cancellationToken);

                ChatMessageResponseDTO response = new()
                {
                    Id = message.Id,
                    ConversationId = conversationId,
                    Text = message.Content,
                    IsSticker = message.IsSticker,
                    ReplyTo = replyTo,
                    SentAt = message.SentAt,
                    UserId = message.UserId,
                    DisplayName = author.DisplayName,
                    Avatar = AvatarURL(s3Service, author.AvatarKey),
                    Attachments =
                    [
                        new ChatMessageAttachmentResponseDTO
                        {
                            Id = attachment.Id,
                            Name = attachment.FileName,
                            ContentType = attachment.ContentType,
                            Size = attachment.Size,
                            StorageKey = attachment.StorageKey,
                            PresignedURL = s3Service.GeneratePreSignedURL(attachment.StorageKey)
                        }
                    ]
                };

                return Result<ChatMessageResponseDTO>.Ok(response);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falha ao enviar a figurinha {StickerId} do usuário {UserId}.", stickerId, userId);

                if (copiedStorageKey != null)
                    await DeleteUploadedFiles([copiedStorageKey]);

                return Result<ChatMessageResponseDTO>.Fail("Não foi possível enviar a figurinha.");
            }
        }

        /// <summary>Conteúdo pronto para o storage, com o nome e o tipo efetivamente armazenados (que mudam na conversão de áudio).</summary>
        private sealed record PreparedUpload(MemoryStream Content, string FileName, string ContentType, int? DurationMs = null, string? Waveform = null, MemoryStream? Thumbnail = null);

        /// <summary>
        /// Lê o arquivo para a memória, comprimindo-o quando for imagem ou convertendo-o para .m4a quando for áudio,
        /// e libera o stream original. O tamanho do stream devolvido é o tamanho que será armazenado.
        /// </summary>
        private static async Task<PreparedUpload> PrepareUpload(IFormFile file, bool isSticker, CancellationToken cancellationToken)
        {
            await using Stream source = file.OpenReadStream();

            string contentType = AttachmentRules.IsSourceCodeExtension(Path.GetExtension(file.FileName))
                ? AttachmentRules.SourceCodeContentType
                : file.ContentType;

            // Preserve a transparência e os quadros de WebP animado.
            // GIF também não é recomprimido, para manter a animação.
            if (!isSticker && !contentType.Equals("image/gif", StringComparison.OrdinalIgnoreCase) &&
                contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                MemoryStream image = await Compressor.CompressImage(source, contentType);
                return new PreparedUpload(image, file.FileName, contentType, Thumbnail: Compressor.TryCreateThumbnail(image, contentType));
            }

            if (AudioTranscoder.IsAudio(contentType))
            {
                TranscodedAudio audio = await AudioTranscoder.TranscodeAsync(source, cancellationToken);
                return new PreparedUpload(
                    audio.Content,
                    Path.ChangeExtension(file.FileName, AudioTranscoder.OutputExtension),
                    AudioTranscoder.OutputContentType,
                    audio.DurationMs,
                    Convert.ToBase64String(audio.Peaks));
            }

            var buffer = new MemoryStream();
            await source.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            return new PreparedUpload(buffer, file.FileName, contentType);
        }

        /// <summary>
        /// Envia o conteúdo já preparado ao storage, registra a chave em <paramref name="uploadedS3Keys"/>
        /// e devolve o anexo (ainda não gravado) com o tamanho efetivamente armazenado.
        /// </summary>
        private async Task<ChatMessageAttachment> UploadAttachment(
            PreparedUpload upload,
            ConcurrentQueue<string> uploadedS3Keys,
            CancellationToken cancellationToken)
        {
            long size = upload.Content.Length;

            var storageKey = await s3Service.UploadFileAsync(
                upload.Content,
                upload.FileName,
                upload.ContentType,
                cancellationToken);

            uploadedS3Keys.Enqueue(storageKey);

            // A miniatura é opcional: se o envio dela falhar, o anexo segue só com o original.
            string? thumbnailKey = null;
            if (upload.Thumbnail != null)
            {
                try
                {
                    thumbnailKey = await s3Service.UploadFileAsync(upload.Thumbnail, "thumb_" + upload.FileName, upload.ContentType, cancellationToken);
                    uploadedS3Keys.Enqueue(thumbnailKey);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(exception, "Falha ao enviar a miniatura de {FileName}; o original será usado.", upload.FileName);
                }
            }

            return new ChatMessageAttachment
            {
                FileName = upload.FileName,
                ContentType = upload.ContentType,
                Size = size,
                StorageKey = storageKey,
                ThumbnailKey = thumbnailKey,
                DurationMs = upload.DurationMs,
                Waveform = upload.Waveform,
                UploadedAt = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Remove do storage os arquivos informados: os enviados de uma mensagem que não foi gravada
        /// ou os anexos de mensagens já excluídas do banco.
        /// Cada falha é apenas registrada, para não interromper as demais remoções; o que sobrar é limpo pelo <see cref="MaintenanceService"/>.
        /// </summary>
        private async Task DeleteUploadedFiles(IEnumerable<string> keys)
        {
            foreach (var key in keys)
            {
                try
                {
                    // Sem o token da requisição: a limpeza deve ocorrer mesmo se ela tiver sido cancelada.
                    await s3Service.DeleteFileAsync(key, CancellationToken.None);
                }
                catch (Exception cleanupException)
                {
                    logger.LogError(cleanupException, "Falha ao remover do storage o arquivo {StorageKey}.", key);
                }
            }
        }

        /// <summary>
        /// Retorna até <paramref name="limit"/> mensagens anteriores a <paramref name="beforeId"/> (ou as mais recentes),
        /// em ordem cronológica crescente.
        /// </summary>
        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(long? beforeId, int limit, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            var page = await ToResponse(context
                .ChatMessages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.ThreadRootId == null && (beforeId == null || m.Id < beforeId))
                .OrderByDescending(m => m.Id)
                .Take(limit))
                .ToListAsync(cancellationToken);

            page.Reverse();
            return page;
        }

        /// <summary>
        /// Retorna até <paramref name="limit"/> mensagens posteriores a <paramref name="afterId"/>, em ordem cronológica crescente.
        /// Usado para recuperar o que chegou enquanto o cliente estava desconectado.
        /// </summary>
        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessagesAfter(long afterId, int limit, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            return await ToResponse(context
                .ChatMessages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.ThreadRootId == null && m.Id > afterId)
                .OrderBy(m => m.Id)
                .Take(limit))
                .ToListAsync(cancellationToken);
        }

        private IQueryable<ChatMessageResponseDTO> ToResponse(IQueryable<ChatMessage> query)
        {
            return query
                .Select(m => new ChatMessageResponseDTO
                {
                    Id = m.Id,
                    ConversationId = m.ConversationId,
                    PinnedAt = m.PinnedAt,
                    MentionedUserIds = m.Mentions.Select(mention => mention.UserId).ToList(),
                    Text = m.Content,
                    IsSticker = m.IsSticker,
                    SoundKey = m.SoundKey,
                    Forwarded = m.Forwarded,
                    ThreadRootId = m.ThreadRootId,
                    ReplyTo = m.ReplyToMessage == null ? null : new ChatMessageReferenceDTO(
                        m.ReplyToMessage.Id, m.ReplyToMessage.UserId,
                        m.ReplyToMessage.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName,
                        m.ReplyToMessage.Content, m.ReplyToMessage.IsSticker, m.ReplyToMessage.Attachments.Count,
                        m.ReplyToMessage.Attachments.OrderBy(a => a.Id).Select(a => a.ContentType).FirstOrDefault())
                    { Revision = m.ReplyToMessage.Revision },
                    SentAt = m.SentAt,
                    EditedAt = m.EditedAt,
                    Revision = m.Revision,
                    Reactions = m.Reactions.Select(r => new ChatReactionDTO(r.Emoji, r.UserId)).ToList(),
                    Poll = m.Poll == null ? null : new PollDTO
                    {
                        Question = m.Poll.Question,
                        AllowMultiple = m.Poll.AllowMultiple,
                        ClosesAt = m.Poll.ClosesAt,
                        ClosedAt = m.Poll.ClosedAt,
                        Options = m.Poll.Options.OrderBy(o => o.Position).Select(o => new PollOptionDTO
                        {
                            Id = o.Id,
                            Text = o.Text,
                            VoterIds = o.Votes.Select(v => v.UserId).ToList()
                        }).ToList()
                    },
                    Call = m.CallOutcome,
                    UserId = m.UserId,
                    DisplayName = m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName,
                    Avatar = AvatarURL(s3Service, m.User!.AvatarKey),
                    Attachments = m.Attachments.Select(a => new ChatMessageAttachmentResponseDTO
                    {
                        Id = a.Id,
                        Name = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        DurationMs = a.DurationMs,
                        Waveform = a.Waveform,
                        PresignedURL = s3Service.GeneratePreSignedURL(a.StorageKey),
                        ThumbnailURL = a.ThumbnailKey == null ? null : s3Service.GeneratePreSignedURL(a.ThumbnailKey)
                    }).ToList()
                });
        }

        /// <summary>URL da foto de perfil do autor; null sem foto ou com a conta excluída.</summary>
        private static PressignedURL? AvatarURL(IFileStorageService storage, string? avatarKey) =>
            avatarKey == null ? null : storage.GeneratePreSignedURL(avatarKey);

        public async Task<ChatMessage?> GetMessageById(long? id, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            if (id == null) return null;

            return await context.ChatMessages
                .AsNoTracking()
                .Include(m => m.Attachments)
                .Include(m => m.User)
                .FirstOrDefaultAsync(m => m.Id == id && m.ConversationId == conversationId, cancellationToken);
        }

        /// <summary>Gera a URL pré-assinada somente para chaves que pertencem a um anexo existente.</summary>
        public async Task<Result<PressignedURL>> GetPressignedURL(string attachmentKey, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            if (!await context.ChatAttachments.AsNoTracking().AnyAsync(a => a.StorageKey == attachmentKey
                && a.ChatMessage.ConversationId == conversationId, cancellationToken))
                return Result<PressignedURL>.Fail(AttachmentNotFoundMessage);

            try
            {
                PressignedURL url = s3Service.GeneratePreSignedURL(attachmentKey);
                return Result<PressignedURL>.Ok(url);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Falha ao gerar a URL pré-assinada do anexo {StorageKey}.", attachmentKey);
                return Result<PressignedURL>.Fail("Não foi possível gerar o link do anexo.");
            }
        }


        public async Task DeleteMessage(ChatMessage message, CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                // A entidade recebida pode ter vindo de uma consulta sem rastreamento (com User e anexos já carregados).
                // Recarrega uma instância rastreada para remover só a mensagem e seus anexos, sem tocar no usuário.
                ChatMessage? tracked = await context.ChatMessages
                    .Include(m => m.Attachments)
                    .FirstOrDefaultAsync(m => m.Id == message.Id, cancellationToken);

                if (tracked == null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return;
                }

                var s3Keys = tracked.Attachments.SelectMany(a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>().ToList();
                // As respostas do fio saem em cascata junto com a raiz; seus arquivos também.
                var threadFiles = await context.ChatAttachments.AsNoTracking().Where(a => a.ChatMessage.ThreadRootId == message.Id)
                    .Select(a => new { a.StorageKey, a.ThumbnailKey }).ToListAsync(cancellationToken);
                s3Keys.AddRange(threadFiles.SelectMany(a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>());

                context.ChatMessages.Remove(tracked);
                await context.SaveChangesAsync(cancellationToken);
                
                await transaction.CommitAsync(cancellationToken);

                // A mensagem já foi apagada: falhas no storage são só registradas (não lançam) e não devem falhar a operação.
                await DeleteUploadedFiles(s3Keys);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task DeleteAllMessages(CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                var allS3Keys = await context.ChatAttachments
                    .AsNoTracking()
                    .Where(a => a.ChatMessage.ConversationId == ConversationDTO.GeneralId)
                    .Select(a => new { a.StorageKey, a.ThumbnailKey })
                    .ToListAsync(cancellationToken);

                await context.ChatMessages.Where(m => m.ConversationId == ConversationDTO.GeneralId).ExecuteDeleteAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                await DeleteUploadedFiles(allS3Keys.SelectMany(a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>());
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
    }
}

