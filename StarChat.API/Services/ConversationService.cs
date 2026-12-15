using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;
using System.Linq.Expressions;

namespace StarChat.API.Services;

public sealed class ConversationService(AppDBContext context, IAvatarService? avatars = null)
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
            let unread = conversation.Messages.Where(m => m.Id > readId && m.UserId != userId && m.ThreadRootId == null)
            let mentions = unread.Where(m => m.Mentions.Any(mention => mention.UserId == userId))
            let otherId = conversation.Kind == ConversationKind.Direct
                ? conversation.Members.Where(m => m.UserId != userId).Select(m => m.UserId).FirstOrDefault() : null
            select new
            {
                conversation.Id, conversation.Name, conversation.Description, conversation.Icon, conversation.Color, conversation.Kind, conversation.OwnerId, ReadId = readId,
                OtherId = otherId,
                Muted = conversation.Members.Where(m => m.UserId == userId).Select(m => m.Muted).FirstOrDefault(),
                // Até onde a outra pessoa leu (só nas diretas): base do "visto" para quem enviou.
                PeerRead = conversation.Kind == ConversationKind.Direct
                    ? conversation.Members.Where(m => m.UserId != userId).Select(m => m.LastReadMessageId).FirstOrDefault() : 0,
                DirectName = conversation.Members.Where(m => m.UserId != userId).Select(m => m.User.DisplayName).FirstOrDefault(),
                Unread = unread.Count(), Mentions = mentions.Count(),
                FirstUnread = unread.Min(m => (long?)m.Id), FirstMention = mentions.Min(m => (long?)m.Id),
                BlockedByMe = otherId != null && context.UserBlocks.Any(b => b.BlockerId == userId && b.BlockedId == otherId),
                BlockedMe = otherId != null && context.UserBlocks.Any(b => b.BlockerId == otherId && b.BlockedId == userId)
            }).ToListAsync(cancellationToken);

        return conversations.OrderBy(c => c.Id != ConversationDTO.GeneralId).ThenBy(c => c.Kind)
            .ThenBy(c => c.DirectName ?? c.Name).Select(c => new ConversationDTO(c.Id,
                c.Kind == ConversationKind.Direct ? c.DirectName ?? "Usuário excluído" : c.Name,
                c.Kind, CanPin(c.Kind, c.OwnerId, userId, admin), c.Kind == ConversationKind.Restricted && c.OwnerId == userId,
                c.ReadId, c.Unread, c.Mentions, c.FirstUnread, c.FirstMention,
                c.Id != ConversationDTO.GeneralId && c.Kind != ConversationKind.Direct && (c.OwnerId == userId || admin),
                c.Kind == ConversationKind.Restricted && c.OwnerId != userId,
                c.BlockedByMe || c.BlockedMe, c.BlockedByMe, c.Kind == ConversationKind.Direct ? null : c.Description,
                c.Kind == ConversationKind.Direct ? c.OtherId : null, c.Muted, c.PeerRead,
                c.Kind == ConversationKind.Direct ? null : c.Icon, c.Kind == ConversationKind.Direct ? null : c.Color)).ToList();
    }

    public async Task<List<ConversationUserDTO>> Directory(string userId, long? conversationId, CancellationToken cancellationToken)
    {
        var people = context.Users.AsNoTracking().Where(u => u.Id != userId);
        if (conversationId is { } id)
            people = people.Where(u => VisibleTo(userId).Any(c => c.Id == id &&
                (c.Kind == ConversationKind.Public || c.Members.Any(m => m.UserId == u.Id))));

        var users = await people.OrderBy(u => u.DisplayName).ToListAsync(cancellationToken);
        return users.Where(u => !UserAdminService.IsBanned(u)).Select(u => new ConversationUserDTO(u.Id, u.DisplayName, avatars?.ToURL(u.AvatarKey))).ToList();
    }

    private async Task<bool> AvailableUser(string id, CancellationToken cancellationToken) =>
        await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken)
            is ApplicationUser user && !UserAdminService.IsBanned(user);

    public async Task<long?> CreateRoom(string userId, CreateRoomDTO request, CancellationToken cancellationToken)
    {
        string name = request.Name.Trim();
        string? description = ConversationDTO.NormalizeDescription(request.Description);
        if (name.Length == 0 || description?.Length > ConversationDTO.MaxDescriptionLength)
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
            Description = description,
            Icon = RoomAppearance.NormalizeIcon(request.Icon),
            Color = RoomAppearance.NormalizeColor(request.Color),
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
        if (await BlocksBetween(userId, otherId).AnyAsync(cancellationToken))
            return null;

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
                INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId", "Muted")
                VALUES ({id}, {request.UserId}, 0, {false})
                ON CONFLICT ("ConversationId", "UserId") DO NOTHING
                """, cancellationToken);
        }
        else
            await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == request.UserId)
                .ExecuteDeleteAsync(cancellationToken);

        return true;
    }

    /// <summary>Troca nome, descrição, ícone e cor da sala. Descrição, ícone ou cor vazios/inválidos voltam ao padrão.</summary>
    public async Task<bool> UpdateRoom(long id, string userId, bool admin, string name, string? description, CancellationToken cancellationToken,
        string? icon = null, string? color = null)
    {
        name = name.Trim();
        icon = RoomAppearance.NormalizeIcon(icon);
        color = RoomAppearance.NormalizeColor(color);
        description = ConversationDTO.NormalizeDescription(description);
        if (name.Length is 0 or > 80 || description?.Length > ConversationDTO.MaxDescriptionLength)
            return false;

        return await context.ChatConversations.Where(c => c.Id == id).Where(ManagedBy(userId, admin))
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Name, name).SetProperty(c => c.Description, description)
                .SetProperty(c => c.Icon, icon).SetProperty(c => c.Color, color),
                cancellationToken) > 0;
    }

    /// <summary>Passa a sala para outra pessoa. Na sala restrita, o novo dono precisa já participar dela.</summary>
    public async Task<bool> TransferRoom(long id, string userId, bool admin, string newOwnerId, CancellationToken cancellationToken)
    {
        var room = await context.ChatConversations.AsNoTracking().Where(c => c.Id == id).Where(ManagedBy(userId, admin))
            .Select(c => new { c.Kind, c.OwnerId, HeirIsMember = c.Members.Any(m => m.UserId == newOwnerId) })
            .SingleOrDefaultAsync(cancellationToken);
        if (room == null || room.OwnerId == newOwnerId || (room.Kind == ConversationKind.Restricted && !room.HeirIsMember)
            || !await AvailableUser(newOwnerId, cancellationToken))
            return false;

        // Só troca se ninguém transferiu a sala no meio do caminho.
        return await context.ChatConversations.Where(c => c.Id == id && c.OwnerId == room.OwnerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.OwnerId, newOwnerId), cancellationToken) > 0;
    }

    /// <summary>
    /// Antes de excluir a conta: cada sala do usuário passa para o participante que falou nela por último
    /// (ou, se ninguém falou, para outro participante). Sala sem participante disponível fica só com os administradores.
    /// </summary>
    public async Task HandOverRooms(string userId, CancellationToken cancellationToken)
    {
        var rooms = await context.ChatConversations.AsNoTracking()
            .Where(c => c.OwnerId == userId && c.Kind != ConversationKind.Direct).Select(c => c.Id).ToListAsync(cancellationToken);

        foreach (long id in rooms)
        {
            var candidates = await context.ChatConversationMembers.AsNoTracking()
                .Where(m => m.ConversationId == id && m.UserId != userId)
                .Select(m => new
                {
                    m.User,
                    LastMessage = context.ChatMessages.Where(x => x.ConversationId == id && x.UserId == m.UserId).Max(x => (long?)x.Id)
                }).ToListAsync(cancellationToken);

            var heir = candidates.Where(c => !UserAdminService.IsBanned(c.User))
                .OrderByDescending(c => c.LastMessage ?? 0).ThenBy(c => c.User.Id, StringComparer.Ordinal).FirstOrDefault();
            if (heir != null)
                await context.ChatConversations.Where(c => c.Id == id && c.OwnerId == userId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.OwnerId, heir.User.Id), cancellationToken);
        }
    }

    private IQueryable<UserBlock> BlocksBetween(string first, string second) => context.UserBlocks.Where(b =>
        (b.BlockerId == first && b.BlockedId == second) || (b.BlockerId == second && b.BlockedId == first));

    /// <summary>Indica se a conversa é direta e há bloqueio, em qualquer sentido, entre o usuário e a outra pessoa.</summary>
    public Task<bool> IsBlocked(long conversationId, string userId, CancellationToken cancellationToken) =>
        context.ChatConversations.Where(c => c.Id == conversationId && c.Kind == ConversationKind.Direct)
            .SelectMany(c => c.Members).Where(m => m.UserId != userId)
            .AnyAsync(m => context.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == m.UserId)
                || (b.BlockerId == m.UserId && b.BlockedId == userId)), cancellationToken);

    /// <summary>Bloqueia ou desbloqueia a outra pessoa de uma conversa direta do usuário.</summary>
    public async Task<bool> SetBlock(long conversationId, string userId, bool blocked, CancellationToken cancellationToken)
    {
        string? otherId = await context.ChatConversations.AsNoTracking()
            .Where(c => c.Id == conversationId && c.Kind == ConversationKind.Direct && c.Members.Any(m => m.UserId == userId))
            .SelectMany(c => c.Members).Where(m => m.UserId != userId).Select(m => m.UserId).FirstOrDefaultAsync(cancellationToken);
        if (otherId == null)
            return false;

        var mine = context.UserBlocks.Where(b => b.BlockerId == userId && b.BlockedId == otherId);
        if (!blocked)
        {
            await mine.ExecuteDeleteAsync(cancellationToken);
            return true;
        }
        if (await mine.AnyAsync(cancellationToken))
            return true;

        context.UserBlocks.Add(new UserBlock { BlockerId = userId, BlockedId = otherId });
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Duas abas bloquearam ao mesmo tempo: o resultado é o mesmo.
            if (!await mine.AnyAsync(CancellationToken.None))
                throw;
        }
        return true;
    }

    /// <summary>
    /// Silencia ou reativa a conversa só para o usuário. Numa sala pública em que ele ainda não tem registro de leitura,
    /// o registro é criado (com leitura 0, que equivale a nunca ter lido); nas demais, só quem participa pode silenciar.
    /// </summary>
    public async Task<bool> SetMuted(long id, string userId, bool muted, CancellationToken cancellationToken)
    {
        if (await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Muted, muted), cancellationToken) > 0)
            return true;

        return await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId", "Muted")
            SELECT c."Id", {userId}, 0, {muted}
            FROM "ChatConversations" c
            WHERE c."Id" = {id} AND c."Kind" = {(int)ConversationKind.Public}
            ON CONFLICT ("ConversationId", "UserId") DO UPDATE SET "Muted" = excluded."Muted"
            """, cancellationToken) > 0;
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
            INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId", "Muted")
            SELECT c."Id", {userId}, m."Id", {false}
            FROM "ChatConversations" c
            JOIN "ChatMessages" m ON m."ConversationId" = c."Id" AND m."Id" = {messageId} AND m."ThreadRootId" IS NULL
            WHERE c."Id" = {id} AND c."Kind" = {(int)ConversationKind.Public}
            ON CONFLICT ("ConversationId", "UserId") DO UPDATE
            SET "LastReadMessageId" = CASE
                WHEN "ChatConversationMembers"."LastReadMessageId" < excluded."LastReadMessageId"
                THEN excluded."LastReadMessageId" ELSE "ChatConversationMembers"."LastReadMessageId" END
            """, cancellationToken);
        if (affected > 0)
            return true;

        return await context.ChatConversationMembers.Where(m => m.ConversationId == id && m.UserId == userId &&
            context.ChatMessages.Any(message => message.ConversationId == id && message.Id == messageId && message.ThreadRootId == null))
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.LastReadMessageId,
                m => m.LastReadMessageId < messageId ? messageId : m.LastReadMessageId), cancellationToken) > 0;
    }
}
