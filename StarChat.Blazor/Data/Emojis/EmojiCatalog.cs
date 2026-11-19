using System.Text.Json;

namespace StarChat.Blazor.Data.Emojis
{
    internal sealed record EmojiEntry(string Symbol, string Name, string Keywords);
    internal sealed record EmojiGroup(string Name, EmojiEntry[] Emojis);

    internal static class EmojiCatalog
    {
        private static readonly Lazy<EmojiGroup[]> Catalog = new(() =>
        {
            using Stream stream = typeof(EmojiCatalog).Assembly.GetManifestResourceStream(
                "StarChat.Blazor.Data.Emojis.catalog.json")!;
            return JsonSerializer.Deserialize<EmojiGroup[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        });

        public static IReadOnlyList<EmojiGroup> Groups => Catalog.Value;

        public static IReadOnlyDictionary<string, EmojiEntry> BySymbol => Symbols.Value;

        private static readonly Lazy<Dictionary<string, EmojiEntry>> Symbols = new(
            () => Groups.SelectMany(group => group.Emojis).ToDictionary(emoji => emoji.Symbol, StringComparer.Ordinal));
    }
}
