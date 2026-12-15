using Microsoft.EntityFrameworkCore;
using StarChat.API.Data;
using StarChat.API.Services.Interfaces;

namespace StarChat.API.Services
{
    /// <summary>
    /// Rotina periódica de manutenção: remove do storage os anexos, figurinhas e fotos de perfil órfãos (sem registro no banco) e exclui os refresh tokens expirados.
    /// Cada ciclo roda num escopo de DI novo; falhas são apenas registradas e o próximo ciclo tenta de novo.
    /// </summary>
    public class MaintenanceService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        TimeProvider time,
        ILogger<MaintenanceService> logger) : BackgroundService
    {
        /// <summary>Prefixo sob o qual o <see cref="IFileStorageService"/> grava os anexos do chat.</summary>
        public const string AttachmentPrefix = "chat/";

        /// <summary>Espera após a aplicação subir antes do primeiro ciclo, para não competir com a inicialização.</summary>
        public static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Idade mínima para um objeto sem registro ser considerado órfão. O SaveMessage envia os arquivos antes de gravar no banco,
        /// então um objeto recente pode pertencer a uma mensagem ainda em gravação.
        /// </summary>
        public static readonly TimeSpan OrphanGracePeriod = TimeSpan.FromHours(1);

        /// <summary>Intervalo padrão entre ciclos quando "Maintenance:IntervalHours" não está configurado ou é inválido.</summary>
        public const double DefaultIntervalHours = 6;

        /// <summary>Intervalo entre ciclos, lido de "Maintenance:IntervalHours".</summary>
        private TimeSpan Interval
        {
            get
            {
                double hours = configuration.GetValue("Maintenance:IntervalHours", DefaultIntervalHours);
                return TimeSpan.FromHours(hours > 0 ? hours : DefaultIntervalHours);
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(StartupDelay, time, stoppingToken);

                using var timer = new PeriodicTimer(Interval, time);
                do
                {
                    await RunOnceAsync(stoppingToken);
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Encerramento da aplicação.
            }
        }

        /// <summary>
        /// Executa um ciclo completo de manutenção. Cada etapa é isolada: a falha de uma é registrada e não impede a outra.
        /// Só o cancelamento de <paramref name="cancellationToken"/> é propagado.
        /// </summary>
        public async Task RunOnceAsync(CancellationToken cancellationToken)
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            IServiceProvider services = scope.ServiceProvider;

            try
            {
                // Chaves lidas antes da listagem: um anexo, figurinha ou foto de perfil gravado depois disso tem objeto recente, protegido pela margem de idade.
                var db = services.GetRequiredService<AppDBContext>();
                var referencedKeys = (await db.ChatAttachments
                    .AsNoTracking()
                    .Select(a => a.StorageKey)
                    .Concat(db.ChatAttachments.AsNoTracking().Where(a => a.ThumbnailKey != null).Select(a => a.ThumbnailKey!))
                    .Concat(db.UserStickers.AsNoTracking().Select(s => s.StorageKey))
                    .Concat(db.Users.AsNoTracking().Where(u => u.AvatarKey != null).Select(u => u.AvatarKey!))
                    .Concat(db.Users.AsNoTracking().Where(u => u.BannerKey != null).Select(u => u.BannerKey!))
                    .ToListAsync(cancellationToken))
                    .ToHashSet();

                int removed = await DeleteOrphanFiles(services.GetRequiredService<IFileStorageService>(), referencedKeys, cancellationToken);
                logger.LogInformation("Manutenção: {Count} arquivo(s) órfão(s) removido(s) do storage.", removed);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Falha na manutenção ao remover arquivos órfãos do storage.");
            }

            try
            {
                int removed = await services.GetRequiredService<IRefreshTokenService>().DeleteExpired(cancellationToken);
                logger.LogInformation("Manutenção: {Count} refresh token(s) expirado(s) removido(s).", removed);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Falha na manutenção ao remover refresh tokens expirados.");
            }

            try
            {
                DateTime now = time.GetUtcNow().UtcDateTime;
                int removed = await services.GetRequiredService<AppDBContext>().PasswordResetTokens
                    .Where(t => t.ExpiresAt < now || t.UsedAt != null)
                    .ExecuteDeleteAsync(cancellationToken);
                logger.LogInformation("Manutenção: {Count} token(s) de redefinição de senha removido(s).", removed);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Falha na manutenção ao remover tokens de redefinição de senha expirados.");
            }
        }

        /// <summary>
        /// Remove do storage os objetos sob <see cref="AttachmentPrefix"/> que não estão em <paramref name="referencedKeys"/>
        /// e são mais antigos que <see cref="OrphanGracePeriod"/>. Falha ao remover um objeto é registrada e não interrompe os demais.
        /// </summary>
        /// <returns>Quantidade de objetos efetivamente removidos.</returns>
        public async Task<int> DeleteOrphanFiles(IFileStorageService storage, IReadOnlySet<string> referencedKeys, CancellationToken cancellationToken)
        {
            DateTime cutoff = time.GetUtcNow().UtcDateTime - OrphanGracePeriod;

            // A listagem termina antes das remoções, para não alterar o bucket durante a paginação.
            var orphans = new List<string>();
            await foreach (StoredFile file in storage.ListFilesAsync(AttachmentPrefix, cancellationToken))
            {
                if (file.LastModifiedUtc < cutoff && !referencedKeys.Contains(file.Key))
                    orphans.Add(file.Key);
            }

            int removed = 0;
            foreach (string key in orphans)
            {
                try
                {
                    await storage.DeleteFileAsync(key, cancellationToken);
                    removed++;
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "Falha na manutenção ao remover do storage o arquivo órfão {StorageKey}.", key);
                }
            }

            return removed;
        }
    }
}
