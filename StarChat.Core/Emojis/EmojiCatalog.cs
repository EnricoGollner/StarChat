using System.Text.Json;

namespace StarChat.Core.Emojis
{
    public sealed record EmojiEntry(string Symbol, string Name, string Keywords);
    public sealed record EmojiGroup(string Name, EmojiEntry[] Emojis);

    public static class EmojiCatalog
    {
        private static readonly Lazy<EmojiGroup[]> Catalog = new(() =>
        {
            using Stream stream = typeof(EmojiCatalog).Assembly.GetManifestResourceStream(
                "StarChat.Core.Emojis.catalog.json")!;
            return JsonSerializer.Deserialize<EmojiGroup[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        });

        public static IReadOnlyList<EmojiGroup> Groups => Catalog.Value;

        public static IReadOnlyDictionary<string, EmojiEntry> BySymbol => Symbols.Value;

        private static readonly Lazy<Dictionary<string, EmojiEntry>> Symbols = new(
            () => Groups.SelectMany(group => group.Emojis).ToDictionary(emoji => emoji.Symbol, StringComparer.Ordinal));
    }
}
