using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;

namespace StarChat.API.Services;

public partial class ChatService
{
    private async Task<List<ChatMessageMention>> ResolveMentions(string? text, string sender, long conversationId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var names = ConversationText.MentionNames(text).Select(ApplicationUser.NormalizeDisplayName).Distinct().ToList();
        if (names.Count == 0)
            return [];

        var users = await context.Users.AsNoTracking().Where(user => user.Id != sender && names.Contains(user.NormalizedDisplayName)
            && context.ChatConversations.Any(c => c.Id == conversationId &&
                (c.Kind == ConversationKind.Public || c.Members.Any(member => member.UserId == user.Id))))
            .ToListAsync(cancellationToken);
        return users.Where(user => !UserAdminService.IsBanned(user)).Select(user => new ChatMessageMention { UserId = user.Id }).ToList();
    }

    /// <summary>Exclui a sala com mensagens, participantes e anexos. Só o dono ou um administrador (ver <see cref="ConversationService.ManagedBy"/>).</summary>
    public async Task<bool> DeleteConversation(long id, string userId, bool admin, CancellationToken cancellationToken)
    {
        var room = context.ChatConversations.Where(c => c.Id == id).Where(ConversationService.ManagedBy(userId, admin));
        if (!await room.AnyAsync(cancellationToken))
            return false;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        List<string> s3Keys;
        try
        {
            var attachments = await context.ChatAttachments.AsNoTracking().Where(a => a.ChatMessage.ConversationId == id)
                .Select(a => new { a.StorageKey, a.ThumbnailKey }).ToListAsync(cancellationToken);
            s3Keys = attachments.SelectMany(a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>().ToList();

            // Participantes, mensagens, anexos, reações e menções saem em cascata.
            if (await room.ExecuteDeleteAsync(cancellationToken) == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        // A sala já foi apagada: falhas no storage são só registradas e não desfazem a operação.
        await DeleteUploadedFiles(s3Keys);
        return true;
    }

    public Task<List<ChatMessageResponseDTO>> GetPins(long conversationId, long? before, CancellationToken cancellationToken) =>
        ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId && m.ThreadRootId == null && m.PinnedAt != null
            && (before == null || m.Id < before)).OrderByDescending(m => m.Id).Take(25)).ToListAsync(cancellationToken);

    public Task<int> SetPin(long conversationId, long id, string userId, bool admin, bool pinned, CancellationToken cancellationToken)
    {
        DateTime? pinnedAt = pinned ? DateTime.UtcNow : null;
        return context.ChatMessages.Where(m => m.ConversationId == conversationId && m.Id == id
            && (m.Conversation.Kind == ConversationKind.Public || m.Conversation.Members.Any(member => member.UserId == userId))
            && (m.Conversation.Kind == ConversationKind.Direct || m.Conversation.OwnerId == userId || admin))
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.PinnedAt,
                m => pinned ? m.PinnedAt ?? pinnedAt : null).SetProperty(m => m.Revision, m => m.Revision + 1), cancellationToken);
    }

    public async Task<ConversationGalleryPageDTO> GetGallery(long conversationId, ConversationGalleryKind kind, long? before, CancellationToken cancellationToken)
    {
        const int pageSize = 25;
        var messages = context.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId && m.ThreadRootId == null && (before == null || m.Id < before));
        var attachments = context.ChatAttachments.AsNoTracking();
        if (kind == ConversationGalleryKind.Links)
        {
            var entries = new List<ConversationGalleryEntryDTO>();
            var links = messages.Where(m => m.Content != null && (m.Content.ToLower().Contains("http://") || m.Content.ToLower().Contains("https://")));
            long? cursor = null;
            while (entries.Count <= pageSize)
            {
                var batch = await links.Where(m => cursor == null || m.Id < cursor)
                    .OrderByDescending(m => m.Id).Select(m => new { m.Id, m.SentAt, m.Content,
                        Name = m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName })
                    .Take(pageSize + 1).ToListAsync(cancellationToken);
                foreach (var candidate in batch)
                {
                    var urls = ConversationText.Links(candidate.Content!);
                    if (urls.Count > 0)
                        entries.Add(new(candidate.Id, candidate.SentAt, candidate.Name, [], urls));
                }
                if (batch.Count <= pageSize) break;
                cursor = batch[^1].Id;
            }
            return GalleryPage(entries, pageSize);
        }

        bool media = kind == ConversationGalleryKind.Media;
        attachments = attachments.Where(a => media ==
            (a.ContentType.StartsWith("image/") || a.ContentType.StartsWith("video/") || a.ContentType.StartsWith("audio/")));
        var rows = await messages.Where(m => attachments.Any(a => a.ChatMessageId == m.Id)).OrderByDescending(m => m.Id).Take(pageSize + 1)
            .Select(m => new
            {
                m.Id, m.SentAt, Name = m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName,
                Files = attachments.Where(a => a.ChatMessageId == m.Id).OrderBy(a => a.Id).ToList()
            }).ToListAsync(cancellationToken);

        var results = rows.Select(m => new ConversationGalleryEntryDTO(m.Id, m.SentAt, m.Name,
            m.Files.Select(a => new ChatMessageAttachmentResponseDTO
            {
                Id = a.Id, Name = a.FileName, ContentType = a.ContentType, StorageKey = a.StorageKey,
                Size = a.Size, PresignedURL = s3Service.GeneratePreSignedURL(a.StorageKey),
                ThumbnailURL = a.ThumbnailKey == null ? null : s3Service.GeneratePreSignedURL(a.ThumbnailKey)
            }).ToList(), [])).ToList();
        return GalleryPage(results, pageSize);
    }

    private static ConversationGalleryPageDTO GalleryPage(List<ConversationGalleryEntryDTO> entries, int pageSize)
    {
        if (entries.Count <= pageSize)
            return new(entries, null);

        entries.RemoveRange(pageSize, entries.Count - pageSize);
        return new(entries, entries[^1].MessageId);
    }
}
