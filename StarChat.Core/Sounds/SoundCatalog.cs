namespace StarChat.Core.Sounds
{
    /// <summary>Um efeito sonoro da lista fixa. O som em si é sintetizado no navegador (chatSounds.js) a partir do <see cref="Id"/>.</summary>
    public sealed record ChatSound(string Id, string Label, string Emoji)
    {
        /// <summary>Texto da mensagem que dispara o som. É o que aparece no histórico e nas respostas, sem precisar de campo novo no banco.</summary>
        public string MessageText => $"{Emoji} {Label}";
    }

    /// <summary>Lista fixa de sons que o usuário pode enviar no chat e que tocam em quem os recebe.</summary>
    public static class SoundCatalog
    {
        public static IReadOnlyList<ChatSound> All { get; } =
        [
            new("buzina", "Buzina", "📯"),
            new("aplausos", "Aplausos", "👏"),
            new("bateria", "Ba dum tss", "🥁"),
            new("sino", "Sino", "🔔"),
            new("alerta", "Alerta", "🚨"),
            new("moeda", "Moeda", "🪙"),
            new("erro", "Erro", "❌"),
            new("vitoria", "Vitória", "🏆"),
            new("pop", "Pop", "🫧"),
            new("sirene", "Sirene", "🚓"),
        ];

        /// <summary>Som cujo texto de mensagem é exatamente <paramref name="text"/>, ou null se a mensagem é um texto comum.</summary>
        public static ChatSound? FromMessageText(string? text) =>
            text == null ? null : All.FirstOrDefault(s => string.Equals(s.MessageText, text.Trim(), StringComparison.Ordinal));

        public static ChatSound? FromId(string? id) => All.FirstOrDefault(s => s.Id == id);
    }
}
