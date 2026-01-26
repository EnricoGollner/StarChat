using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Data.Entities;
using System.Collections.Generic;
using System.Reflection.Emit;

namespace StarChat.API.Models
{
    public class AppDBContext(DbContextOptions options) : IdentityDbContext(options)
    {
        public DbSet<ChatMessage> ChatMessages { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<ChatMessage>(entity =>
            {
                entity.ToTable("ChatMessages");
                entity.HasKey(e => e.Id);

                entity.HasIndex(e => e.SentAt);
                entity.HasIndex(e => e.UserId);

                entity.Property(e => e.Content)
                    .IsRequired()
                    .HasMaxLength(1000);

                entity.HasOne(e => e.User)
                    .WithMany(u => u.Messages)
                    .HasForeignKey(e => e.UserId);
                //.OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
