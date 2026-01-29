namespace StarChat.API.Services.Interfaces
{
    public interface IFileStorageService
    {
        Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType, CancellationToken cancellationToken = default);
        string GeneratePreSignedUrl(string key);
        Task DeleteFileAsync(string key, CancellationToken cancellationToken = default);
    }
}
