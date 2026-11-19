using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services.Gifs
{
    /// <summary>Catálogo externo de GIFs (a chave do provedor fica só no servidor).</summary>
    public interface IGifCatalogService
    {
        /// <summary>Em alta quando <paramref name="query"/> é vazio; busca caso contrário.</summary>
        Task<Result<GifPageDTO>> SearchAsync(string? query, int offset, int limit, CancellationToken cancellationToken);

        /// <summary>Baixa o arquivo GIF do catálogo pelo identificador.</summary>
        Task<Result<byte[]>> DownloadAsync(string gifId, CancellationToken cancellationToken);
    }
}
