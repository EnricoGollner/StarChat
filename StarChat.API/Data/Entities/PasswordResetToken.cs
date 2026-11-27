using StarChat.Data;

namespace StarChat.API.Data.Entities
{
    /// <summary>
    /// Token de uso único para redefinição de senha gerado pelo administrador principal.
    /// Apenas o hash (SHA-256) é persistido no banco.
    /// </summary>
    public class PasswordResetToken
    {
        public long Id { get; set; }
        public string UserId { get; set; } = null!;
        public ApplicationUser User { get; set; } = null!;
        public string TokenHash { get; set; } = null!;
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? UsedAt { get; set; }
    }
}
