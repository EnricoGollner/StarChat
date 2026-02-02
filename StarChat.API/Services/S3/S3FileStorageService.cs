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
            string key = $"chat/{DateTime.UtcNow:yyyy/MM}/{contentType}/{Guid.NewGuid()}_{fileName}";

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
