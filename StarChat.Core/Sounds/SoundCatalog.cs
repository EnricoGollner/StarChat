namespace StarChat.Core.Sounds
{
    /// <summary>Um efeito sonoro da lista fixa. O som em si é sintetizado no navegador (chatSounds.js) a partir do <see cref="Id"/>.</summary>
    public sealed record ChatSound(string Id, string Label, string Emoji)
    {
        /// <summary>Texto que acompanha a mensagem do som: é o que aparece no histórico e nas respostas. Não dispara o som (quem dispara é o SoundKey).</summary>
        public string MessageText => $"{Emoji} {Label}";
    }

    /// <summary>Lista fixa de sons que o usuário pode enviar no chat e que tocam em quem os recebe.</summary>
    public static class SoundCatalog
    {
        /// <summary>Tamanho máximo de um <see cref="ChatSound.Id"/>, que é o tamanho da coluna SoundKey da mensagem.</summary>
        public const int MaxIdLength = 32;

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

        public static ChatSound? FromId(string? id) => All.FirstOrDefault(s => s.Id == id);
    }
}
