using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities;
using StarChat.API.Data.Entities.Chat;
using StarChat.Data;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.API.Utils;

namespace StarChat.API.Data
{
    public class AppDBContext(DbContextOptions<AppDBContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<ChatMessageAttachment> ChatAttachments { get; set; }
        public DbSet<ChatMessageReaction> ChatReactions { get; set; }
        public DbSet<ChatConversation> ChatConversations { get; set; }
        public DbSet<ChatConversationMember> ChatConversationMembers { get; set; }
        public DbSet<UserBlock> UserBlocks { get; set; }
        public DbSet<ChatRoomInvite> ChatRoomInvites { get; set; }
        public DbSet<ChatThreadRead> ChatThreadReads { get; set; }
        public DbSet<ChatMessageMention> ChatMessageMentions { get; set; }
        public DbSet<ChatPoll> ChatPolls { get; set; }
        public DbSet<ChatPollOption> ChatPollOptions { get; set; }
        public DbSet<ChatPollVote> ChatPollVotes { get; set; }
        public DbSet<UserSticker> UserStickers { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }

        /// <summary>Remove acentos do texto no banco (função <c>starchat_unaccent</c>). Só pode ser usada em consultas LINQ.</summary>
        public static string Unaccent(string text) => throw new NotSupportedException("Use apenas em consultas ao banco.");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.HasDbFunction(typeof(AppDBContext).GetMethod(nameof(Unaccent))!).HasName(SearchText.UnaccentFunction);

            modelBuilder.Entity<ApplicationUser>(user =>
            {
                user.Property(u => u.DisplayName).IsRequired().HasMaxLength(50);
                // Unicidade sem diferenciar maiúsculas fica no banco, pela coluna normalizada.
                user.Property(u => u.NormalizedDisplayName).IsRequired().HasMaxLength(50);
                user.HasIndex(u => u.NormalizedDisplayName).IsUnique();
                user.Property(u => u.AvatarKey).HasMaxLength(300);
                user.Property(u => u.BannerKey).HasMaxLength(300);
                user.Property(u => u.AccentColor).HasMaxLength(7);
                user.Property(u => u.AppAccentColor).HasMaxLength(7);
                user.Property(u => u.StatusText).HasMaxLength(StarChat.Core.Data.DTOs.Authentication.UpdateStatusDTO.MaxTextLength);
            });

            ConfigureChatMessage(modelBuilder);
            ConfigureConversations(modelBuilder);
            ConfigureRoomInvites(modelBuilder);
            ConfigureThreads(modelBuilder);
            ConfigureChatAttachment(modelBuilder);
            modelBuilder.Entity<ChatMessageReaction>(reaction =>
            {
                reaction.HasKey(r => new { r.MessageId, r.UserId, r.Emoji });
                reaction.HasIndex(r => new { r.MessageId, r.UserId }).IsUnique();
                reaction.Property(r => r.Emoji).HasMaxLength(16);
                reaction.HasOne<ChatMessage>().WithMany(m => m.Reactions).HasForeignKey(r => r.MessageId);
                reaction.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId);
            });
            ConfigurePoll(modelBuilder);
            ConfigureUserSticker(modelBuilder);
            ConfigureRefreshToken(modelBuilder);
            ConfigurePasswordResetToken(modelBuilder);
        }

        private static void ConfigureConversations(ModelBuilder modelBuilder)
        {
            var conversation = modelBuilder.Entity<ChatConversation>();
            conversation.Property(c => c.Name).HasMaxLength(80);
            conversation.Property(c => c.Description).HasMaxLength(ConversationDTO.MaxDescriptionLength);
            conversation.Property(c => c.Icon).HasMaxLength(20);
            conversation.Property(c => c.Color).HasMaxLength(7);
            conversation.HasIndex(c => c.DirectKey).IsUnique();
            conversation.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.SetNull);
            conversation.HasMany(c => c.Members).WithOne().HasForeignKey(m => m.ConversationId);
            conversation.HasMany(c => c.Messages).WithOne(m => m.Conversation).HasForeignKey(m => m.ConversationId);
            conversation.HasData(new { Id = ConversationDTO.GeneralId, Name = "Geral", Kind = ConversationKind.Public });

            var block = modelBuilder.Entity<UserBlock>();
            block.HasKey(b => new { b.BlockerId, b.BlockedId });
            block.HasIndex(b => b.BlockedId);
            block.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockerId).OnDelete(DeleteBehavior.Cascade);
            block.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockedId).OnDelete(DeleteBehavior.Cascade);

            var member = modelBuilder.Entity<ChatConversationMember>();
            member.HasKey(m => new { m.ConversationId, m.UserId });
            member.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId);

            var message = modelBuilder.Entity<ChatMessage>();
            message.HasIndex(m => new { m.ConversationId, m.Id });
            message.HasIndex(m => m.CallId).IsUnique();
            message.Property(m => m.ConversationId).HasDefaultValue(ConversationDTO.GeneralId);
            message.HasMany(m => m.Mentions).WithOne().HasForeignKey(m => m.MessageId);

            var mention = modelBuilder.Entity<ChatMessageMention>();
            mention.HasKey(m => new { m.MessageId, m.UserId });
            mention.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.UserId);
        }

        private static void ConfigureThreads(ModelBuilder modelBuilder)
        {
            var message = modelBuilder.Entity<ChatMessage>();
            message.HasIndex(m => m.ThreadRootId);
            // Excluir a mensagem raiz leva junto as respostas do fio.
            message.HasOne<ChatMessage>().WithMany().HasForeignKey(m => m.ThreadRootId).OnDelete(DeleteBehavior.Cascade);

            var read = modelBuilder.Entity<ChatThreadRead>();
            read.HasKey(r => new { r.UserId, r.RootMessageId });
            read.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            read.HasOne<ChatMessage>().WithMany().HasForeignKey(r => r.RootMessageId).OnDelete(DeleteBehavior.Cascade);
        }

        private static void ConfigureRoomInvites(ModelBuilder modelBuilder)
        {
            var invite = modelBuilder.Entity<ChatRoomInvite>();
            invite.Property(i => i.Code).IsRequired().HasMaxLength(StarChat.Core.Data.DTOs.Chat.RoomInviteRules.CodeLength);
            invite.HasIndex(i => i.Code).IsUnique();
            invite.HasIndex(i => i.ConversationId);
            invite.HasOne<ChatConversation>().WithMany().HasForeignKey(i => i.ConversationId).OnDelete(DeleteBehavior.Cascade);
            invite.HasOne<ApplicationUser>().WithMany().HasForeignKey(i => i.CreatedById).OnDelete(DeleteBehavior.SetNull);
        }

        private static void ConfigurePoll(ModelBuilder modelBuilder)
        {
            var poll = modelBuilder.Entity<ChatPoll>();
            poll.ToTable("ChatPolls");
            poll.HasKey(p => p.MessageId);
            poll.Property(p => p.Question).IsRequired().HasMaxLength(PollDTO.MaxQuestionLength);
            poll.HasOne<ChatMessage>().WithOne(m => m.Poll).HasForeignKey<ChatPoll>(p => p.MessageId).OnDelete(DeleteBehavior.Cascade);
            poll.HasMany(p => p.Options).WithOne().HasForeignKey(o => o.PollMessageId).OnDelete(DeleteBehavior.Cascade);

            var option = modelBuilder.Entity<ChatPollOption>();
            option.ToTable("ChatPollOptions");
            option.HasKey(o => o.Id);
            option.Property(o => o.Text).IsRequired().HasMaxLength(PollDTO.MaxOptionLength);
            option.HasIndex(o => o.PollMessageId);
            option.HasMany(o => o.Votes).WithOne().HasForeignKey(v => v.OptionId).OnDelete(DeleteBehavior.Cascade);

            var vote = modelBuilder.Entity<ChatPollVote>();
            vote.ToTable("ChatPollVotes");
            vote.HasKey(v => new { v.OptionId, v.UserId });
            vote.HasIndex(v => v.UserId);
            vote.HasOne<ApplicationUser>().WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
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

            entity.Property(e => e.ThumbnailKey)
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
