namespace StarChat.API.Data.Entities.Chat
{
    /// <summary>Enquete de uma mensagem (relação 1 para 1: a chave é o id da mensagem; apagar a mensagem apaga a enquete).</summary>
    public sealed class ChatPoll
    {
        public long MessageId { get; set; }
        public string Question { get; set; } = null!;
        public bool AllowMultiple { get; set; }

        /// <summary>Encerramento programado (UTC); depois disso a enquete não aceita votos.</summary>
        public DateTime? ClosesAt { get; set; }

        /// <summary>Encerramento manual pelo autor (UTC).</summary>
        public DateTime? ClosedAt { get; set; }

        public List<ChatPollOption> Options { get; set; } = [];

        public bool IsClosed(DateTime now) => ClosedAt != null || (ClosesAt != null && ClosesAt <= now);
    }

    public sealed class ChatPollOption
    {
        public long Id { get; set; }
        public long PollMessageId { get; set; }
        public int Position { get; set; }
        public string Text { get; set; } = null!;
        public List<ChatPollVote> Votes { get; set; } = [];
    }

    /// <summary>Voto de um usuário em uma opção; a chave (opção, usuário) garante um voto por opção.</summary>
    public sealed class ChatPollVote
    {
        public long OptionId { get; set; }
        public string UserId { get; set; } = null!;
    }
}
