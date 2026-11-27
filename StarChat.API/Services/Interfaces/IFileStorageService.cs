using StarChat.Core.Entities;

namespace StarChat.API.Services.Interfaces
{
    /// <summary>Objeto guardado no storage: a chave e quando foi gravado pela última vez (UTC).</summary>
    public sealed record StoredFile(string Key, DateTime LastModifiedUtc);

    public interface IFileStorageService
    {
        Task<string> UploadFileAsync(Stream fileStream, string fileName, string contentType, CancellationToken cancellationToken = default);
        Task<string> CopyFileAsync(string sourceKey, string fileName, string contentType, CancellationToken cancellationToken = default);
        Task EnsureBucketAsync(CancellationToken cancellationToken = default);
        PressignedURL GeneratePreSignedURL(string key);
        Task DeleteFileAsync(string key, CancellationToken cancellationToken = default);

        /// <summary>Lista, página a página, todos os objetos cuja chave começa com <paramref name="prefix"/>.</summary>
        IAsyncEnumerable<StoredFile> ListFilesAsync(string prefix, CancellationToken cancellationToken = default);
    }
}
