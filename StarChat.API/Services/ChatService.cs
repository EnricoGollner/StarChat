using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Data.Entities.Chat.Enums;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using System.Net.Mime;

namespace StarChat.API.Services
{
    public class ChatService(AppDBContext context, IFileStorageService s3Service, ILogger<ChatService> logger) : IChatService
    {
        public const string AttachmentNotFoundMessage = "Anexo não encontrado.";

        public async Task<Result<ChatMessageResponseDTO>> SaveMessage(
            string userId,
            string? textMessage,
             List<IFormFile> files,
            CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            ChatMessage message = new()
            {
                UserId = userId,
                Content = textMessage,
                SentAt = DateTime.UtcNow,
            };

            var uploadedS3Keys = new List<string>();

            try
            {
                context.ChatMessages.Add(message);
                await context.SaveChangesAsync(cancellationToken);

                foreach (IFormFile file in files)
                {
                    Stream uploadStream;

                    if (file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        uploadStream = await Compressor.CompressImage(
                            file.OpenReadStream(),
                            file.ContentType
                        );
                    }
                    else
                    {
                        uploadStream = file.OpenReadStream();
                    }

                    var storageKey = await s3Service.UploadFileAsync(
                        uploadStream,
                        file.FileName,
                        file.ContentType,
                        cancellationToken);

                    uploadedS3Keys.Add(storageKey);

                    var attachment = new ChatMessageAttachment
                    {
                        ChatMessageId = message.Id,
                        FileName = file.FileName,
                        ContentType = file.ContentType,
                        Size = file.Length,
                        StorageKey = storageKey,
                        UploadedAt = DateTime.UtcNow
                    };

                    context.ChatAttachments.Add(attachment);
                }

                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                var userName = await context.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.DisplayName)
                    .SingleAsync(cancellationToken);

                await context.Entry(message)
                    .Collection(m => m.Attachments)
                    .LoadAsync(cancellationToken);

                ChatMessageResponseDTO response = new()
                {
                    Id = message.Id,
                    Text = message.Content,
                    SentAt = message.SentAt,
                    UserId = message.UserId,
                    DisplayName = userName!,
                    Attachments = message.Attachments.Select(a => new ChatMessageAttachmentResponseDTO
                    {
                        Id = a.Id,
                        Name = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        PresignedURL = s3Service.GeneratePreSignedURL(a.StorageKey)
                    }).ToList()
                };

                return Result<ChatMessageResponseDTO>.Ok(response);
            }
            catch(Exception exception)
            {
                logger.LogError(exception, "Falha ao salvar a mensagem do usuário {UserId}.", userId);

                try
                {
                    await transaction.RollbackAsync(cancellationToken);
                }
                catch (Exception rollbackException)
                {
                    logger.LogError(rollbackException, "Falha no rollback ao salvar a mensagem do usuário {UserId}.", userId);
                }

                foreach (var key in uploadedS3Keys)
                {
                    try
                    {
                        await s3Service.DeleteFileAsync(key, cancellationToken);
                    }
                    catch (Exception cleanupException)
                    {
                        logger.LogError(cleanupException, "Falha ao remover do storage o arquivo {StorageKey} após erro ao salvar a mensagem.", key);
                    }
                }

                // A mensagem do compressor é pensada para o usuário; as demais exceções são internas e não devem vazar.
                string error = exception is InvalidDataException ? exception.Message : "Não foi possível salvar a mensagem.";
                return Result<ChatMessageResponseDTO>.Fail(error);
            }
        }

        public async Task<bool> MessageExists(long id, CancellationToken cancellationToken)
        {
            return await context.ChatMessages.AsNoTracking().AnyAsync(m => m.Id == id, cancellationToken);
        }

        /// <summary>
        /// Retorna até <paramref name="limit"/> mensagens anteriores a <paramref name="beforeId"/> (ou as mais recentes),
        /// em ordem cronológica crescente.
        /// </summary>
        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(long? beforeId, int limit, CancellationToken cancellationToken)
        {
            var page = await ToResponse(context
                .ChatMessages
                .AsNoTracking()
                .Where(m => beforeId == null || m.Id < beforeId)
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
        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessagesAfter(long afterId, int limit, CancellationToken cancellationToken)
        {
            return await ToResponse(context
                .ChatMessages
                .AsNoTracking()
                .Where(m => m.Id > afterId)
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
                    Text = m.Content,
                    SentAt = m.SentAt,
                    UserId = m.UserId,
                    DisplayName = m.User!.DisplayName,
                    Attachments = m.Attachments.Select(a => new ChatMessageAttachmentResponseDTO
                    {
                        Id = a.Id,
                        Name = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        PresignedURL = s3Service.GeneratePreSignedURL(a.StorageKey)
                    }).ToList()
                });
        }

        public async Task<ChatMessage?> GetMessageById(long? id, CancellationToken cancellationToken)
        {
            if (id == null) return null;

            return await context.ChatMessages
                .AsNoTracking()
                .Include(m => m.Attachments)
                .Include(m => m.User)
                .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        }

        /// <summary>Gera a URL pré-assinada somente para chaves que pertencem a um anexo existente.</summary>
        public async Task<Result<PressignedURL>> GetPressignedURL(string attachmentKey, CancellationToken cancellationToken)
        {
            if (!await context.ChatAttachments.AsNoTracking().AnyAsync(a => a.StorageKey == attachmentKey, cancellationToken))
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

                var s3Keys = tracked.Attachments.Select(a => a.StorageKey).ToList();

                context.ChatMessages.Remove(tracked);
                await context.SaveChangesAsync(cancellationToken);
                
                await transaction.CommitAsync(cancellationToken);

                foreach (var s3Key in s3Keys)
                {
                    await s3Service.DeleteFileAsync(s3Key, cancellationToken);
                }
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task DeleteMessagesByUser(string userId, CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                var s3Keys = await context.ChatAttachments
                    .AsNoTracking()
                    .Where(a => a.ChatMessage.UserId == userId)
                    .Select(a => a.StorageKey)
                    .ToListAsync(cancellationToken);

                await context.ChatMessages.Where(m => m.UserId == userId).ExecuteDeleteAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                foreach (var s3Key in s3Keys)
                    await s3Service.DeleteFileAsync(s3Key, cancellationToken);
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
                    .Select(a => a.StorageKey)
                    .ToListAsync(cancellationToken);

                await context.ChatMessages.ExecuteDeleteAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                foreach (var s3Key in allS3Keys)
                    await s3Service.DeleteFileAsync(s3Key, cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
    }
}

