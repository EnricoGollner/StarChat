using System.Security.Claims;

namespace StarChat.API.Utils;

/// <summary>Limite de tentativas de entrar em salas por código (10 por minuto por usuário).</summary>
public static class RoomInviteRateLimit
{
    public const string Name = "room-invite-join";
    public const int PermitLimit = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static string PartitionKey(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            ? "user:" + userId : "ip:" + ClientIp.GetPartitionKey(context);
}
