using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Entities;

namespace StarChat.API.Services.S3
{
    public class S3FileStorageService(IOptions<S3Settings> settings, IAmazonS3 s3Client) : IFileStorageService
    {
        public async Task<string> UploadFileAsync(Stream compressedStream, string fileName, string contentType, CancellationToken cancellationToken = default)
        {
            string key = $"chat/{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid()}_{SanitizeFileName(fileName)}";

            var request = new PutObjectRequest
            {
                BucketName = settings.Value.BucketName,
                Key = key,
                InputStream = compressedStream,
                ContentType = contentType,
            };

            await s3Client.PutObjectAsync(request, cancellationToken);

            return key;
        }

        /// <summary>
        /// Remove caminhos e caracteres fora de [A-Za-z0-9._-] para que o nome não interfira na chave do S3.
        /// </summary>
        private static string SanitizeFileName(string fileName)
        {
            string name = Path.GetFileName(fileName);
            string safe = System.Text.RegularExpressions.Regex.Replace(name, @"[^A-Za-z0-9._-]", "_");
            return string.IsNullOrWhiteSpace(safe) ? "arquivo" : safe[..Math.Min(safe.Length, 100)];
        }

        public PressignedURL GeneratePreSignedURL(string key)
        {
            DateTime expirationDate = DateTime.UtcNow.AddMinutes(10);

            var request = new GetPreSignedUrlRequest
            {
                BucketName = settings.Value.BucketName,
                Key = key,
                Verb = HttpVerb.GET,
                Expires = expirationDate
            };

            string url = s3Client.GetPreSignedURL(request);
            return new()
            {
                URL = url,
                ExpirationDate = expirationDate,
            };
        }

        public async Task DeleteFileAsync(string key, CancellationToken cancellationToken = default)
        {
            await s3Client.DeleteObjectAsync(settings.Value.BucketName, key, cancellationToken);
        }
    }
}
