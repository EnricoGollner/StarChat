using StarChat.Core;
using System.Text;
using SkiaSharp;

namespace StarChat.API.Utils
{
    /// <summary>
    /// Valida extensão, tipo MIME e conteúdo dos anexos.
    /// </summary>
    public static class FileValidator
    {
        /// <summary>Verifica o início do arquivo contra uma assinatura que não é um prefixo fixo (deslocamento ou máscara).</summary>
        private delegate bool SignatureMatcher(ReadOnlySpan<byte> header);

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private static readonly Dictionary<string, SignatureMatcher> AudioSignatures = new(StringComparer.OrdinalIgnoreCase)
        {
            // EBML (WebM/Matroska).
            [".webm"] = header => header.StartsWith(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }),
            // "OggS".
            [".ogg"] = header => header.StartsWith("OggS"u8),
            // "ftyp" no deslocamento 4 (caixa inicial do contêiner MP4/M4A).
            [".m4a"] = header => header.Length >= 8 && header.Slice(4, 4).SequenceEqual("ftyp"u8),
            // Tag ID3 ou sincronismo de quadro MPEG (FF Fx: 11 bits de sincronismo).
            [".mp3"] = header => header.StartsWith("ID3"u8) || (header.Length >= 2 && header[0] == 0xFF && (header[1] & 0xE0) == 0xE0),
        };

        private static readonly Dictionary<string, byte[][]> Signatures = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
            [".jpg"] = [[0xFF, 0xD8, 0xFF]],
            [".jpeg"] = [[0xFF, 0xD8, 0xFF]],
            [".jfif"] = [[0xFF, 0xD8, 0xFF]],
            // "GIF87a" e "GIF89a".
            [".gif"] = [[0x47, 0x49, 0x46, 0x38, 0x37, 0x61], [0x47, 0x49, 0x46, 0x38, 0x39, 0x61]],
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

        /// <returns>Mensagem de erro, ou null quando o arquivo é válido.</returns>
        public static async Task<string?> ValidateAsync(IFormFile file, CancellationToken cancellationToken)
        {
            string extension = Path.GetExtension(file.FileName);

            if (!AttachmentRules.IsExtensionAllowed(extension))
                return $"'{file.FileName}': tipo de arquivo não permitido (permitidos: {AttachmentRules.AllowedExtensionsDescription}).";

            if (!AttachmentRules.IsContentTypeAllowed(extension, file.ContentType))
                return $"'{file.FileName}': o tipo MIME '{file.ContentType}' não corresponde à extensão.";

            if (file.Length == 0)
                return $"'{file.FileName}': arquivo vazio.";

            await using Stream stream = file.OpenReadStream();

            if (AttachmentRules.IsSourceCodeExtension(extension))
                return await ValidateSourceCodeAsync(file.FileName, stream, cancellationToken);

            if (extension.Equals(".svg", StringComparison.OrdinalIgnoreCase))
                return await ValidateSvgAsync(file.FileName, stream, cancellationToken);

            byte[] header = new byte[8];
            int read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);

            bool matches = AudioSignatures.TryGetValue(extension, out SignatureMatcher? matcher)
                ? matcher(header.AsSpan(0, read))
                : Signatures[extension].Any(signature =>
                    read >= signature.Length && header.AsSpan(0, signature.Length).SequenceEqual(signature));

            return matches ? null : $"'{file.FileName}': o conteúdo não corresponde ao tipo do arquivo.";
        }

        public static async Task<string?> ValidateStickerAsync(IFormFile file, CancellationToken cancellationToken)
        {
            if (file.Length <= 0 || file.Length > AttachmentRules.MaxStickerSizeBytes)
                return "A figurinha precisa ter entre 1 byte e 512 KB.";

            SKEncodedImageFormat? expectedFormat = (Path.GetExtension(file.FileName).ToLowerInvariant(), file.ContentType.ToLowerInvariant()) switch
            {
                (".png", "image/png") => SKEncodedImageFormat.Png,
                (".webp", "image/webp") => SKEncodedImageFormat.Webp,
                _ => null
            };

            if (expectedFormat == null)
                return "Envie a figurinha em PNG ou WebP.";

            await using Stream source = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await source.CopyToAsync(buffer, cancellationToken);
            using SKData encoded = SKData.CreateCopy(buffer.ToArray());
            using SKCodec? codec = SKCodec.Create(encoded);
            if (codec == null || codec.EncodedFormat != expectedFormat)
                return "O conteúdo não corresponde ao formato da figurinha.";

            SKImageInfo info = codec.Info;
            if (info.Width is <= 0 or > AttachmentRules.MaxStickerDimension ||
                info.Height is <= 0 or > AttachmentRules.MaxStickerDimension)
                return $"A figurinha pode ter até {AttachmentRules.MaxStickerDimension} pixels de largura e altura.";

            using var bitmap = new SKBitmap(info);
            return codec.GetPixels(info, bitmap.GetPixels()) == SKCodecResult.Success
                ? null
                : "Não foi possível ler a figurinha.";
        }

        /// <summary>Valida a foto de perfil já lida em memória: JPEG (inclusive .jfif) ou PNG, até <see cref="AttachmentRules.MaxAvatarSizeBytes"/> e decodificável.</summary>
        /// <returns>Mensagem de erro, ou null quando a imagem é válida.</returns>
        public static string? ValidateAvatar(string fileName, string contentType, byte[] content)
        {
            if (content.Length == 0 || content.Length > AttachmentRules.MaxAvatarSizeBytes)
                return $"A foto precisa ter entre 1 byte e {AttachmentRules.MaxAvatarSizeBytes / (1024 * 1024)} MB.";

            string extension = Path.GetExtension(fileName).ToLowerInvariant();
            SKEncodedImageFormat? expectedFormat = extension switch
            {
                ".jpg" or ".jpeg" or ".jfif" => SKEncodedImageFormat.Jpeg,
                ".png" => SKEncodedImageFormat.Png,
                _ => null
            };

            // Os tipos MIME aceitos por extensão são os mesmos dos anexos (inclui image/jfif e image/pjpeg para .jfif).
            if (expectedFormat == null || !AttachmentRules.IsContentTypeAllowed(extension, contentType))
                return "Envie a foto em JPEG, JFIF ou PNG.";

            using SKData encoded = SKData.CreateCopy(content);
            using SKCodec? codec = SKCodec.Create(encoded);
            if (codec == null || codec.EncodedFormat != expectedFormat)
                return "O conteúdo não corresponde ao formato da foto.";

            SKImageInfo info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0)
                return "Não foi possível ler a foto.";
            // Evita que uma imagem pequena em bytes, mas enorme em pixels, esgote a memória ao ser decodificada.
            if (info.Width > AttachmentRules.MaxAvatarSourceDimension || info.Height > AttachmentRules.MaxAvatarSourceDimension)
                return $"A foto pode ter até {AttachmentRules.MaxAvatarSourceDimension} pixels de largura e altura.";

            using var bitmap = new SKBitmap(info);
            return codec.GetPixels(info, bitmap.GetPixels()) == SKCodecResult.Success ? null : "Não foi possível ler a foto.";
        }

        private static async Task<string?> ValidateSourceCodeAsync(string fileName, Stream stream, CancellationToken cancellationToken)
        {
            string invalidText = $"'{fileName}': o código-fonte deve ser um arquivo de texto UTF-8.";
            using var reader = new StreamReader(stream, StrictUtf8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            char[] buffer = new char[4096];

            try
            {
                int read;
                while ((read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        char character = buffer[i];
                        if (char.IsControl(character) && character is not ('\t' or '\r' or '\n' or '\f'))
                            return invalidText;
                    }
                }
            }
            catch (DecoderFallbackException)
            {
                return invalidText;
            }

            return null;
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
