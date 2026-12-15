namespace StarChat.Core.Data.DTOs.Chat;

/// <summary>
/// Pré-visualização de um link. Todos os textos são puros (sem HTML). <paramref name="ImageDataUri"/> é uma imagem
/// já baixada e validada pela API (data URI), nunca uma URL externa: o navegador não contata o site de destino.
/// </summary>
public sealed record LinkPreviewDTO(string Url, string Title, string? Description = null, string? SiteName = null, string? ImageDataUri = null);
