using System.Text;

namespace StarChat.API.Utils
{
    /// <summary>
    /// Valida anexos no servidor: extensão, tipo MIME declarado e assinatura (magic bytes) do conteúdo.
    /// </summary>
    public static class FileValidator
    {
        private const string Zip = "application/zip";
        private const string Octet = "application/octet-stream";

        private static readonly Dictionary<string, string[]> AllowedMimeTypesByExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = ["image/png"],
            [".jpg"] = ["image/jpeg", "image/jpg"],
            [".jpeg"] = ["image/jpeg", "image/jpg"],
            [".jfif"] = ["image/jpeg", "image/jpg", "image/pjpeg", "image/jfif"],
            [".svg"] = ["image/svg+xml"],
            [".pdf"] = ["application/pdf"],
            [".zip"] = [Zip, "application/x-zip-compressed", Octet],
            [".rar"] = ["application/vnd.rar", "application/x-rar-compressed", "application/rar", Octet],
        };

        private static readonly Dictionary<string, byte[][]> Signatures = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
            [".jpg"] = [[0xFF, 0xD8, 0xFF]],
            [".jpeg"] = [[0xFF, 0xD8, 0xFF]],
            [".jfif"] = [[0xFF, 0xD8, 0xFF]],
            [".pdf"] = [[0x25, 0x50, 0x44, 0x46, 0x2D]],
            [".zip"] = [[0x50, 0x4B, 0x03, 0x04], [0x50, 0x4B, 0x05, 0x06]],
            [".rar"] = [[0x52, 0x61, 0x72, 0x21, 0x1A, 0x07]],
        };

        // Elementos/construções de SVG que executam script ou referenciam conteúdo externo; "&#" e "<!ENTITY" evitam
        // ofuscar os demais com entidades (ex.: "&#106;avascript:").
        private static readonly string[] SvgBlockedTokens =
        [
            "<script", "javascript:", "<foreignObject", "<use", "<animate", "<set", "<iframe", "<embed", "<object", "&#", "<!ENTITY",
        ];

        public static string AllowedExtensionsDescription => "PNG, JPG, JFIF, SVG, PDF, ZIP, RAR";

        /// <returns>Mensagem de erro, ou null quando o arquivo é válido.</returns>
        public static async Task<string?> ValidateAsync(IFormFile file, CancellationToken cancellationToken)
        {
            string extension = Path.GetExtension(file.FileName);

            if (!AllowedMimeTypesByExtension.TryGetValue(extension, out string[]? mimeTypes))
                return $"'{file.FileName}': tipo de arquivo não permitido (permitidos: {AllowedExtensionsDescription}).";

            if (!mimeTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
                return $"'{file.FileName}': o tipo MIME '{file.ContentType}' não corresponde à extensão.";

            if (file.Length == 0)
                return $"'{file.FileName}': arquivo vazio.";

            await using Stream stream = file.OpenReadStream();

            if (extension.Equals(".svg", StringComparison.OrdinalIgnoreCase))
                return await ValidateSvgAsync(file.FileName, stream, cancellationToken);

            byte[] header = new byte[8];
            int read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);

            bool matches = Signatures[extension].Any(signature =>
                read >= signature.Length && header.AsSpan(0, signature.Length).SequenceEqual(signature));

            return matches ? null : $"'{file.FileName}': o conteúdo não corresponde ao tipo do arquivo.";
        }

        private static async Task<string?> ValidateSvgAsync(string fileName, Stream stream, CancellationToken cancellationToken)
        {
            // SVG é texto/XML e pode embutir scripts; um limite de leitura evita carregar arquivos enormes em memória.
            byte[] buffer = new byte[256 * 1024];
            int read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
            string content = Encoding.UTF8.GetString(buffer, 0, read);

            if (!content.Contains("<svg", StringComparison.OrdinalIgnoreCase))
                return $"'{fileName}': o conteúdo não corresponde a um SVG válido.";

            // Lista negra é só uma camada extra: o armazenamento também serve SVG como download e com CSP sandbox.
            bool hasActiveContent =
                SvgBlockedTokens.Any(token => content.Contains(token, StringComparison.OrdinalIgnoreCase)) ||
                System.Text.RegularExpressions.Regex.IsMatch(content, @"\son\w+\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                System.Text.RegularExpressions.Regex.IsMatch(content, @"href\s*=\s*[""']?\s*(data:|javascript)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            return hasActiveContent ? $"'{fileName}': SVG com conteúdo ativo (scripts/eventos) não é permitido." : null;
        }
    }
}
