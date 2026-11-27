using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using Microsoft.Extensions.Options;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using StarChat.Core.Entities;
using System.Runtime.CompilerServices;

namespace StarChat.API.Services.S3
{
    public class S3FileStorageService(
        IOptions<S3Settings> settings,
        IAmazonS3 s3Client,
        [FromKeyedServices(S3FileStorageService.PublicClientKey)] IAmazonS3 publicS3Client) : IFileStorageService
    {
        public const string PublicClientKey = "public";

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

            // Links diretos de SVG e código-fonte devem iniciar o download.
            if (string.Equals(contentType, "image/svg+xml", StringComparison.OrdinalIgnoreCase)
                || string.Equals(contentType, AttachmentRules.SourceCodeContentType, StringComparison.OrdinalIgnoreCase))
                request.Headers.ContentDisposition = $"attachment; filename=\"{SanitizeFileName(fileName)}\"";

            await s3Client.PutObjectAsync(request, cancellationToken);

            return key;
        }

        public async Task<string> CopyFileAsync(string sourceKey, string fileName, string contentType, CancellationToken cancellationToken = default)
        {
            using GetObjectResponse response = await s3Client.GetObjectAsync(settings.Value.BucketName, sourceKey, cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;

            return await UploadFileAsync(buffer, fileName, contentType, cancellationToken);
        }

        /// <summary>
        /// Cria o bucket quando o armazenamento é um S3 compatível (ex.: RustFS) e ele ainda não existe.
        /// </summary>
        public async Task EnsureBucketAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(settings.Value.ServiceUrl))
                return;

            if (!await AmazonS3Util.DoesS3BucketExistV2Async(s3Client, settings.Value.BucketName))
                await s3Client.PutBucketAsync(settings.Value.BucketName, cancellationToken);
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

            string url = publicS3Client.GetPreSignedURL(request);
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

        /// <summary>Percorre o ListObjectsV2 seguindo o token de continuação até a última página.</summary>
        public async IAsyncEnumerable<StoredFile> ListFilesAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var request = new ListObjectsV2Request
            {
                BucketName = settings.Value.BucketName,
                Prefix = prefix,
            };

            ListObjectsV2Response response;
            do
            {
                response = await s3Client.ListObjectsV2Async(request, cancellationToken);

                // No SDK v4 as coleções e datas da resposta podem vir nulas.
                foreach (S3Object item in response.S3Objects ?? [])
                {
                    // Sem data, o objeto é tratado como recém-gravado, para nunca ser considerado antigo por engano.
                    DateTime lastModified = item.LastModified?.ToUniversalTime() ?? DateTime.UtcNow;
                    yield return new StoredFile(item.Key, lastModified);
                }

                request.ContinuationToken = response.NextContinuationToken;
            }
            while (response.IsTruncated == true && !string.IsNullOrEmpty(response.NextContinuationToken));
        }
    }
}
