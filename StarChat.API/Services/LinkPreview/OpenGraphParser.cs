using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace StarChat.API.Services.LinkPreview
{
    /// <summary>Metadados extraídos do HTML. Todos os textos já saem decodificados, sem controle e truncados.</summary>
    public sealed record OpenGraphData(string? Title, string? Description, string? SiteName, string? Image);

    /// <summary>Extrai título e Open Graph do HTML com regex (sem executar nem interpretar o documento).</summary>
    public static partial class OpenGraphParser
    {
        public const int MaxTitle = 150, MaxDescription = 300, MaxSiteName = 60;

        public static OpenGraphData Parse(string html)
        {
            // Só o <head> interessa; cortar evita varrer documentos grandes.
            int bodyAt = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
            if (bodyAt > 0) html = html[..bodyAt];

            var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match tag in MetaTag().Matches(html))
            {
                string? key = null, content = null;
                foreach (Match attr in Attribute().Matches(tag.Value))
                {
                    string name = attr.Groups[1].Value.ToLowerInvariant();
                    string value = attr.Groups[2].Success ? attr.Groups[2].Value : attr.Groups[3].Value;
                    if (name is "property" or "name") key ??= value.Trim().ToLowerInvariant();
                    else if (name == "content") content = value;
                }
                if (key is not null && content is not null) meta.TryAdd(key, content);
            }

            string? title = Clean(Get(meta, "og:title", "twitter:title"), MaxTitle);
            if (title is null)
            {
                var m = TitleTag().Match(html);
                if (m.Success) title = Clean(m.Groups[1].Value, MaxTitle);
            }
            return new OpenGraphData(title,
                Clean(Get(meta, "og:description", "twitter:description", "description"), MaxDescription),
                Clean(Get(meta, "og:site_name"), MaxSiteName),
                Get(meta, "og:image", "og:image:url", "twitter:image")?.Trim());
        }

        private static string? Get(Dictionary<string, string> meta, params string[] keys) =>
            keys.Select(k => meta.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        internal static string? Clean(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string text = WebUtility.HtmlDecode(value);
            var sb = new StringBuilder(text.Length);
            foreach (char c in text) sb.Append(char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c);
            text = Whitespace().Replace(sb.ToString(), " ").Trim();
            if (text.Length == 0) return null;
            return text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";
        }

        [GeneratedRegex("""<meta\b(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
        private static partial Regex MetaTag();

        [GeneratedRegex("""([a-zA-Z:_-]+)\s*=\s*(?:"([^"]*)"|'([^']*)')""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
        private static partial Regex Attribute();

        [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
        private static partial Regex TitleTag();

        [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
        private static partial Regex Whitespace();
    }
}
