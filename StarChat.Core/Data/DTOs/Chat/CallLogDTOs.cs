namespace StarChat.Core.Data.DTOs.Chat
{
    /// <summary>
    /// Como terminou uma chamada de voz 1:1 que ficou registrada na conversa direta. Gravado no banco: os valores não podem mudar.
    /// </summary>
    public enum CallOutcome
    {
        /// <summary>Ninguém atendeu: quem ligou desistiu, a aba dele fechou ou passou o prazo.</summary>
        Missed = 1,
        /// <summary>Quem recebeu recusou.</summary>
        Declined = 2,
    }

    /// <summary>Pedido de quem ligou para registrar a chamada não atendida. O texto da mensagem é do servidor.</summary>
    /// <param name="CallId">Id da chamada no Blazor: a mesma chamada é registrada uma única vez.</param>
    public sealed record RecordCallDTO(Guid CallId, CallOutcome Outcome)
    {
        /// <summary>Texto da mensagem, usado também na busca, nas prévias e nas notificações.</summary>
        public static string Text(CallOutcome outcome) => outcome == CallOutcome.Declined ? "📞 Chamada recusada" : "📞 Chamada perdida";
    }
}
