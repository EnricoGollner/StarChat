namespace StarChat.API.Services.Gifs
{
    /// <summary>Configuração do GIPHY (seção "Giphy"). Sem <see cref="ApiKey"/> o catálogo fica indisponível.</summary>
    public class GiphySettings
    {
        public string? ApiKey { get; set; }

        /// <summary>Classificação máxima: g, pg, pg-13 ou r.</summary>
        public string Rating { get; set; } = "pg";

        public string Language { get; set; } = "pt";
    }
}
