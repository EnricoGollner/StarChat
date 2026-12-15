namespace StarChat.API.Services.LinkPreview
{
    /// <summary>Quais destinos a pré-visualização pode contatar.</summary>
    public enum LinkPreviewMode
    {
        /// <summary>Desligada (padrão): nenhuma requisição de saída é feita.</summary>
        Off,
        /// <summary>
        /// Somente endereços privados da rede local (10/8, 172.16/12, 192.168/16, fc00::/7). RISCO: o servidor passa a fazer
        /// requisições a qualquer host da LAN (portas 80/443) a pedido de qualquer usuário autenticado; só o título e uma
        /// imagem validada voltam, mas isso permite sondar serviços internos. Use só em rede confiável.
        /// </summary>
        Lan,
        /// <summary>Somente endereços públicos da internet; endereços privados continuam bloqueados.</summary>
        Public
    }

    /// <summary>Configuração da pré-visualização de links (seção "LinkPreview").</summary>
    public class LinkPreviewOptions
    {
        public LinkPreviewMode Mode { get; set; } = LinkPreviewMode.Off;

        /// <summary>Portas de destino permitidas (reduz o alcance de SSRF a serviços internos).</summary>
        public int[] AllowedPorts { get; set; } = [80, 443];

        public int TimeoutSeconds { get; set; } = 5;
        public int MaxRedirects { get; set; } = 3;
        public int MaxHtmlBytes { get; set; } = 256 * 1024;
        public int MaxImageBytes { get; set; } = 64 * 1024;
        public int CacheMinutes { get; set; } = 60;
        public int MaxConcurrent { get; set; } = 4;
    }
}
