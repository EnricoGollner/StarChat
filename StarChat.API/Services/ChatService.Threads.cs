using Microsoft.EntityFrameworkCore;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services;

/// <summary>Threads: respostas em fio, que não entram na linha do tempo principal da conversa.</summary>
public partial class ChatService
{
    public async Task<ChatThreadDTO?> GetThread(long conversationId, long rootId, CancellationToken cancellationToken)
    {
        var root = await ToResponse(context.ChatMessages.AsNoTracking()
            .Where(m => m.Id == rootId && m.ConversationId == conversationId && m.ThreadRootId == null))
            .SingleOrDefaultAsync(cancellationToken);
        if (root == null)
            return null;

        var replies = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.ThreadRootId == rootId)
            .OrderBy(m => m.Id).Take(ThreadRules.PageSize + 1)).ToListAsync(cancellationToken);
        bool more = replies.Count > ThreadRules.PageSize;
        if (more)
            replies.RemoveAt(ThreadRules.PageSize);
        return new ChatThreadDTO(root, replies, more);
    }

    public async Task<List<ThreadSummaryDTO>> GetThreadSummaries(long conversationId, string userId, CancellationToken cancellationToken)
    {
        var rows = await context.ChatMessages.AsNoTracking().Where(r => r.ConversationId == conversationId && r.ThreadRootId != null)
            .GroupBy(r => r.ThreadRootId!.Value)
            .Select(g => new
            {
                RootId = g.Key,
                Count = g.Count(),
                Last = g.Max(r => r.SentAt),
                RootAuthor = context.ChatMessages.Where(x => x.Id == g.Key).Select(x => x.UserId).FirstOrDefault(),
                Replied = g.Any(r => r.UserId == userId || r.Mentions.Any(mention => mention.UserId == userId)),
                ReadId = context.ChatThreadReads.Where(t => t.UserId == userId && t.RootMessageId == g.Key)
                    .Select(t => (long?)t.LastReadMessageId).FirstOrDefault(),
                Unread = g.Count(r => r.UserId != userId && r.Id > (context.ChatThreadReads
                    .Where(t => t.UserId == userId && t.RootMessageId == g.Key).Select(t => (long?)t.LastReadMessageId).FirstOrDefault() ?? 0))
            })
            .OrderByDescending(x => x.Last).Take(300).ToListAsync(cancellationToken);

        return rows.Select(x => new ThreadSummaryDTO(x.RootId, x.Count,
            x.RootAuthor == userId || x.Replied || x.ReadId != null ? x.Unread : 0, x.Last)).ToList();
    }

    public async Task<bool> MarkThreadRead(long conversationId, long rootId, string userId, long messageId, CancellationToken cancellationToken)
    {
        // Só vale para respostas que realmente pertencem ao fio; o registro nunca recua.
        if (!await context.ChatMessages.AnyAsync(m => m.Id == messageId && m.ThreadRootId == rootId && m.ConversationId == conversationId, cancellationToken))
            return false;

        if (await context.ChatThreadReads.Where(t => t.UserId == userId && t.RootMessageId == rootId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.LastReadMessageId,
                t => t.LastReadMessageId < messageId ? messageId : t.LastReadMessageId), cancellationToken) > 0)
            return true;

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ChatThreadReads" ("UserId", "RootMessageId", "LastReadMessageId")
            VALUES ({userId}, {rootId}, {messageId})
            ON CONFLICT ("UserId", "RootMessageId") DO UPDATE
            SET "LastReadMessageId" = CASE WHEN "ChatThreadReads"."LastReadMessageId" < excluded."LastReadMessageId"
                THEN excluded."LastReadMessageId" ELSE "ChatThreadReads"."LastReadMessageId" END
            """, cancellationToken);
        return true;
    }
}
