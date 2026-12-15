using MudBlazor;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat
{
    /// <summary>Converte a chave de ícone de uma sala (<see cref="RoomAppearance.Icons"/>) no ícone Material e dá o rótulo em português.</summary>
    public static class RoomIcons
    {
        public static string Resolve(string? key) => key switch
        {
            "star" => Icons.Material.Filled.Star,
            "favorite" => Icons.Material.Filled.Favorite,
            "code" => Icons.Material.Filled.Code,
            "work" => Icons.Material.Filled.Work,
            "school" => Icons.Material.Filled.School,
            "games" => Icons.Material.Filled.SportsEsports,
            "music" => Icons.Material.Filled.MusicNote,
            "coffee" => Icons.Material.Filled.Coffee,
            "bug" => Icons.Material.Filled.BugReport,
            "idea" => Icons.Material.Filled.Lightbulb,
            "campaign" => Icons.Material.Filled.Campaign,
            _ => Icons.Material.Filled.Tag,
        };

        public static string Label(string key) => key switch
        {
            "tag" => "Canal", "star" => "Estrela", "favorite" => "Coração", "code" => "Código", "work" => "Trabalho",
            "school" => "Estudos", "games" => "Jogos", "music" => "Música", "coffee" => "Café", "bug" => "Bugs",
            "idea" => "Ideias", "campaign" => "Avisos", _ => key,
        };

        /// <summary>Ícone da sala: o escolhido, ou o padrão do tipo (cadeado nas restritas, # nas públicas).</summary>
        public static string For(ConversationDTO conversation) =>
            conversation.Icon != null ? Resolve(conversation.Icon)
            : conversation.Kind == ConversationKind.Direct ? Icons.Material.Filled.Person
            : conversation.Kind == ConversationKind.Restricted ? Icons.Material.Filled.Lock
            : Icons.Material.Filled.Tag;
    }
}
