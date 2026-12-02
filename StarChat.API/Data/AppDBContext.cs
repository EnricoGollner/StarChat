using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities;
using StarChat.API.Data.Entities.Chat;
using StarChat.Data;

namespace StarChat.API.Data
{
    public class AppDBContext(DbContextOptions<AppDBContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<ChatMessageAttachment> ChatAttachments { get; set; }
        public DbSet<ChatMessageReaction> ChatReactions { get; set; }
        public DbSet<UserSticker> UserStickers { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<ApplicationUser>(user =>
            {
                user.Property(u => u.DisplayName).IsRequired().HasMaxLength(50);
                // Unicidade sem diferenciar maiúsculas fica no banco, pela coluna normalizada.
                user.Property(u => u.NormalizedDisplayName).IsRequired().HasMaxLength(50);
                user.HasIndex(u => u.NormalizedDisplayName).IsUnique();
            });

            ConfigureChatMessage(modelBuilder);
            ConfigureChatAttachment(modelBuilder);
            modelBuilder.Entity<ChatMessageReaction>(reaction =>
            {
                reaction.HasKey(r => new { r.MessageId, r.UserId, r.Emoji });
                reaction.HasIndex(r => new { r.MessageId, r.UserId }).IsUnique();
                reaction.Property(r => r.Emoji).HasMaxLength(16);
                reaction.HasOne<ChatMessage>().WithMany(m => m.Reactions).HasForeignKey(r => r.MessageId);
                reaction.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId);
            });
            ConfigureUserSticker(modelBuilder);
            ConfigureRefreshToken(modelBuilder);
            ConfigurePasswordResetToken(modelBuilder);
        }

        private static void ConfigureRefreshToken(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<RefreshToken>();

            entity.ToTable("RefreshTokens");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);
            entity.Property(e => e.ReplacedByHash).HasMaxLength(64);

            entity.HasIndex(e => e.TokenHash).IsUnique();
            entity.HasIndex(e => e.UserId);

            // Excluir o usuário leva junto os refresh tokens dele.
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        }

        private static void ConfigurePasswordResetToken(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<PasswordResetToken>();

            entity.ToTable("PasswordResetTokens");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);

            entity.HasIndex(e => e.TokenHash).IsUnique();
            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        }

        private static void ConfigureChatMessage(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<ChatMessage>();

            entity.ToTable("ChatMessages");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Content)
                  .HasMaxLength(1000);

            entity.Property(e => e.SentAt)
                  .IsRequired();

            entity.HasIndex(e => e.SentAt);
            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                  .WithMany(u => u.Messages)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.ReplyToMessage)
                  .WithMany()
                  .HasForeignKey(e => e.ReplyToMessageId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(e => e.Attachments)
                  .WithOne(a => a.ChatMessage)
                  .HasForeignKey(a => a.ChatMessageId)
                  .OnDelete(DeleteBehavior.Cascade);
        }

        private static void ConfigureChatAttachment(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<ChatMessageAttachment>();

            entity.ToTable("ChatAttachments");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.FileName)
                  .IsRequired()
                  .HasMaxLength(255);

            entity.Property(e => e.ContentType)
                  .IsRequired()
                  .HasMaxLength(100);

            entity.Property(e => e.StorageKey)
                  .IsRequired()
                  .HasMaxLength(500);

            entity.Property(e => e.Size)
                  .IsRequired();

            entity.Property(e => e.UploadedAt)
                  .IsRequired();

            entity.HasIndex(e => e.ChatMessageId);
        }

        private static void ConfigureUserSticker(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<UserSticker>();

            entity.ToTable("UserStickers");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Name)
                  .IsRequired()
                  .HasMaxLength(100);

            entity.Property(e => e.ContentType)
                  .IsRequired()
                  .HasMaxLength(100);

            entity.Property(e => e.StorageKey)
                  .IsRequired()
                  .HasMaxLength(500);

            entity.Property(e => e.Size)
                  .IsRequired();

            entity.Property(e => e.CreatedAt)
                  .IsRequired();

            entity.HasIndex(e => new { e.UserId, e.CreatedAt });

            // Excluir o usuário remove os registros da coleção; os arquivos órfãos são limpos pelo MaintenanceService.
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
