namespace StarChat.API.Services.S3
{
    public sealed class S3Settings
    {
        public string Region { get; init; } = string.Empty;
        public string BucketName { get; init; } = string.Empty;
        public string AccessKey { get; set; } = null!;
        public string SecretKey { get; set; } = null!;

        /// <summary>Endpoint S3 interno (ex.: http://minio:9000). Vazio = AWS S3.</summary>
        public string? ServiceUrl { get; init; }

        /// <summary>Endpoint acessível pelos navegadores, usado para assinar as URLs de download (ex.: https://192.168.0.10:9443).</summary>
        public string? PublicUrl { get; init; }
    }
}
