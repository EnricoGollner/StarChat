using StarChat.Data;

namespace StarChat.API.Data.Entities
{
    /// <summary>
    /// Refresh token emitido a um usuário. Só o hash (SHA-256) do valor entregue ao cliente é guardado, então um vazamento do banco
    /// não permite usar os tokens. Cada uso o revoga e emite um sucessor (rotação).
    /// </summary>
    public class RefreshToken
    {
        public long Id { get; set; }
        public string UserId { get; set; } = null!;
        public ApplicationUser User { get; set; } = null!;
        public string TokenHash { get; set; } = null!;
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }

        /// <summary>Versão da sessão no login original, mantida por todos os sucessores.</summary>
        public long SessionVersion { get; set; }

        /// <summary>Quando foi usado (rotacionado) ou revogado; nulo enquanto o token está ativo.</summary>
        public DateTime? RevokedAt { get; set; }

        /// <summary>Hash do token que o substituiu na rotação. Nulo quando foi revogado sem sucessor (logout).</summary>
        public string? ReplacedByHash { get; set; }
    }
}
