using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Tema do app escolhido pelo usuário. Os valores são gravados no banco: não reordene.</summary>
    public enum AppThemeMode
    {
        Dark = 0,
        Light = 1,
        /// <summary>Segue o tema claro ou escuro do sistema do dispositivo.</summary>
        System = 2,
    }

    /// <summary>
    /// Aparência do app guardada na conta do usuário: o tema e a cor do app. Não confundir com a cor de destaque do cartão de
    /// perfil (<see cref="ProfileCardDTO.AccentColor"/>).
    /// </summary>
    public class AppAppearanceDTO
    {
        /// <summary>Tema escolhido, ou null quando o usuário nunca escolheu um (vale o escuro).</summary>
        [EnumDataType(typeof(AppThemeMode), ErrorMessage = "Tema inválido.")]
        public AppThemeMode? Theme { get; set; }

        /// <summary>Cor do app no formato #RRGGBB, ou null para a cor padrão.</summary>
        [RegularExpression(UpdateAccentColorDTO.Pattern, ErrorMessage = "A cor precisa estar no formato #RRGGBB.")]
        public string? Accent { get; set; }
    }
}
