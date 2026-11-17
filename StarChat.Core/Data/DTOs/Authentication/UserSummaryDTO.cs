namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Resumo de um usuário para a tela de administração (sem dados sensíveis).</summary>
    public class UserSummaryDTO
    {
        public string Id { get; set; } = null!;
        public string UserName { get; set; } = null!;
        public bool IsAdmin { get; set; }
        /// <summary>Administrador principal (definido em Admin:UserName): não pode ser rebaixado.</summary>
        public bool IsMaster { get; set; }
    }
}
