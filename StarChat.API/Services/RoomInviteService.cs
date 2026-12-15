using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;
using System.Security.Cryptography;

namespace StarChat.API.Services;

/// <summary>
/// Convites por código para salas restritas. Só o dono (ou um administrador que enxerga a sala) gera, lista e revoga;
/// qualquer usuário disponível entra com o código. Salas públicas e conversas diretas não usam convite.
/// </summary>
public sealed class RoomInviteService(AppDBContext context, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private IQueryable<ChatConversation> ManagedRestricted(long roomId, string userId, bool admin) =>
        context.ChatConversations.Where(c => c.Id == roomId && c.Kind == ConversationKind.Restricted)
            .Where(ConversationService.ManagedBy(userId, admin));

    public static string NewCode()
    {
        Span<char> chars = stackalloc char[RoomInviteRules.CodeLength];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = RoomInviteRules.Alphabet[RandomNumberGenerator.GetInt32(RoomInviteRules.Alphabet.Length)];
        return new string(chars);
    }

    private static RoomInviteDTO ToDto(ChatRoomInvite invite, DateTime now) => new(invite.Id, invite.Code, invite.CreatedAt,
        invite.ExpiresAt, invite.MaxUses, invite.Uses, IsActive(invite, now));

    private static bool IsActive(ChatRoomInvite invite, DateTime now) => invite.RevokedAt == null
        && (invite.ExpiresAt == null || invite.ExpiresAt > now) && (invite.MaxUses == null || invite.Uses < invite.MaxUses);

    /// <summary>Convites ativos da sala, do mais novo ao mais antigo; nulo se o usuário não gerencia a sala.</summary>
    public async Task<List<RoomInviteDTO>?> List(long roomId, string userId, bool admin, CancellationToken cancellationToken)
    {
        if (!await ManagedRestricted(roomId, userId, admin).AnyAsync(cancellationToken))
            return null;

        var now = _clock.GetUtcNow().UtcDateTime;
        var invites = await context.ChatRoomInvites.AsNoTracking().Where(i => i.ConversationId == roomId && i.RevokedAt == null)
            .OrderByDescending(i => i.Id).ToListAsync(cancellationToken);
        return invites.Where(i => IsActive(i, now)).Select(i => ToDto(i, now)).ToList();
    }

    /// <summary>Gera um convite novo; nulo se o usuário não gerencia a sala ou a sala já tem convites demais.</summary>
    public async Task<RoomInviteDTO?> Create(long roomId, string userId, bool admin, CreateRoomInviteDTO request, CancellationToken cancellationToken)
    {
        if (request.ExpiresInHours is < 1 or > RoomInviteRules.MaxExpiryHours || request.MaxUses is < 1 or > RoomInviteRules.MaxUsesLimit)
            return null;
        if (!await ManagedRestricted(roomId, userId, admin).AnyAsync(cancellationToken))
            return null;

        var now = _clock.GetUtcNow().UtcDateTime;
        int active = (await context.ChatRoomInvites.AsNoTracking().Where(i => i.ConversationId == roomId && i.RevokedAt == null)
            .ToListAsync(cancellationToken)).Count(i => IsActive(i, now));
        if (active >= RoomInviteRules.MaxActivePerRoom)
            return null;

        var invite = new ChatRoomInvite
        {
            ConversationId = roomId,
            Code = NewCode(),
            CreatedById = userId,
            CreatedAt = now,
            ExpiresAt = request.ExpiresInHours is { } hours ? now.AddHours(hours) : null,
            MaxUses = request.MaxUses
        };
        context.ChatRoomInvites.Add(invite);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(invite, now);
    }

    public async Task<bool> Revoke(long roomId, long inviteId, string userId, bool admin, CancellationToken cancellationToken)
    {
        if (!await ManagedRestricted(roomId, userId, admin).AnyAsync(cancellationToken))
            return false;

        var now = _clock.GetUtcNow().UtcDateTime;
        return await context.ChatRoomInvites.Where(i => i.Id == inviteId && i.ConversationId == roomId && i.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.RevokedAt, now), cancellationToken) > 0;
    }

    /// <summary>
    /// Entra na sala com o código ou o link. Quem já participa só recebe o id da sala, sem gastar um uso. O uso é consumido
    /// numa única atualização condicional, então o limite vale mesmo com várias pessoas entrando ao mesmo tempo.
    /// </summary>
    public async Task<Result<long>> Join(string userId, string? input, CancellationToken cancellationToken)
    {
        if (RoomInviteRules.ExtractCode(input) is not { } code)
            return Result<long>.Fail(RoomInviteRules.InvalidMessage);

        var now = _clock.GetUtcNow().UtcDateTime;
        var invite = await context.ChatRoomInvites.AsNoTracking().Where(i => i.Code == code)
            .Where(i => context.ChatConversations.Any(c => c.Id == i.ConversationId && c.Kind == ConversationKind.Restricted))
            .SingleOrDefaultAsync(cancellationToken);
        if (invite == null || !IsActive(invite, now))
            return Result<long>.Fail(RoomInviteRules.InvalidMessage);

        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user == null || UserAdminService.IsBanned(user))
            return Result<long>.Fail(RoomInviteRules.InvalidMessage);

        if (await context.ChatConversationMembers.AnyAsync(m => m.ConversationId == invite.ConversationId && m.UserId == userId, cancellationToken))
            return Result<long>.Ok(invite.ConversationId);

        // O membro entra primeiro (ON CONFLICT DO NOTHING); o uso só é consumido se a linha foi de fato inserida, então
        // uma entrada repetida/simultânea do mesmo usuário não gasta usos. Tudo na mesma transação: sem uso disponível, desfaz.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        int inserted = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "ChatConversationMembers" ("ConversationId", "UserId", "LastReadMessageId", "Muted")
            VALUES ({invite.ConversationId}, {userId}, 0, {false})
            ON CONFLICT ("ConversationId", "UserId") DO NOTHING
            """, cancellationToken);
        if (inserted == 1
            && await context.ChatRoomInvites.Where(i => i.Id == invite.Id && i.RevokedAt == null
                    && (i.ExpiresAt == null || i.ExpiresAt > now) && (i.MaxUses == null || i.Uses < i.MaxUses))
                .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.Uses, i => i.Uses + 1), cancellationToken) == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Result<long>.Fail(RoomInviteRules.InvalidMessage);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result<long>.Ok(invite.ConversationId);
    }
}
