using System.Text;
using System.Text.RegularExpressions;

namespace StarChat.Core.Data.DTOs.Chat;

/// <summary>Estilos de um trecho formatado. Combináveis, exceto <see cref="Code"/> e <see cref="Block"/>, que são literais.</summary>
[Flags]
public enum FormatStyle { None = 0, Bold = 1, Italic = 2, Code = 4, Block = 8 }

public static partial class ConversationText
{
    /// <summary>Trecho já seguro: texto puro (nunca HTML), estilo e, se for link, a URL http/https.</summary>
    public readonly record struct FormatSegment(string Text, FormatStyle Style, string? Url = null);

    private const int MaxFormatDepth = 3;
    private static readonly char[] LinkTrailing = ['.', ',', ';', ':', '!', '?', ')', ']', '*', '_', '`', '~'];

    /// <summary>
    /// Markdown limitado: **negrito**, *itálico* / _itálico_, `código`, blocos ```código``` e links http/https.
    /// Menções viram "@Nome". O resultado só contém texto; quem renderiza deve escapar (Razor já escapa).
    /// </summary>
    public static List<FormatSegment> Format(string? text)
    {
        var result = new List<FormatSegment>();
        if (string.IsNullOrEmpty(text)) return result;
        int pos = 0;
        while (pos < text.Length)
        {
            int open = text.IndexOf("```", pos, StringComparison.Ordinal);
            int close = open < 0 ? -1 : text.IndexOf("```", open + 3, StringComparison.Ordinal);
            if (open < 0 || close < 0)
            {
                ParseInline(text[pos..], FormatStyle.None, 0, result);
                break;
            }
            if (open > pos) ParseInline(text[pos..open], FormatStyle.None, 0, result);
            string code = text[(open + 3)..close].Trim('\r', '\n');
            if (code.Length > 0) result.Add(new FormatSegment(code, FormatStyle.Block));
            pos = close + 3;
        }
        return result;
    }

    private static void ParseInline(string text, FormatStyle style, int depth, List<FormatSegment> output)
    {
        var plain = new StringBuilder();
        void Flush()
        {
            if (plain.Length == 0) return;
            output.Add(new FormatSegment(plain.ToString(), style));
            plain.Clear();
        }

        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];

            if (c == '@')
            {
                var mention = MentionPattern().Match(text, i);
                if (mention.Success && mention.Index == i)
                {
                    plain.Append(DisplayText(mention.Value));
                    i += mention.Length;
                    continue;
                }
            }

            if ((c is 'h' or 'H') && (i == 0 || !char.IsLetterOrDigit(text[i - 1])))
            {
                var link = LinkPattern().Match(text, i);
                if (link.Success && link.Index == i)
                {
                    string url = link.Value.TrimEnd(LinkTrailing);
                    if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host)
                        && uri.Scheme is "http" or "https")
                    {
                        Flush();
                        output.Add(new FormatSegment(url, style, url));
                        i += url.Length;
                        continue;
                    }
                }
            }

            if (c == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i + 1 && text.IndexOf('\n', i, end - i) < 0)
                {
                    Flush();
                    output.Add(new FormatSegment(text[(i + 1)..end], style | FormatStyle.Code));
                    i = end + 1;
                    continue;
                }
            }

            if (depth < MaxFormatDepth && c is '*' or '_')
            {
                bool bold = c == '*' && i + 1 < text.Length && text[i + 1] == '*';
                int len = bold ? 2 : 1;
                int end = FindClose(text, i, c, len);
                if (end > 0)
                {
                    Flush();
                    ParseInline(text[(i + len)..end], style | (bold ? FormatStyle.Bold : FormatStyle.Italic), depth + 1, output);
                    i = end + len;
                    continue;
                }
            }

            plain.Append(c);
            i++;
        }
        Flush();
    }

    // Retorna o índice do delimitador de fechamento, ou -1 quando o par não é válido.
    private static int FindClose(string text, int open, char marker, int len)
    {
        int innerStart = open + len;
        if (innerStart >= text.Length || char.IsWhiteSpace(text[innerStart])) return -1;
        if (marker == '_' && open > 0 && char.IsLetterOrDigit(text[open - 1])) return -1;

        string delimiter = new(marker, len);
        int from = innerStart;
        while (true)
        {
            int end = text.IndexOf(delimiter, from, StringComparison.Ordinal);
            if (end < 0) return -1;
            if (text.IndexOf('\n', innerStart, end - innerStart) >= 0) return -1;
            from = end + 1;
            if (end == innerStart || char.IsWhiteSpace(text[end - 1])) continue;
            // "*" simples não pode fechar no meio de "**".
            if (len == 1 && marker == '*' && end + 1 < text.Length && text[end + 1] == '*') { from = end + 2; continue; }
            if (marker == '_' && end + 1 < text.Length && char.IsLetterOrDigit(text[end + 1])) continue;
            return end;
        }
    }
}
