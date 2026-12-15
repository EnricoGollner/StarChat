using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace StarChat.Core.Data.DTOs.Chat;

public enum ConversationKind { Public, Restricted, Direct }

/// <param name="Avatar">Foto de perfil, ou null quando o usuário usa as iniciais.</param>
public sealed record ConversationUserDTO(string Id, string DisplayName, StarChat.Core.Entities.PressignedURL? Avatar = null);
public sealed record ConversationDTO(long Id, string Name, ConversationKind Kind, bool CanPin, bool CanManageMembers,
    long LastReadMessageId, int UnreadCount, int MentionCount, long? FirstUnreadMessageId, long? FirstMentionMessageId,
    bool CanManageRoom = false, bool CanLeave = false, bool Blocked = false, bool BlockedByMe = false, string? Description = null,
    string? DirectUserId = null, bool Muted = false, long PeerLastReadMessageId = 0, string? Icon = null, string? Color = null)
{
    public const long GeneralId = 1;
    public const int MaxDescriptionLength = 300;

    /// <summary>Descrição sem espaços nas pontas; vazia vira <c>null</c>.</summary>
    public static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}

/// <summary>Ícones e cores permitidos para uma sala. Valores fora daqui são descartados.</summary>
public static partial class RoomAppearance
{
    public static readonly IReadOnlyList<string> Icons =
        ["tag", "star", "favorite", "code", "work", "school", "games", "music", "coffee", "bug", "idea", "campaign"];

    /// <summary>Chave de ícone válida, ou null (ícone padrão).</summary>
    public static string? NormalizeIcon(string? icon) => icon != null && Icons.Contains(icon) ? icon : null;

    /// <summary>Cor #RRGGBB em minúsculas, ou null (cor padrão).</summary>
    public static string? NormalizeColor(string? color) =>
        color != null && HexColor().IsMatch(color) ? color.ToLowerInvariant() : null;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}

public sealed record CreateRoomDTO([Required, StringLength(80)] string Name, bool Restricted, List<string>? MemberIds,
    [StringLength(ConversationDTO.MaxDescriptionLength)] string? Description = null, string? Icon = null, string? Color = null);
public sealed record StartDirectDTO([Required] string UserId);
public sealed record UpdateRoomDTO([Required, StringLength(80)] string Name,
    [StringLength(ConversationDTO.MaxDescriptionLength)] string? Description, string? Icon = null, string? Color = null);
public sealed record TransferRoomDTO([Required] string UserId);
public sealed record SetBlockDTO(bool Blocked);
public sealed record SetMuteDTO(bool Muted);
public sealed record UpdateRoomMemberDTO([Required] string UserId, bool Include);
public sealed record ReadConversationDTO([Range(1, long.MaxValue)] long MessageId);
public sealed record SetPinDTO(bool Pinned);

public enum ConversationGalleryKind { Media, Files, Links }
public sealed record ConversationGalleryEntryDTO(long MessageId, DateTime SentAt, string DisplayName,
    List<ChatMessageAttachmentResponseDTO> Attachments, List<string> Links);
public sealed record ConversationGalleryPageDTO(List<ConversationGalleryEntryDTO> Entries, long? NextBefore);

public static partial class ConversationText
{
    // O seletor usa o nome de exibição, inclusive quando contém espaços, colchetes ou barras.
    public static string Mention(string displayName) => "@[" + displayName.Replace("\\", "\\\\").Replace("]", "\\]") + "]";

    public static IEnumerable<string> MentionNames(string text) => MentionPattern().Matches(text).Select(MentionName);
    public static string DisplayText(string text) => MentionPattern().Replace(text, match => "@" + MentionName(match));

    private static string MentionName(Match match) => match.Groups[1].Success
        ? match.Groups[1].Value.Replace("\\]", "]").Replace("\\\\", "\\")
        : match.Groups[2].Value;

    public static List<string> Links(string text) => LinkPattern().Matches(text)
        .Select(match => match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']'))
        .Where(value => Uri.TryCreate(value, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host)
            && uri.Scheme is "http" or "https")
        .Distinct(StringComparer.Ordinal).ToList();

    [GeneratedRegex(@"(?<![\p{L}\p{N}_@])@(?:\[((?:\\.|[^\]\\]){1,100})\]|([\p{L}\p{N}_.-]{1,50})(?![\p{L}\p{N}_]))", RegexOptions.CultureInvariant)]
    private static partial Regex MentionPattern();

    [GeneratedRegex("""https?://[^\s<>"']+""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();
}
