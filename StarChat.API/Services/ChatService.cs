using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Data.Entities.Chat.Enums;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Net.Mime;

namespace StarChat.API.Services
{
    public class ChatService(AppDBContext context, IFileStorageService s3Service) : IChatService
    {
        public async Task<Result<ChatMessageResponseDTO>> SaveMessage(
            string userId,
            ChatMessageSendRequestDTO dto,
            CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            ChatMessage message = new()
            {
                UserId = userId,
                Content = dto.Content,
                SentAt = DateTime.UtcNow,
            };

            var uploadedS3Keys = new List<string>();

            try
            {
                context.ChatMessages.Add(message);
                await context.SaveChangesAsync(cancellationToken);

                foreach (var file in dto.Attachments)
                {
                    byte[] fileBytes = Convert.FromBase64String(file.Base64Data);

                    Stream uploadStream;

                    if (file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    {
                        uploadStream = await Compressor.CompressImage(
                            new MemoryStream(fileBytes),
                            file.ContentType
                        );
                    }
                    else
                    {
                        uploadStream = new MemoryStream(fileBytes);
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
                        Size = file.Size,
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
                    .Select(u => u.UserName)
                    .SingleAsync(cancellationToken);

                await context.Entry(message)
                    .Collection(m => m.Attachments)
                    .LoadAsync(cancellationToken);

                ChatMessageResponseDTO response = new()
                {
                    Id = message.Id,
                    Content = message.Content,
                    SentAt = message.SentAt,
                    UserId = message.UserId,
                    UserName = userName!,
                    Attachments = message.Attachments.Select(a => new ChatAttachmentResponseDTO
                    {
                        Id = a.Id,
                        FileName = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        PresignedURL = s3Service.GeneratePreSignedUrl(a.StorageKey)
                    }).ToList()
                };

                return Result<ChatMessageResponseDTO>.Ok(response);
            }
            catch(Exception exception)
            {
                await transaction.RollbackAsync(cancellationToken);

                foreach (var key in uploadedS3Keys)
                {
                    await s3Service.DeleteFileAsync(key, cancellationToken);
                }

                return Result<ChatMessageResponseDTO>.Fail(exception.Message);
            }
        }

        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessages(CancellationToken cancellationToken)
        {
            return await context
                .ChatMessages
                .AsNoTracking()
                .Include(m => m.Attachments)
                .OrderBy(m => m.SentAt)
                .Select(m => new ChatMessageResponseDTO
                {
                    Id = m.Id,
                    Content = m.Content,
                    SentAt = m.SentAt,
                    UserId = m.UserId,
                    UserName = m.User!.UserName!,
                    Attachments = m.Attachments.Select(a => new ChatAttachmentResponseDTO
                    {
                        Id = a.Id,
                        FileName = a.FileName,
                        ContentType = a.ContentType,
                        Size = a.Size,
                        StorageKey = a.StorageKey,
                        PresignedURL = s3Service.GeneratePreSignedUrl(a.StorageKey)
                    }).ToList()
                })
                .ToListAsync(cancellationToken);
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

        public async Task DeleteMessage(ChatMessage message, CancellationToken cancellationToken)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                if (!context.Entry(message).Collection(m => m.Attachments).IsLoaded)
                {
                    await context.Entry(message)
                        .Collection(m => m.Attachments)
                        .LoadAsync(cancellationToken);
                }

                var s3Keys = message.Attachments?.Select(a => a.StorageKey).ToList() ?? [];

                context.Remove(message);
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
            }
        }
    }
}

