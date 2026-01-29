using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities.Chat;
using StarChat.Data;

namespace StarChat.API.Data
{
    public class AppDBContext(DbContextOptions<AppDBContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<ChatMessageAttachment> ChatAttachments { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            ConfigureChatMessage(modelBuilder);
            ConfigureChatAttachment(modelBuilder);
        }

        private static void ConfigureChatMessage(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<ChatMessage>();

            entity.ToTable("ChatMessages");

            entity.HasKey(e => e.Id);

            entity.Property(e => e.Content)
                  .IsRequired()
                  .HasMaxLength(1000);

            entity.Property(e => e.SentAt)
                  .IsRequired();

            entity.HasIndex(e => e.SentAt);
            entity.HasIndex(e => e.UserId);

            entity.HasOne(e => e.User)
                  .WithMany(u => u.Messages)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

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
    }
}