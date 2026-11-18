namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Regras do nome de usuário: qualquer caractere é aceito, só se limita o tamanho e se removem espaços das pontas.</summary>
    public static class UserNameRules
    {
        public const int MaxLength = 50;
        public const string MaxLengthError = "O nome de usuário deve ter no máximo 50 caracteres";

        /// <summary>Remove espaços no começo e no fim, para "Ana" e "Ana " não virarem usuários diferentes.</summary>
        public static string Normalize(string? userName) => (userName ?? string.Empty).Trim();
    }
}
