using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;
using System.Linq.Expressions;

namespace StarChat.API.Services;

public sealed class ConversationService(AppDBContext context)
{
    private IQueryable<ChatConversation> VisibleTo(string userId) => context.ChatConversations.AsNoTracking().Where(c =>
        c.Kind == ConversationKind.Public || c.Members.Any(m => m.UserId == userId));

    public Task<bool> CanAccess(long conversationId, string userId, CancellationToken cancellationToken) =>
        VisibleTo(userId).AnyAsync(c => c.Id == conversationId, cancellationToken);

    public Task<bool> IsDirect(long conversationId, CancellationToken cancellationToken) =>
        context.ChatConversations.AnyAsync(c => c.Id == conversationId && c.Kind == ConversationKind.Direct, cancellationToken);

    public static bool CanPin(ConversationKind kind, string? ownerId, string userId, bool admin) =>
        kind == ConversationKind.Direct || ownerId == userId || admin;

    /// <summary>Salas que o usuário pode renomear ou excluir: as próprias ou, para administradores, as que ele enxerga. Nunca a Geral nem conversas diretas.</summary>
    public static Expression<Func<ChatConversation, bool>> ManagedBy(string userId, bool admin) => c =>
        c.Id != ConversationDTO.GeneralId && c.Kind != ConversationKind.Direct &&
        (c.OwnerId == userId || (admin && (c.Kind == ConversationKind.Public || c.Members.Any(m => m.UserId == userId))));

    public async Task<List<ConversationDTO>> List(string userId, bool admin, CancellationToken cancellationToken)
    {
        var conversations = await (
            from conversation in VisibleTo(userId)
            let readId = conversation.Members.Where(m => m.UserId == userId)
                .Select(m => (long?)m.LastReadMessageId).FirstOrDefault() ?? 0
            let unread = conversation.Messages.Where(m => m.Id > readId && m.UserId != userId)
            let mentions = unread.Where(m => m.Mentions.Any(mention => mention.UserId == userId))
            select new
            {
                conversation.Id, conversation.Name, conversation.Kind, conversation.OwnerId, ReadId = readId,
                DirectName = conversation.Members.Where(m => m.UserId != userId).Select(m => m.User.DisplayName).FirstOrDefault(),
                Unread = unread.Count(), Mentions = mentions.Count(),
                FirstUnread = unread.Min(m => (long?)m.Id), FirstMention = mentions.Min(m => (long?)m.Id)
            }).ToListAsync(cancellationToken);

        return conversations.OrderBy(c => c.Id != ConversationDTO.GeneralId).ThenBy(c => c.Kind)
            .ThenBy(c => c.DirectName ?? c.Name).Select(c => new ConversationDTO(c.Id,
                c.Kind == ConversationKind.Direct ? c.DirectName ?? "Usuário excluído" : c.Name,
                c.Kind, CanPin(c.Kind, c.OwnerId, userId, admin), c.Kind == ConversationKind.Restricted && c.OwnerId == userId,
                c.ReadId, c.Unread, c.Mentions, c.FirstUnread, c.FirstMention,
                c.Id != ConversationDTO.GeneralId && c.Kind != ConversationKind.Direct && (c.OwnerId == userId || admin),
                c.Kind == ConversationKind.Restricted && c.OwnerId != userId)).ToList();
    }

    public async Task<List<ConversationUserDTO>> Directory(string userId, long? conversationId, CancellationToken cancellationToken)
    {
        var people = context.Users.AsNoTracking().Where(u => u.Id != userId);
        if (conversationId is { } id)
            people = people.Where(u => VisibleTo(userId).Any(c => c.Id == id &&
                (c.Kind == ConversationKind.Public || c.Members.Any(m => m.UserId == u.Id))));

        var users = await people.OrderBy(u => u.DisplayName).ToListAsync(cancellationToken);
        return users.Where(u => !UserAdminService.IsBanned(u)).Select(u => new ConversationUserDTO(u.Id, u.DisplayName)).ToList();
    }

    private async Task<bool> AvailableUser(string id, CancellationToken cancellationToken) =>
        await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            is ApplicationUser user && !UserAdminService.IsBanned(user);

    public async Task<long?> CreateRoom(string userId, CreateRoomDTO request, CancellationToken cancellationToken)
    {
        string name = request.Name.Trim();
        if (name.Length == 0)
            return null;

        var ids = (request.MemberIds ?? []).Where(id => id != userId).Distinct().ToList();
        if (ids.Count > 100)
            return null;
        if (request.Restricted)
        {
            var people = await context.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken);
            if (people.Count != ids.Count || people.Any(UserAdminService.IsBanned))
                return null;
        }

        var room = new ChatConversation
        {
            Name = name,
            Kind = request.Restricted ? ConversationKind.Restricted : ConversationKind.Public,
            OwnerId = userId,
            Members = [new() { UserId = userId }]
        };
        if (request.Restricted)
            room.Members.AddRange(ids.Select(id => new ChatConversationMember { UserId = id }));

        context.ChatConversations.Add(room);
        await context.SaveChangesAsync(cancellationToken);
        return room.Id;
    }

    public async Task<long?> StartDirect(string userId, string otherId, CancellationToken cancellationToken)
    {
        if (userId == otherId || !await AvailableUser(otherId, cancellationToken))
            return null;

        string key = string.CompareOrdinal(userId, otherId) < 0 ? $"{userId}|{otherId}" : $"{otherId}|{userId}";
        var matches = context.ChatConversations.AsNoTracking().Where(c => c.DirectKey == key).Select(c => (long?)c.Id);
        if (await matches.SingleOrDefaultAsync(cancellationToken) is { } existing)
            return existing;

        var conversation = new ChatConversation
        {
            Kind = ConversationKind.Direct,
            DirectKey = key,
            Members = [new() { UserId = userId }, new() { UserId = otherId }]
        };
        context.ChatConversations.Add(conversation);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return conversation.Id;
        }
        catch (DbUpdateException)
        {
            // Duas pessoas podem iniciar a mesma conversa ao mesmo tempo.
            if (await matches.SingleOrDefaultAsync(cancellationToken) is { } concurrent)
                return concurrent;
            throw;
        }
    }

    public async Task<bool> ModifyMember(long id, string ownerId, UpdateRoomMemberDTO request, CancellationToken cancellationToken)
    {
        if (ownerId == request.UserId || !await context.ChatConversations.AnyAsync(c =>
            c.Id == id && c.Kind == ConversationKind.Restricted && c.OwnerId == ownerId, cancellationToken))
            return false;

        if (request.Include)
        {
            if (!await AvailableUser(request.UserId, cancellationToken))
                return false;

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId")
                VALUES ({id}, {request.UserId}, 0)
                ON CONFLICT ("ConversationId", "UserId") DO NOTHING
                """, cancellationToken);
        }
        else
            await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == request.UserId)
                .ExecuteDeleteAsync(cancellationToken);

        return true;
    }

    public async Task<bool> RenameRoom(long id, string userId, bool admin, string name, CancellationToken cancellationToken)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80)
            return false;

        return await context.ChatConversations.Where(c => c.Id == id).Where(ManagedBy(userId, admin))
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Name, name), cancellationToken) > 0;
    }

    /// <summary>Tira o usuário de uma sala restrita. O dono não sai: ele exclui a sala.</summary>
    public async Task<bool> LeaveRoom(long id, string userId, CancellationToken cancellationToken) =>
        await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == userId &&
            context.ChatConversations.Any(c => c.Id == id && c.Kind == ConversationKind.Restricted && c.OwnerId != userId))
            .ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<bool> MarkRead(long id, string userId, long messageId, CancellationToken cancellationToken)
    {
        // A escrita valida a participação e o ID na própria consulta. Uma leitura jamais cria acesso a uma sala restrita.
        int affected = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId")
            SELECT c."Id", {userId}, m."Id"
            FROM "ChatConversations" c
            JOIN "ChatMessages" m ON m."ConversationId" = c."Id" AND m."Id" = {messageId}
            WHERE c."Id" = {id} AND c."Kind" = {(int)ConversationKind.Public}
            ON CONFLICT ("ConversationId", "UserId") DO UPDATE
            SET "LastReadMessageId" = CASE
                WHEN "ChatConversationMembers"."LastReadMessageId" < excluded."LastReadMessageId"
                THEN excluded."LastReadMessageId" ELSE "ChatConversationMembers"."LastReadMessageId" END
            """, cancellationToken);
        if (affected > 0)
            return true;

        return await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == userId &&
            context.ChatMessages.Any(message => message.ConversationId == id && message.Id == messageId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.LastReadMessageId,
                m => m.LastReadMessageId < messageId ? messageId : m.LastReadMessageId), cancellationToken) > 0;
    }
}
