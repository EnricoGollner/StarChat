using StarChat.Core.Entities;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Dados exibidos no cartão de perfil de um usuário.</summary>
    public class ProfileCardDTO
    {
        public string Id { get; set; } = null!;
        public string DisplayName { get; set; } = null!;
        public PressignedURL? Avatar { get; set; }
        /// <summary>Imagem de capa do cartão, ou null (o cartão usa a cor de destaque).</summary>
        public PressignedURL? Banner { get; set; }
        /// <summary>Cor de destaque no formato #RRGGBB, ou null.</summary>
        public string? AccentColor { get; set; }
    }

    /// <summary>Nova cor de destaque do perfil (null remove a cor).</summary>
    public class UpdateAccentColorDTO
    {
        /// <summary>Formato exigido da cor: # seguido de seis dígitos hexadecimais.</summary>
        public const string Pattern = "^#[0-9A-Fa-f]{6}$";

        [RegularExpression(Pattern, ErrorMessage = "A cor precisa estar no formato #RRGGBB.")]
        public string? AccentColor { get; set; }
    }
}
