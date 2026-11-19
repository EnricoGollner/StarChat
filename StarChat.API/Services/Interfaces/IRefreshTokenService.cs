using StarChat.Core;

namespace StarChat.API.Services.Interfaces
{
    /// <summary>Refresh token entregue ao cliente (valor em claro, mostrado uma única vez) e quando expira.</summary>
    public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

    /// <summary>Resultado de uma rotação: o dono do token usado e o sucessor que o substituiu.</summary>
    public sealed record RotatedRefreshToken(string UserId, string Token, DateTime ExpiresAt, long SessionVersion);

    public interface IRefreshTokenService
    {
        /// <summary>Emite um refresh token novo para o usuário e descarta os já expirados dele.</summary>
        Task<IssuedRefreshToken> Issue(string userId, long sessionVersion = 0);

        /// <summary>
        /// Troca um refresh token válido por um sucessor (rotação). Falha se o token for desconhecido, expirado ou revogado.
        /// Reapresentar um token já rotacionado indica roubo e revoga todos os tokens do usuário.
        /// </summary>
        Task<Result<RotatedRefreshToken>> Rotate(string token);

        /// <summary>Revoga um refresh token (logout). Token desconhecido é ignorado.</summary>
        Task Revoke(string token);

        /// <summary>Revoga todos os refresh tokens ativos do usuário.</summary>
        Task RevokeAll(string userId);

        /// <summary>Exclui os refresh tokens já expirados de todos os usuários e devolve quantos foram removidos.</summary>
        Task<int> DeleteExpired(CancellationToken cancellationToken = default);
    }
}
