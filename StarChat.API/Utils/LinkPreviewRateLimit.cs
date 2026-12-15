namespace StarChat.API.Utils;

/// <summary>Limite de pré-visualizações de links (30 por minuto por usuário).</summary>
public static class LinkPreviewRateLimit
{
    public const string Name = "link-preview";
    public const int PermitLimit = 30;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
}

/// <summary>Limite leve das ações pontuais do chat (votar, encerrar enquete, silenciar, marcar thread como lida): 60 por minuto por usuário.</summary>
public static class ChatActionRateLimit
{
    public const string Name = "chat-action";
    public const int PermitLimit = 60;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
}

/// <summary>Limite da troca de status (30 por minuto por usuário).</summary>
public static class ProfileStatusRateLimit
{
    public const string Name = "profile-status";
    public const int PermitLimit = 30;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
}
