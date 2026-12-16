using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Utils;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services
{
    public partial class ChatService
    {
        public async Task<ChatSearchPageDTO> SearchMessages(ChatSearchQueryDTO filter, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            const int pageSize = 25;
            var query = context.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId && m.ThreadRootId == null && (filter.Before == null || m.Id < filter.Before));

            if (!string.IsNullOrWhiteSpace(filter.Text))
            {
                // Sem acentos e sem maiúsculas dos dois lados: "nao" encontra "não" e "acao" encontra "Ação".
                string term = SearchText.Normalize(filter.Text);
                query = query.Where(m => (m.Content != null && AppDBContext.Unaccent(m.Content).ToLower().Contains(term))
                    || m.Attachments.Any(a => AppDBContext.Unaccent(a.FileName).ToLower().Contains(term)));
            }
            if (!string.IsNullOrWhiteSpace(filter.Author))
            {
                string author = SearchText.Normalize(filter.Author);
                query = query.Where(m => AppDBContext.Unaccent(m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName).ToLower().Contains(author));
            }
            if (filter.From is { } from)
                query = query.Where(m => m.SentAt >= from.UtcDateTime);
            if (filter.Until is { } until)
                query = query.Where(m => m.SentAt < until.UtcDateTime);

            query = filter.Attachment switch
            {
                ChatAttachmentFilter.Any => query.Where(m => m.Attachments.Any()),
                ChatAttachmentFilter.Image => query.Where(m => m.Attachments.Any(a => a.ContentType.StartsWith("image/"))),
                ChatAttachmentFilter.Audio => query.Where(m => m.Attachments.Any(a => a.ContentType.StartsWith("audio/"))),
                ChatAttachmentFilter.Video => query.Where(m => m.Attachments.Any(a => a.ContentType.StartsWith("video/"))),
                ChatAttachmentFilter.Pdf => query.Where(m => m.Attachments.Any(a => a.ContentType == "application/pdf")),
                ChatAttachmentFilter.Other => query.Where(m => m.Attachments.Any(a => !a.ContentType.StartsWith("image/")
                    && !a.ContentType.StartsWith("audio/") && !a.ContentType.StartsWith("video/") && a.ContentType != "application/pdf")),
                _ => query
            };

            var messages = await query.OrderByDescending(m => m.Id).Take(pageSize + 1)
                .Select(m => new ChatSearchResultDTO(m.Id, m.Content,
                    m.User!.DisplayName ?? ChatMessageResponseDTO.DeletedUserDisplayName, m.SentAt,
                    m.Attachments.OrderBy(a => a.Id).Select(a => a.FileName).ToList()))
                .ToListAsync(cancellationToken);

            long? nextBefore = null;
            if (messages.Count > pageSize)
            {
                messages.RemoveAt(pageSize);
                nextBefore = messages[^1].Id;
            }
            return new ChatSearchPageDTO(messages, nextBefore);
        }

        public async Task<ChatMessageUpdateDTO?> EditMessage(long id, string userId, string text, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var message = context.ChatMessages.Where(m => m.Id == id && m.UserId == userId && m.ConversationId == conversationId);
            DateTime editedAt = DateTime.UtcNow;
            int changed = await message
                .Where(m => !m.IsSticker && m.Poll == null && m.CallOutcome == null && m.Content != null && m.Content != "" && m.Content != text)
                .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Content, text)
                    .SetProperty(m => m.EditedAt, editedAt)
                    .SetProperty(m => m.Revision, m => m.Revision + 1), cancellationToken);

            if (changed > 0)
            {
                await context.ChatMessageMentions.Where(m => m.MessageId == id).ExecuteDeleteAsync(cancellationToken);
                var mentions = await ResolveMentions(text, userId, conversationId, cancellationToken);
                mentions.ForEach(mention => mention.MessageId = id);
                context.ChatMessageMentions.AddRange(mentions);
                await context.SaveChangesAsync(cancellationToken);
                foreach (var mention in mentions)
                    context.Entry(mention).State = EntityState.Detached;
            }
            var update = await ReadMessageUpdate(message.Where(m => !m.IsSticker && m.Content == text), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return update;
        }

        public async Task<ChatMessageUpdateDTO?> SetReaction(long id, string userId, SetChatReactionDTO request, CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            // A mesma linha serializa reações e edições concorrentes e dá uma revisão à atualização publicada.
            var message = context.ChatMessages.Where(m => m.Id == id && m.ConversationId == conversationId);
            int changed = await message
                .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Revision, m => m.Revision + 1), cancellationToken);
            if (changed == 0)
                return null;

            var reaction = context.ChatReactions.Where(r => r.MessageId == id && r.UserId == userId && r.Emoji == request.Emoji);
            if (!request.Active)
                await reaction.ExecuteDeleteAsync(cancellationToken);
            else
            {
                await context.ChatReactions.Where(r => r.MessageId == id && r.UserId == userId && r.Emoji != request.Emoji)
                    .ExecuteDeleteAsync(cancellationToken);
                if (!await reaction.AnyAsync(cancellationToken))
                {
                    var added = new ChatMessageReaction { MessageId = id, UserId = userId, Emoji = request.Emoji };
                    context.ChatReactions.Add(added);
                    await context.SaveChangesAsync(cancellationToken);
                    context.Entry(added).State = EntityState.Detached;
                }
            }

            var update = await ReadMessageUpdate(message, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return update;
        }

        private static Task<ChatMessageUpdateDTO?> ReadMessageUpdate(IQueryable<ChatMessage> query, CancellationToken cancellationToken)
            => query.AsNoTracking().Select(m => new ChatMessageUpdateDTO(m.Id, m.Content, m.EditedAt, m.Revision,
                m.Reactions.Select(r => new ChatReactionDTO(r.Emoji, r.UserId)).ToList())
                { MentionedUserIds = m.Mentions.Select(mention => mention.UserId).ToList() }).SingleOrDefaultAsync(cancellationToken);
    }
}
