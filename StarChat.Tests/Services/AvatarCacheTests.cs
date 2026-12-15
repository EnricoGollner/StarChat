using StarChat.Blazor.Services;
using StarChat.Core.Entities;

namespace StarChat.Tests.Services
{
    public sealed class AvatarCacheTests
    {
        private sealed class FakeTime(DateTimeOffset start) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = start;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly AvatarCache _cache;

        public AvatarCacheTests() => _cache = new AvatarCache(_time);

        private PressignedURL Url(string key, string signature = "a", int minutes = 10) =>
            new() { URL = $"https://s3/{key}?sig={signature}", ExpirationDate = _time.Now.UtcDateTime.AddMinutes(minutes) };

        [Fact]
        public void TryGet_vale_ate_um_minuto_antes_do_vencimento()
        {
            _cache.Set("u1", Url("foto"));

            Assert.True(_cache.TryGet("u1", out string? url));
            Assert.Equal("https://s3/foto?sig=a", url);

            _time.Now += TimeSpan.FromMinutes(9);
            Assert.False(_cache.TryGet("u1", out _));
        }

        [Fact]
        public void Sem_foto_fica_guardado_por_tempo_limitado()
        {
            _cache.Set("u1", null);

            Assert.True(_cache.TryGet("u1", out string? url));
            Assert.Null(url);

            _time.Now += AvatarCache.NoAvatarLifetime;
            Assert.False(_cache.TryGet("u1", out _));
        }

        [Fact]
        public void Set_so_avisa_quando_a_imagem_muda()
        {
            var changes = new List<string>();
            _cache.Changed += changes.Add;

            _cache.Set("u1", Url("foto", "a"));
            _cache.Set("u1", Url("foto", "b"));
            _cache.Set("u1", Url("outra", "c"));
            _cache.Set("u1", null);

            Assert.Equal(["u1", "u1", "u1"], changes);
            Assert.True(_cache.TryGet("u1", out string? url));
            Assert.Null(url);
        }

        [Fact]
        public async Task GetAsync_consulta_uma_vez_e_compartilha_chamadas_simultaneas()
        {
            int calls = 0;
            var release = new TaskCompletionSource();
            async Task<(bool, PressignedURL?)> Fetch()
            {
                calls++;
                await release.Task;
                return (true, Url("foto"));
            }

            Task<string?> first = _cache.GetAsync("u1", Fetch);
            Task<string?> second = _cache.GetAsync("u1", Fetch);
            release.SetResult();

            Assert.Equal("https://s3/foto?sig=a", await first);
            Assert.Equal("https://s3/foto?sig=a", await second);
            Assert.Equal("https://s3/foto?sig=a", await _cache.GetAsync("u1", Fetch));
            Assert.Equal(1, calls);
        }

        [Fact]
        public async Task GetAsync_falha_nao_fica_guardada()
        {
            Assert.Null(await _cache.GetAsync("u1", () => Task.FromResult<(bool, PressignedURL?)>((false, null))));
            Assert.False(_cache.TryGet("u1", out _));

            Assert.Equal("https://s3/foto?sig=a", await _cache.GetAsync("u1", () => Task.FromResult<(bool, PressignedURL?)>((true, Url("foto")))));
        }

        [Fact]
        public void Invalidate_obriga_nova_consulta()
        {
            _cache.Set("u1", Url("foto"));

            _cache.Invalidate("u1");

            Assert.False(_cache.TryGet("u1", out _));
        }

        [Fact]
        public void Refresh_descarta_e_avisa_mesmo_sem_mudanca_conhecida()
        {
            _cache.Set("u1", Url("foto"));
            var changes = new List<string>();
            _cache.Changed += changes.Add;

            _cache.Refresh("u1");

            Assert.Equal(["u1"], changes);
            Assert.False(_cache.TryGet("u1", out _));
        }

        [Theory]
        [InlineData("foto.jfif", "", "image/jpeg")]
        [InlineData("foto.jfif", "application/octet-stream", "image/jpeg")]
        [InlineData("foto.png", "", "image/png")]
        [InlineData("foto.jfif", "image/jfif", "image/jfif")]
        public void AvatarContentType_deduz_o_tipo_quando_o_navegador_nao_informa(string name, string type, string expected) =>
            Assert.Equal(expected, ChatService.AvatarContentType(name, type));
    }
}
