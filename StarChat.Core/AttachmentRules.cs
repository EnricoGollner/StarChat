namespace StarChat.Core
{
    public static class AttachmentRules
    {
        public const int MaxFiles = 10;
        public const int MaxFileSizeMb = 10;
        public const long MaxFileSizeBytes = MaxFileSizeMb * 1024L * 1024;

        private static readonly Dictionary<string, string[]> MimeTypesByExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = ["image/png"],
            [".jpg"] = ["image/jpeg", "image/jpg"],
            [".jpeg"] = ["image/jpeg", "image/jpg"],
            [".jfif"] = ["image/jpeg", "image/jpg", "image/pjpeg", "image/jfif"],
            [".svg"] = ["image/svg+xml"],
            [".pdf"] = ["application/pdf"],
            [".zip"] = ["application/zip", "application/x-zip-compressed", "application/octet-stream"],
            [".rar"] = ["application/vnd.rar", "application/x-rar-compressed", "application/rar", "application/octet-stream"],
        };

        public static string AcceptedExtensions { get; } = string.Join(",", MimeTypesByExtension.Keys);
        public static string AllowedExtensionsDescription { get; } = string.Join(", ",
            MimeTypesByExtension.Keys.Select(extension => extension[1..].ToUpperInvariant()));

        public static bool IsExtensionAllowed(string extension) => MimeTypesByExtension.ContainsKey(extension);

        public static bool IsContentTypeAllowed(string extension, string contentType)
        {
            string mediaType = contentType.Split(';', 2)[0].Trim();
            return MimeTypesByExtension.TryGetValue(extension, out string[]? mimeTypes)
                && mimeTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase);
        }
    }
}
