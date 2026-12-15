namespace StarChat.Core.Data.DTOs.Authentication
{
    /// <summary>Status de presença escolhido pelo usuário. Os valores são gravados no banco: não reordene.</summary>
    public enum UserStatus
    {
        Online = 0,
        /// <summary>Ausente (também definido automaticamente por inatividade, sem gravar no banco).</summary>
        Away = 1,
        /// <summary>Não perturbe: silencia as notificações do navegador.</summary>
        DoNotDisturb = 2,
        /// <summary>Aparece offline para os outros, mas continua recebendo mensagens.</summary>
        Invisible = 3,
    }
}
