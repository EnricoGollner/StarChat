using Microsoft.AspNetCore.Identity;
using StarChat.API.Data.Entities.Chat;

namespace StarChat.Data
{
    public class ApplicationUser : IdentityUser
    {
        private string _displayName = string.Empty;

        public ICollection<ChatMessage> Messages { get; set; } = [];

        /// <summary>Versão exigida dos tokens. Incrementada ao desconectar as sessões da conta.</summary>
        public long SessionVersion { get; set; }

        /// <summary>Chave no storage da foto de perfil, ou null quando o usuário usa as iniciais.</summary>
        public string? AvatarKey { get; set; }

        /// <summary>Chave no storage da imagem de capa do perfil, ou null.</summary>
        public string? BannerKey { get; set; }

        /// <summary>Cor de destaque do perfil (#RRGGBB), ou null.</summary>
        public string? AccentColor { get; set; }

        /// <summary>Tema do app escolhido pelo usuário, ou null se ele nunca escolheu (vale o escuro).</summary>
        public StarChat.Core.Data.DTOs.Authentication.AppThemeMode? AppTheme { get; set; }

        /// <summary>Cor do app (#RRGGBB), ou null para a padrão. Diferente de <see cref="AccentColor"/>, que é a cor do cartão de perfil.</summary>
        public string? AppAccentColor { get; set; }

        /// <summary>Status de presença escolhido pelo usuário (o padrão é online).</summary>
        public StarChat.Core.Data.DTOs.Authentication.UserStatus Status { get; set; }

        /// <summary>Texto de status exibido ao lado do nome, ou null.</summary>
        public string? StatusText { get; set; }

        /// <summary>
        /// Nome mostrado no chat. Único (sem diferenciar maiúsculas); o login é o <see cref="IdentityUser.UserName"/>.
        /// Ao ser alterado, atualiza também <see cref="NormalizedDisplayName"/>.
        /// </summary>
        public string DisplayName
        {
            get => _displayName;
            set
            {
                _displayName = value;
                NormalizedDisplayName = NormalizeDisplayName(value);
            }
        }

        /// <summary>
        /// <see cref="DisplayName"/> em maiúsculas, mantido automaticamente. Tem índice único no banco,
        /// o que garante a unicidade sem diferenciar maiúsculas mesmo com cadastros simultâneos.
        /// </summary>
        public string NormalizedDisplayName { get; private set; } = string.Empty;

        /// <summary>Forma normalizada de um nome de exibição, usada na coluna <see cref="NormalizedDisplayName"/> e nas buscas por ela.</summary>
        public static string NormalizeDisplayName(string displayName) => displayName.ToUpperInvariant();
    }
}
