using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Data.Entities;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace StarChat.API.Services
{
    public class RefreshTokenService : IRefreshTokenService
    {
        public const string InvalidMessage = "Sessão expirada. Entre novamente.";

        /// <summary>
        /// Duas renovações simultâneas (ex.: duas abas) com o mesmo token não são tratadas como roubo: a perdedora apenas é recusada.
        /// Passada essa janela, reapresentar um token já rotacionado revoga todos os tokens do usuário.
        /// </summary>
        public static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

        private readonly AppDBContext _db;
        private readonly IConfiguration _configuration;
        private readonly TimeProvider _time;

        public RefreshTokenService(AppDBContext db, IConfiguration configuration, TimeProvider time)
        {
            _db = db;
            _configuration = configuration;
            _time = time;
        }

        private TimeSpan Lifetime => TimeSpan.FromDays(_configuration.GetValue("Jwt:RefreshTokenDays", 30));

        public async Task<IssuedRefreshToken> Issue(string userId, long sessionVersion = 0)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            await _db.RefreshTokens.Where(t => t.UserId == userId && t.ExpiresAt < now).ExecuteDeleteAsync();

            return await Create(userId, now, sessionVersion);
        }

        public async Task<Result<RotatedRefreshToken>> Rotate(string token)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            string hash = Hash(token);

            RefreshToken? stored = await _db.RefreshTokens.AsNoTracking()
                .FirstOrDefaultAsync(t => t.TokenHash == hash && t.SessionVersion == t.User.SessionVersion);
            if (stored == null)
                return Result<RotatedRefreshToken>.Fail(InvalidMessage);

            if (stored.RevokedAt != null)
            {
                // Já rotacionado e reapresentado fora da janela de tolerância: alguém guardou o token. Derruba todas as sessões.
                if (stored.ReplacedByHash != null && now - stored.RevokedAt.Value > ReuseGracePeriod)
                    await RevokeAll(stored.UserId, stored.SessionVersion);

                return Result<RotatedRefreshToken>.Fail(InvalidMessage);
            }

            if (stored.ExpiresAt <= now)
                return Result<RotatedRefreshToken>.Fail(InvalidMessage);

            string next = Generate();
            string nextHash = Hash(next);

            // Reivindicação atômica: só uma requisição concorrente consegue revogar este token.
            int claimed = await _db.RefreshTokens
                .Where(t => t.Id == stored.Id && t.RevokedAt == null && t.SessionVersion == t.User.SessionVersion)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.ReplacedByHash, nextHash));
            if (claimed == 0)
                return Result<RotatedRefreshToken>.Fail(InvalidMessage);

            DateTime expiresAt = now + Lifetime;
            _db.RefreshTokens.Add(new RefreshToken { UserId = stored.UserId, TokenHash = nextHash, CreatedAt = now, ExpiresAt = expiresAt, SessionVersion = stored.SessionVersion });
            await _db.SaveChangesAsync();

            return Result<RotatedRefreshToken>.Ok(new RotatedRefreshToken(stored.UserId, next, expiresAt, stored.SessionVersion));
        }

        public async Task Revoke(string token)
        {
            string hash = Hash(token);
            DateTime now = _time.GetUtcNow().UtcDateTime;
            await _db.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
        }

        public Task RevokeAll(string userId) => RevokeAll(userId, null);

        private async Task RevokeAll(string userId, long? sessionVersion)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            await _db.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null && (sessionVersion == null || t.SessionVersion == sessionVersion))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
        }

        public async Task<int> DeleteExpired(CancellationToken cancellationToken = default)
        {
            DateTime now = _time.GetUtcNow().UtcDateTime;
            return await _db.RefreshTokens.Where(t => t.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
        }

        private async Task<IssuedRefreshToken> Create(string userId, DateTime now, long sessionVersion)
        {
            string token = Generate();
            DateTime expiresAt = now + Lifetime;

            _db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = Hash(token), CreatedAt = now, ExpiresAt = expiresAt, SessionVersion = sessionVersion });
            await _db.SaveChangesAsync();

            return new IssuedRefreshToken(token, expiresAt);
        }

        private static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));

        private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
