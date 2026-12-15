using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Chat
{
    /// <summary>Enquete de uma mensagem, com os votantes de cada opção (a conversa é aberta, então os votos não são anônimos).</summary>
    public sealed class PollDTO
    {
        public const int MaxQuestionLength = 200;
        public const int MaxOptionLength = 100;
        public const int MinOptions = 2;
        public const int MaxOptions = 10;

        public string Question { get; set; } = string.Empty;
        public bool AllowMultiple { get; set; }
        public DateTime? ClosesAt { get; set; }
        public DateTime? ClosedAt { get; set; }
        public List<PollOptionDTO> Options { get; set; } = [];

        /// <summary>Encerrada pelo autor ou pelo prazo.</summary>
        public bool IsClosed(DateTime now) => ClosedAt != null || (ClosesAt != null && ClosesAt <= now);

        /// <summary>Quantidade de pessoas distintas que votaram.</summary>
        public int TotalVoters => Options.SelectMany(o => o.VoterIds).Distinct().Count();
    }

    public sealed class PollOptionDTO
    {
        public long Id { get; set; }
        public string Text { get; set; } = string.Empty;
        public List<string> VoterIds { get; set; } = [];
    }

    public sealed class CreatePollDTO
    {
        [Required, StringLength(PollDTO.MaxQuestionLength)]
        public string Question { get; set; } = string.Empty;

        [Required, MinLength(PollDTO.MinOptions), MaxLength(PollDTO.MaxOptions)]
        public List<string> Options { get; set; } = [];

        public bool AllowMultiple { get; set; }

        /// <summary>Encerramento programado (UTC), opcional; deve estar no futuro.</summary>
        public DateTime? ClosesAt { get; set; }
    }

    /// <summary>Conjunto completo de opções escolhidas pelo usuário (substitui o voto anterior); vazio remove o voto.</summary>
    public sealed record VotePollDTO([Required] List<long> OptionIds);

    /// <summary>Estado atual da enquete após um voto ou encerramento, enviado a todos os conectados.</summary>
    public sealed record PollUpdateDTO(long MessageId, long ConversationId, PollDTO Poll);
}
