using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Data.Entities;
using StarChat.API.Data.Entities.Chat;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    public sealed class MaintenanceServiceTests : IDisposable
    {
        private sealed class FakeTime(DateTimeOffset start) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = start;
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly ServiceProvider _provider;
        private readonly FakeTime _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        private readonly IFileStorageService _storage = Substitute.For<IFileStorageService>();
        private readonly MaintenanceService _service;

        public MaintenanceServiceTests()
        {
            _connection.Open();

            IConfiguration configuration = new ConfigurationBuilder().Build();
            var services = new ServiceCollection();
            services.AddDbContext<AppDBContext>(o => o.UseSqlite(_connection));
            services.AddSingleton(configuration);
            services.AddSingleton<TimeProvider>(_time);
            services.AddSingleton(_storage);
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();
            _provider = services.BuildServiceProvider();

            using (var scope = _provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
                db.Database.EnsureCreated();
                db.Users.Add(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "ana" });
                db.SaveChanges();
            }

            _service = new MaintenanceService(_provider.GetRequiredService<IServiceScopeFactory>(), configuration, _time, NullLogger<MaintenanceService>.Instance);
        }

        public void Dispose()
        {
            _provider.Dispose();
            _connection.Dispose();
        }

        private DateTime Ago(TimeSpan age) => _time.Now.UtcDateTime - age;

        private static async IAsyncEnumerable<StoredFile> Listing(params StoredFile[] files)
        {
            await Task.Yield();
            foreach (var file in files)
                yield return file;
        }

        private void StorageLists(params StoredFile[] files) =>
            _storage.ListFilesAsync(MaintenanceService.AttachmentPrefix, Arg.Any<CancellationToken>()).Returns(_ => Listing(files));

        private void Seed(Action<AppDBContext> seed)
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
            seed(db);
            db.SaveChanges();
        }

        private void SeedAttachment(string storageKey) => Seed(db => db.ChatMessages.Add(new ChatMessage
        {
            UserId = "u1",
            SentAt = _time.Now.UtcDateTime,
            Attachments = [new ChatMessageAttachment { FileName = "a.pdf", ContentType = "application/pdf", StorageKey = storageKey }],
        }));

        private void SeedUserSticker(string storageKey) => Seed(db => db.UserStickers.Add(new UserSticker
        {
            UserId = "u1",
            Name = "figurinha",
            ContentType = "image/png",
            Size = 100,
            StorageKey = storageKey,
            CreatedAt = _time.Now.UtcDateTime,
        }));

        private void SeedRefreshToken(string hash, DateTime expiresAt) => Seed(db => db.RefreshTokens.Add(new RefreshToken
        {
            UserId = "u1",
            TokenHash = hash,
            CreatedAt = expiresAt.AddDays(-30),
            ExpiresAt = expiresAt,
        }));

        private void SeedPasswordResetToken(string hash, DateTime expiresAt, DateTime? usedAt = null) => Seed(db => db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = "u1",
            TokenHash = hash,
            CreatedAt = expiresAt.AddMinutes(-30),
            ExpiresAt = expiresAt,
            UsedAt = usedAt,
        }));

        private int RefreshTokenCount()
        {
            using var scope = _provider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<AppDBContext>().RefreshTokens.Count();
        }

        private int PasswordResetTokenCount()
        {
            using var scope = _provider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<AppDBContext>().PasswordResetTokens.Count();
        }

        [Fact]
        public async Task DeleteOrphanFiles_remove_so_os_antigos_sem_registro()
        {
            StorageLists(
                new StoredFile("chat/referenciado", Ago(TimeSpan.FromDays(2))),
                new StoredFile("chat/orfao", Ago(TimeSpan.FromDays(2))),
                new StoredFile("chat/em-gravacao", Ago(TimeSpan.FromMinutes(5))));

            int removed = await _service.DeleteOrphanFiles(_storage, new HashSet<string> { "chat/referenciado" }, default);

            Assert.Equal(1, removed);
            await _storage.Received(1).DeleteFileAsync("chat/orfao", Arg.Any<CancellationToken>());
            await _storage.DidNotReceive().DeleteFileAsync("chat/referenciado", Arg.Any<CancellationToken>());
            await _storage.DidNotReceive().DeleteFileAsync("chat/em-gravacao", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task DeleteOrphanFiles_falha_em_um_arquivo_nao_interrompe_os_demais()
        {
            StorageLists(
                new StoredFile("chat/a", Ago(TimeSpan.FromDays(1))),
                new StoredFile("chat/b", Ago(TimeSpan.FromDays(1))),
                new StoredFile("chat/c", Ago(TimeSpan.FromDays(1))));
            _storage.DeleteFileAsync("chat/b", Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("storage fora")));

            int removed = await _service.DeleteOrphanFiles(_storage, new HashSet<string>(), default);

            Assert.Equal(2, removed);
            await _storage.Received(1).DeleteFileAsync("chat/a", Arg.Any<CancellationToken>());
            await _storage.Received(1).DeleteFileAsync("chat/c", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task RunOnceAsync_preserva_a_foto_de_perfil_referenciada()
        {
            using (var scope = _provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
                db.Users.Single(u => u.Id == "u1").AvatarKey = "chat/avatar";
                db.SaveChanges();
            }
            StorageLists(
                new StoredFile("chat/avatar", Ago(TimeSpan.FromDays(2))),
                new StoredFile("chat/avatar-antigo", Ago(TimeSpan.FromDays(2))));

            await _service.RunOnceAsync(default);

            await _storage.DidNotReceive().DeleteFileAsync("chat/avatar", Arg.Any<CancellationToken>());
            await _storage.Received(1).DeleteFileAsync("chat/avatar-antigo", Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task RunOnceAsync_remove_orfaos_e_refresh_tokens_expirados()
        {
            SeedAttachment("chat/referenciado");
            SeedUserSticker("chat/figurinha-salva");
            SeedRefreshToken("expirado", _time.Now.UtcDateTime.AddDays(-1));
            SeedRefreshToken("valido", _time.Now.UtcDateTime.AddDays(1));
            SeedPasswordResetToken("reset-expirado", _time.Now.UtcDateTime.AddMinutes(-1));
            SeedPasswordResetToken("reset-usado", _time.Now.UtcDateTime.AddMinutes(20), usedAt: _time.Now.UtcDateTime.AddMinutes(-5));
            SeedPasswordResetToken("reset-valido", _time.Now.UtcDateTime.AddMinutes(20));
            StorageLists(
                new StoredFile("chat/referenciado", Ago(TimeSpan.FromDays(2))),
                new StoredFile("chat/figurinha-salva", Ago(TimeSpan.FromDays(2))),
                new StoredFile("chat/orfao", Ago(TimeSpan.FromDays(2))));

            await _service.RunOnceAsync(default);

            await _storage.Received(1).DeleteFileAsync("chat/orfao", Arg.Any<CancellationToken>());
            await _storage.DidNotReceive().DeleteFileAsync("chat/referenciado", Arg.Any<CancellationToken>());
            await _storage.DidNotReceive().DeleteFileAsync("chat/figurinha-salva", Arg.Any<CancellationToken>());
            Assert.Equal(1, RefreshTokenCount());
            Assert.Equal(1, PasswordResetTokenCount());
        }

        [Fact]
        public async Task RunOnceAsync_falha_no_storage_nao_lanca_e_ainda_limpa_os_tokens()
        {
            SeedRefreshToken("expirado", _time.Now.UtcDateTime.AddDays(-1));
            _storage.ListFilesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => throw new InvalidOperationException("storage fora"));

            await _service.RunOnceAsync(default);

            Assert.Equal(0, RefreshTokenCount());
        }
    }
}
