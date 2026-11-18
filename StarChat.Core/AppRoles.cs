namespace StarChat.Core
{
    /// <summary>Nomes dos papéis (roles) usados na autorização.</summary>
    public static class AppRoles
    {
        public const string Admin = "Admin";

        /// <summary>Administrador principal: sempre também é Admin, não pode ser rebaixado e é definido só na primeira subida (ADMIN_USERNAME).</summary>
        public const string MasterAdmin = "MasterAdmin";
    }
}
