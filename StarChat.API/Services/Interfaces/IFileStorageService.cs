using StarChat.Core.Entities;

namespace StarChat.API.Services.Interfaces
{
    public interface IFileStorageService
    {
        Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType, CancellationToken cancellationToken = default);
        Task EnsureBucketAsync(CancellationToken cancellationToken = default);
        PressignedURL GeneratePreSignedURL(string key);
        Task DeleteFileAsync(string key, CancellationToken cancellationToken = default);
    }
}
