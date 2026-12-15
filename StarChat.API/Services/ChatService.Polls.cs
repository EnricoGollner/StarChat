using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using StarChat.API.Data.Entities.Chat;
using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services;

public partial class ChatService
{
    public const string PollNotFoundMessage = "Enquete não encontrada.";
    public const string PollClosedMessage = "A enquete está encerrada.";
    public const string PollForbiddenMessage = "Só quem criou a enquete pode encerrá-la.";

    /// <summary>
    /// Cria a enquete como uma mensagem da conversa (o texto da mensagem é a pergunta, o que mantém busca, resposta e notificações).
    /// A autorização (acesso à conversa, bloqueio) é do chamador; aqui só se validam os dados.
    /// </summary>
    public async Task<Result<ChatMessageResponseDTO>> CreatePoll(string userId, CreatePollDTO request, CancellationToken cancellationToken,
        long conversationId = ConversationDTO.GeneralId)
    {
        string question = (request.Question ?? string.Empty).Trim();
        if (question.Length == 0 || question.Length > PollDTO.MaxQuestionLength)
            return Result<ChatMessageResponseDTO>.Fail($"Informe a pergunta (até {PollDTO.MaxQuestionLength} caracteres).");

        var options = (request.Options ?? []).Select(o => (o ?? string.Empty).Trim()).Where(o => o.Length > 0).ToList();
        if (options.Count < PollDTO.MinOptions || options.Count > PollDTO.MaxOptions)
            return Result<ChatMessageResponseDTO>.Fail($"A enquete precisa de {PollDTO.MinOptions} a {PollDTO.MaxOptions} opções.");
        if (options.Any(o => o.Length > PollDTO.MaxOptionLength))
            return Result<ChatMessageResponseDTO>.Fail($"Cada opção pode ter até {PollDTO.MaxOptionLength} caracteres.");
        if (options.Select(o => o.ToLowerInvariant()).Distinct().Count() != options.Count)
            return Result<ChatMessageResponseDTO>.Fail("As opções não podem se repetir.");

        // Npgsql só aceita Kind=Utc em timestamptz: Unspecified é tratado como UTC; Local é convertido.
        DateTime? closesAt = request.ClosesAt is { } requested
            ? requested.Kind switch
            {
                DateTimeKind.Unspecified => DateTime.SpecifyKind(requested, DateTimeKind.Utc),
                DateTimeKind.Local => requested.ToUniversalTime(),
                _ => requested
            }
            : null;
        if (closesAt != null && closesAt <= DateTime.UtcNow)
            return Result<ChatMessageResponseDTO>.Fail("O encerramento deve ser uma data futura.");

        var message = new ChatMessage
        {
            ConversationId = conversationId,
            UserId = userId,
            Content = question,
            SentAt = DateTime.UtcNow,
            Poll = new ChatPoll
            {
                Question = question,
                AllowMultiple = request.AllowMultiple,
                ClosesAt = closesAt,
                Options = options.Select((text, index) => new ChatPollOption { Position = index, Text = text }).ToList()
            }
        };
        context.ChatMessages.Add(message);
        await context.SaveChangesAsync(cancellationToken);

        var response = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.Id == message.Id)).SingleAsync(cancellationToken);
        return Result<ChatMessageResponseDTO>.Ok(response);
    }

    /// <summary>
    /// Define as opções escolhidas pelo usuário (troca o voto anterior; lista vazia remove o voto). Em enquete de escolha única
    /// só uma opção é aceita; cada opção recebe no máximo um voto por usuário. A autorização é do chamador.
    /// </summary>
    public async Task<Result<PollUpdateDTO>> VotePoll(string userId, long messageId, IReadOnlyCollection<long> optionIds,
        CancellationToken cancellationToken, long conversationId = ConversationDTO.GeneralId)
    {
        if (optionIds.Count > PollDTO.MaxOptions)
            return Result<PollUpdateDTO>.Fail("Opção inválida.");
        var chosen = optionIds.Distinct().ToList();
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            // Trava compartilhada da enquete (o encerramento pede a exclusiva) + trava exclusiva por (usuário, enquete):
            // votos simultâneos do mesmo usuário se serializam e nenhum voto entra depois do encerramento.
            await LockPoll(messageId, userId, cancellationToken);

            var poll = await context.ChatPolls.AsNoTracking()
                .Where(p => p.MessageId == messageId && context.ChatMessages.Any(m => m.Id == messageId && m.ConversationId == conversationId))
                .Select(p => new { p.AllowMultiple, p.ClosesAt, p.ClosedAt }).SingleOrDefaultAsync(cancellationToken);
            if (poll == null)
                return Result<PollUpdateDTO>.Fail(PollNotFoundMessage);
            if (poll.ClosedAt != null || (poll.ClosesAt != null && poll.ClosesAt <= DateTime.UtcNow))
                return Result<PollUpdateDTO>.Fail(PollClosedMessage);
            if (chosen.Count > 1 && !poll.AllowMultiple)
                return Result<PollUpdateDTO>.Fail("Esta enquete aceita apenas uma opção.");

            var validIds = await context.ChatPollOptions.Where(o => o.PollMessageId == messageId).Select(o => o.Id).ToListAsync(cancellationToken);
            if (chosen.Any(id => !validIds.Contains(id)))
                return Result<PollUpdateDTO>.Fail("Opção inválida.");

            await context.ChatPollVotes.Where(v => v.UserId == userId && validIds.Contains(v.OptionId)).ExecuteDeleteAsync(cancellationToken);
            // O delete em massa não passa pelo rastreamento: solta votos já rastreados para a mesma chave não colidirem.
            foreach (var stale in context.ChangeTracker.Entries<ChatPollVote>().Where(e => e.Entity.UserId == userId && validIds.Contains(e.Entity.OptionId)).ToList())
                stale.State = EntityState.Detached;
            context.ChatPollVotes.AddRange(chosen.Select(id => new ChatPollVote { OptionId = id, UserId = userId }));
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // Dois envios simultâneos do mesmo usuário: o segundo bate na chave (opção, usuário).
            logger.LogWarning(exception, "Conflito ao registrar o voto do usuário {UserId} na enquete {MessageId}.", userId, messageId);
            return Result<PollUpdateDTO>.Fail("Não foi possível registrar o voto. Tente novamente.");
        }

        return await ReadPollUpdate(messageId, conversationId, cancellationToken);
    }

    /// <summary>Encerra a enquete. Só o autor pode; encerrar de novo mantém o horário original.</summary>
    public async Task<Result<PollUpdateDTO>> ClosePoll(string userId, long messageId, CancellationToken cancellationToken,
        long conversationId = ConversationDTO.GeneralId)
    {
        var owner = await context.ChatPolls.AsNoTracking()
            .Where(p => p.MessageId == messageId)
            .Join(context.ChatMessages.Where(m => m.ConversationId == conversationId), p => p.MessageId, m => m.Id, (p, m) => m.UserId)
            .Select(authorId => new { AuthorId = authorId }).SingleOrDefaultAsync(cancellationToken);
        if (owner == null)
            return Result<PollUpdateDTO>.Fail(PollNotFoundMessage);
        if (owner.AuthorId != userId)
            return Result<PollUpdateDTO>.Fail(PollForbiddenMessage);

        await using (var transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            // Trava exclusiva da enquete: espera os votos em andamento e bloqueia os novos até o commit.
            await LockPoll(messageId, null, cancellationToken);
            DateTime now = DateTime.UtcNow;
            await context.ChatPolls.Where(p => p.MessageId == messageId && p.ClosedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.ClosedAt, now), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await ReadPollUpdate(messageId, conversationId, cancellationToken);
    }

    /// <summary>
    /// Travas de aconselhamento do PostgreSQL, liberadas no fim da transação. Com <paramref name="userId"/> (voto): compartilhada na
    /// enquete e exclusiva em (usuário, enquete). Sem ele (encerramento): exclusiva na enquete. Em outros provedores (SQLite dos testes), nada.
    /// </summary>
    private async Task LockPoll(long messageId, string? userId, CancellationToken cancellationToken)
    {
        if (!context.Database.IsNpgsql())
            return;

        string pollKey = "poll:" + messageId;
        if (userId == null)
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({pollKey}, 0))", cancellationToken);
            return;
        }

        string voteKey = pollKey + ":user:" + userId;
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({pollKey}, 0))", cancellationToken);
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({voteKey}, 0))", cancellationToken);
    }

    private async Task<Result<PollUpdateDTO>> ReadPollUpdate(long messageId, long conversationId, CancellationToken cancellationToken)
    {
        var poll = await ToResponse(context.ChatMessages.AsNoTracking().Where(m => m.Id == messageId && m.ConversationId == conversationId))
            .Select(m => m.Poll).SingleOrDefaultAsync(cancellationToken);
        return poll == null
            ? Result<PollUpdateDTO>.Fail(PollNotFoundMessage)
            : Result<PollUpdateDTO>.Ok(new PollUpdateDTO(messageId, conversationId, poll));
    }
}
