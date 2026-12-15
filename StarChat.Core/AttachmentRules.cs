namespace StarChat.Core
{
    public static class AttachmentRules
    {
        public const int MaxFiles = 10;
        public const int MaxFileSizeMb = 10;
        public const long MaxFileSizeBytes = MaxFileSizeMb * 1024L * 1024;
        public const int MaxStickerSizeBytes = 512 * 1024;
        public const int MaxStickerDimension = 512;
        public const int MaxUserStickers = 100;
        public const int MaxStickerNameLength = 100;

        /// <summary>Tamanho máximo do arquivo enviado como foto de perfil.</summary>
        public const int MaxAvatarSizeBytes = 5 * 1024 * 1024;

        /// <summary>Lado, em pixels, da foto de perfil quadrada gravada no storage.</summary>
        public const int AvatarSize = 256;

        /// <summary>Largura e altura, em pixels, da capa de perfil gravada no storage (proporção 3:1).</summary>
        public const int BannerWidth = 900;
        public const int BannerHeight = 300;

        /// <summary>Largura e altura máximas da imagem original enviada como foto de perfil.</summary>
        public const int MaxAvatarSourceDimension = 8000;
        public const string SourceCodeContentType = "text/plain";

        private static readonly Dictionary<string, string[]> MimeTypesByExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = ["image/png"],
            [".jpg"] = ["image/jpeg", "image/jpg"],
            [".jpeg"] = ["image/jpeg", "image/jpg"],
            [".jfif"] = ["image/jpeg", "image/jpg", "image/pjpeg", "image/jfif"],
            [".gif"] = ["image/gif"],
            [".svg"] = ["image/svg+xml"],
            [".pdf"] = ["application/pdf"],
            [".zip"] = ["application/zip", "application/x-zip-compressed", "application/octet-stream"],
            [".rar"] = ["application/vnd.rar", "application/x-rar-compressed", "application/rar", "application/octet-stream"],
            [".webm"] = ["audio/webm"],
            [".ogg"] = ["audio/ogg", "application/ogg"],
            [".m4a"] = ["audio/mp4", "audio/x-m4a", "audio/m4a"],
            [".mp3"] = ["audio/mpeg", "audio/mp3"],
        };

        private static readonly HashSet<string> SourceCodeExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".dart", ".cs", ".csx", ".cshtml", ".razor", ".fs", ".fsi", ".fsx", ".vb",
            ".java", ".kt", ".kts", ".scala", ".groovy",
            ".c", ".h", ".cc", ".cpp", ".cxx", ".hh", ".hpp", ".hxx", ".m", ".mm",
            ".go", ".rs", ".swift", ".zig",
            ".py", ".pyw", ".rb", ".php", ".lua", ".pl", ".pm", ".r", ".jl",
            ".js", ".mjs", ".cjs", ".jsx", ".ts", ".mts", ".cts", ".tsx",
            ".html", ".htm", ".css", ".scss", ".sass", ".less", ".vue", ".svelte",
            ".sh", ".bash", ".zsh", ".fish", ".ps1", ".psm1", ".bat", ".cmd", ".sql",
            ".ex", ".exs", ".erl", ".hrl", ".hs", ".lhs", ".clj", ".cljs", ".cljc",
        };

        public static string AcceptedExtensions { get; } = string.Join(",", MimeTypesByExtension.Keys.Concat(SourceCodeExtensions));
        public static string AllowedExtensionsDescription { get; } = string.Join(", ",
            MimeTypesByExtension.Keys.Select(extension => extension[1..].ToUpperInvariant())) + " e arquivos de código-fonte";

        public static bool IsSourceCodeExtension(string extension) => SourceCodeExtensions.Contains(extension);

        public static bool IsExtensionAllowed(string extension) =>
            MimeTypesByExtension.ContainsKey(extension) || IsSourceCodeExtension(extension);

        public static bool IsContentTypeAllowed(string extension, string contentType)
        {
            // O navegador pode enviar um MIME genérico ou nenhum para código. A API valida os bytes e define o tipo final.
            if (IsSourceCodeExtension(extension))
                return true;

            // O MediaRecorder pode incluir parâmetros como codecs=opus no tipo MIME.
            string mediaType = contentType.Split(';', 2)[0].Trim();
            return MimeTypesByExtension.TryGetValue(extension, out string[]? mimeTypes)
                && mimeTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase);
        }
    }
}
