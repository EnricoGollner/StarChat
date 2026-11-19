namespace StarChat.Core
{
    /// <summary>Tipos de claim próprios do StarChat.</summary>
    public static class AppClaims
    {
        /// <summary>Nome de exibição do usuário (o nome de login fica em ClaimTypes.Name).</summary>
        public const string DisplayName = "display_name";

        public const string SessionVersion = "session_version";

        public static long? ParseSessionVersion(string? value) =>
            value == null ? 0 : long.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out long version) ? version : null;
    }
}
