using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Chat;

/// <summary>Convite de uma sala restrita. <paramref name="Active"/> é falso quando revogado, expirado ou sem usos restantes.</summary>
public sealed record RoomInviteDTO(long Id, string Code, DateTime CreatedAt, DateTime? ExpiresAt, int? MaxUses, int Uses, bool Active);

/// <param name="ExpiresInHours">Validade em horas; nulo significa que não expira.</param>
/// <param name="MaxUses">Limite de entradas; nulo significa sem limite.</param>
public sealed record CreateRoomInviteDTO([Range(1, RoomInviteRules.MaxExpiryHours)] int? ExpiresInHours = null,
    [Range(1, RoomInviteRules.MaxUsesLimit)] int? MaxUses = null);

public sealed record JoinRoomDTO([Required, StringLength(RoomInviteRules.MaxInputLength)] string Code);

public static class RoomInviteRules
{
    public const int CodeLength = 12;
    public const int MaxExpiryHours = 24 * 30;
    public const int MaxUsesLimit = 1000;
    public const int MaxActivePerRoom = 20;
    public const int MaxInputLength = 200;
    public const string InvalidMessage = "Convite inválido, expirado ou esgotado.";

    /// <summary>Sem caracteres ambíguos (0/O, 1/I/L), para ler e digitar o código sem erro.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    /// <summary>Extrai o código de um link (<c>?convite=CODIGO</c>) ou de um código digitado, em maiúsculas; nulo se não houver.</summary>
    public static string? ExtractCode(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        string value = input.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0 && pair[..eq] == "convite")
                    value = Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }

        value = value.Replace("-", "").Replace(" ", "").ToUpperInvariant();
        return value.Length == CodeLength && value.All(Alphabet.Contains) ? value : null;
    }
}
